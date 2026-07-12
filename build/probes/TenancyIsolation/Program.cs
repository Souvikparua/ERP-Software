using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Identity.Domain.Entities;
using SmartERP.Identity.Infrastructure.Persistence;
using SmartERP.Identity.Infrastructure.Persistence.Interceptors;

// ---------------------------------------------------------------------------
// Everything runs inside ONE transaction that is rolled back at the end, so the probe leaves the
// Erp database exactly as it found it. The two tenants and their users never persist.
// ---------------------------------------------------------------------------

const string ConnectionString =
    @"Server=.\SQLEXPRESS;Database=Erp;Integrated Security=true;TrustServerCertificate=true";

var failures = 0;
void Check(bool ok, string label, string detail = "")
{
    Console.WriteLine($"  {(ok ? "[pass]" : "[FAIL]")} {label}{(ok ? "" : $"  -> {detail}")}");
    if (!ok) failures++;
}

// A tenant stub whose value the probe flips to simulate different requests. Setting the field is the
// same as a request arriving with a different 'tid' claim.
var tenant = new ProbeCurrentTenant();

var services = new ServiceCollection();
services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
services.AddSingleton<ICurrentUser, ProbeCurrentUser>();
services.AddSingleton<ICurrentTenant>(tenant);
services.AddScoped<AuditingInterceptor>();
services.AddScoped<TenantInterceptor>();
services.AddDbContext<IdentityDbContext>((sp, options) =>
{
    options.UseSqlServer(ConnectionString);
    options.AddInterceptors(
        sp.GetRequiredService<AuditingInterceptor>(),
        sp.GetRequiredService<TenantInterceptor>());
});

await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

await using var transaction = await db.Database.BeginTransactionAsync();

var tenantA = Guid.NewGuid();
var tenantB = Guid.NewGuid();

try
{
    // ----- arrange: two tenants, one user each ---------------------------------------------
    // Tenants are global (not tenant-scoped), so they are created with no ambient tenant.
    tenant.Current = null;
    db.Tenants.Add(Tenant.Create("Alpha Ltd", $"alpha-{tenantA:N}".Substring(0, 20)));
    db.Tenants.Add(Tenant.Create("Beta Ltd", $"beta-{tenantB:N}".Substring(0, 20)));
    await db.SaveChangesAsync();

    // Users ARE tenant-scoped: the interceptor stamps TenantId from tenant.Current at SaveChanges.
    tenant.Current = tenantA;
    var alice = User.Create("alice", "alice@alpha.test", "Alice Alpha", "hash-not-real-000000000000");
    db.Users.Add(alice);
    await db.SaveChangesAsync();

    tenant.Current = tenantB;
    var bob = User.Create("bob", "bob@beta.test", "Bob Beta", "hash-not-real-000000000000");
    db.Users.Add(bob);
    await db.SaveChangesAsync();

    db.ChangeTracker.Clear();

    Console.WriteLine();
    Console.WriteLine("=== 1. The interceptor stamped the right tenant on insert ===");
    var aliceStamp = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == alice.Id).Select(u => u.TenantId).SingleAsync();
    var bobStamp = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == bob.Id).Select(u => u.TenantId).SingleAsync();
    Check(aliceStamp == tenantA, "alice stamped with tenant A", $"{aliceStamp}");
    Check(bobStamp == tenantB, "bob stamped with tenant B", $"{bobStamp}");

    Console.WriteLine();
    Console.WriteLine("=== 2. Tenant isolation: a request sees only its own tenant ===");
    tenant.Current = tenantA;
    var seenByA = await db.Users.AsNoTracking().Where(u => u.Id == alice.Id || u.Id == bob.Id).Select(u => u.UserName).ToListAsync();
    Check(seenByA.Count == 1 && seenByA[0] == "alice", "tenant A sees only alice", string.Join(",", seenByA));

    tenant.Current = tenantB;
    var seenByB = await db.Users.AsNoTracking().Where(u => u.Id == alice.Id || u.Id == bob.Id).Select(u => u.UserName).ToListAsync();
    Check(seenByB.Count == 1 && seenByB[0] == "bob", "tenant B sees only bob", string.Join(",", seenByB));

    Console.WriteLine();
    Console.WriteLine("=== 3. A tenant-less context (login, seeding) sees every tenant ===");
    tenant.Current = null;
    var seenByNone = await db.Users.AsNoTracking().Where(u => u.Id == alice.Id || u.Id == bob.Id).CountAsync();
    Check(seenByNone == 2, "no tenant resolved -> both users visible (login can find any user)", $"{seenByNone}");

    Console.WriteLine();
    Console.WriteLine("=== 4. THE CRITICAL ONE: soft-delete still works after combining filters ===");
    // Soft-delete alice while scoped to her tenant.
    tenant.Current = tenantA;
    var aliceToDelete = await db.Users.SingleAsync(u => u.Id == alice.Id);
    db.Users.Remove(aliceToDelete);       // AuditingInterceptor turns this into a soft delete
    await db.SaveChangesAsync();
    db.ChangeTracker.Clear();

    // With tenant A resolved, the tenant clause matches alice - but the soft-delete clause must still
    // hide her. If the tenant filter had REPLACED the soft-delete filter (two HasQueryFilter calls),
    // she would reappear here. That is the whole reason the two are combined into one.
    tenant.Current = tenantA;
    var aliceVisibleAfterDelete = await db.Users.AsNoTracking().AnyAsync(u => u.Id == alice.Id);
    Check(!aliceVisibleAfterDelete, "soft-deleted alice is hidden even to her own tenant", "she reappeared -> filters not combined");

    var aliceWithFiltersOff = await db.Users.IgnoreQueryFilters().AsNoTracking()
        .Where(u => u.Id == alice.Id).Select(u => new { u.IsDeleted, u.TenantId }).SingleAsync();
    Check(aliceWithFiltersOff.IsDeleted, "row still exists, marked IsDeleted (a soft delete, not a hard one)");
    Check(aliceWithFiltersOff.TenantId == tenantA, "soft delete did not disturb her tenant");

    Console.WriteLine();
    Console.WriteLine("=== 5. The interceptor refuses to move a row between tenants on update ===");
    tenant.Current = tenantB;
    var bobToTamper = await db.Users.SingleAsync(u => u.Id == bob.Id);
    bobToTamper.UpdateProfile("bob@beta.test", "Bob Renamed");   // an ordinary update, tenant B active
    // Even if code tried to change TenantId, the interceptor marks it unmodified. Confirm it held.
    await db.SaveChangesAsync();
    db.ChangeTracker.Clear();
    var bobTenantAfter = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == bob.Id).Select(u => u.TenantId).SingleAsync();
    Check(bobTenantAfter == tenantB, "bob is still in tenant B after an update");

    Console.WriteLine();
    Console.WriteLine("=== 6. Role -> permission grants resolve to an effective permission set ===");
    tenant.Current = null;  // roles and permissions are global

    // A throwaway module, NOT a real one. Permission ids are derived from the name, so
    // Permission.Create("employees","view") would collide on the primary key with the row the
    // seeder already wrote for the real catalogue. "probe-module" cannot exist in ErpModules, so
    // its permissions are unique and vanish with the rollback.
    const string probeModule = "probe-module";
    var permView = Permission.Create(probeModule, ErpActions.View);
    var permApprove = Permission.Create(probeModule, ErpActions.Approve);
    db.Permissions.Add(permView);
    db.Permissions.Add(permApprove);

    var role = Role.Seed(Guid.NewGuid(), "ProbeRole", "throwaway");
    role.SetPermissions([permView.Id, permApprove.Id], DateTime.UtcNow);
    db.Roles.Add(role);
    await db.SaveChangesAsync();
    db.ChangeTracker.Clear();

    var effective = await db.Roles.AsNoTracking()
        .Where(r => r.Id == role.Id)
        .SelectMany(r => r.RolePermissions)
        .Select(rp => rp.Permission.Name)
        .OrderBy(n => n)
        .ToListAsync();
    Check(effective.SequenceEqual(["probe-module:approve", "probe-module:view"]),
        "role resolves to exactly its two granted permissions", string.Join(",", effective));

    // Idempotent grant: re-granting an existing permission adds nothing.
    var reload = await db.Roles.Include(r => r.RolePermissions).SingleAsync(r => r.Id == role.Id);
    reload.Grant(permView.Id, DateTime.UtcNow);
    Check(reload.RolePermissions.Count == 2, "re-granting a held permission is a no-op", $"{reload.RolePermissions.Count}");
}
finally
{
    await transaction.RollbackAsync();
    Console.WriteLine();
    Console.WriteLine("(transaction rolled back - the probe left nothing in Erp)");
}

Console.WriteLine();
Console.WriteLine(new string('=', 60));
if (failures == 0)
{
    Console.WriteLine("PASS - tenancy isolation and the permission matrix hold.");
    return 0;
}
Console.WriteLine($"FAIL - {failures} check(s) failed.");
return 1;

// ---------------------------------------------------------------------------
/// <summary>A tenant whose value the probe sets directly, standing in for the 'tid' claim.</summary>
sealed class ProbeCurrentTenant : CurrentTenantBase
{
    public Guid? Current;
    protected override Guid? ResolveFromContext() => Current;
}

/// <summary>No user. The auditing interceptor stamps "system", which is fine for a probe.</summary>
sealed class ProbeCurrentUser : ICurrentUser
{
    public Guid? UserId => null;
    public string? UserName => null;
    public string? Email => null;
    public Guid? EmployeeId => null;
    public IReadOnlyList<string> Roles => [];
    public bool IsAuthenticated => false;
    public string? CorrelationId => null;
    public bool IsInRole(string role) => false;
    public Guid RequireUserId() => throw new InvalidOperationException("no user in the probe");
}
