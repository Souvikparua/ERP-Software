using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Domain;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence;

/// <summary>Controls what the seeder creates. Bound from the <c>Seed</c> configuration section.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>
    /// Create the five demo logins (admin, hr.manager, sales.exec, ...).
    /// </summary>
    /// <remarks>
    /// Ignored - and refused - outside Development. A production database that ships with a known
    /// <c>admin</c> account is the single most reliable way to be compromised.
    /// </remarks>
    public bool SeedDemoUsers { get; set; }

    /// <summary>
    /// Password given to every demo login. Supplied by environment variable, never committed.
    /// </summary>
    public string DemoPassword { get; set; } = string.Empty;
}

/// <summary>
/// Seeds the tenant, the role catalogue, the permission matrix and their default grants, and - in
/// Development only - five demo logins.
/// </summary>
/// <remarks>
/// Idempotent throughout: every step is keyed on a deterministic id, so a second run inserts nothing.
/// Role-permission grants are seeded only when a role has none, so re-running never overwrites an
/// administrator's later edits to the matrix.
/// </remarks>
public sealed class IdentityDbSeeder
{
    private static readonly (Guid Id, string Name, string Description)[] RoleSeed =
    [
        (SeedIds.Roles.Admin, ErpRoles.Admin, "Full access. Manages users, roles and master data."),
        (SeedIds.Roles.HR, ErpRoles.HR, "Employees, departments, leave approval and attendance."),
        (SeedIds.Roles.Sales, ErpRoles.Sales, "Customers, quotations, sales orders, invoices and receipts."),
        (SeedIds.Roles.Inventory, ErpRoles.Inventory, "Products, warehouses, stock, purchase orders and goods receipt."),
        (SeedIds.Roles.Employee, ErpRoles.Employee, "Own profile, own attendance and own leave. Held by every user.")
    ];

    private static readonly (Guid Id, string UserName, string Email, string FullName, string[] Roles)[] DemoUsers =
    [
        (SeedIds.Users.Administrator, "admin", "admin@smarterp.local", "Souvik Parua",
            [ErpRoles.Admin, ErpRoles.Employee]),
        (SeedIds.Users.HrManager, "hr.manager", "hr@smarterp.local", "Ananya Das",
            [ErpRoles.HR, ErpRoles.Employee]),
        (SeedIds.Users.SalesExecutive, "sales.exec", "sales@smarterp.local", "Pooja Sharma",
            [ErpRoles.Sales, ErpRoles.Employee]),
        (SeedIds.Users.InventoryOfficer, "inventory.officer", "inventory@smarterp.local", "Arjun Singh",
            [ErpRoles.Inventory, ErpRoles.Employee]),
        (SeedIds.Users.Employee, "employee", "employee@smarterp.local", "Rajib Kumar",
            [ErpRoles.Employee])
    ];

    private readonly IdentityDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<IdentityDbSeeder> _logger;

    public IdentityDbSeeder(
        IdentityDbContext db,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ICurrentTenant currentTenant,
        IDateTimeProvider clock,
        ILogger<IdentityDbSeeder> logger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _currentTenant = currentTenant;
        _clock = clock;
        _logger = logger;
    }

    public async Task SeedAsync(SeedOptions options, string environmentName, CancellationToken ct = default)
    {
        // Order matters. The default tenant must exist before users are stamped with it; roles and
        // permissions must exist before they are joined.
        await SeedTenantAsync(ct);
        await SeedRolesAsync(ct);
        await SeedPermissionsAsync(ct);
        await SeedRolePermissionsAsync(ct);

        if (!options.SeedDemoUsers)
        {
            return;
        }

        if (!environmentName.Equals("Development", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Seed:SeedDemoUsers is true but the environment is '{Environment}'. Refusing to create " +
                "demo logins outside Development.", environmentName);
            return;
        }

        if (string.IsNullOrWhiteSpace(options.DemoPassword))
        {
            _logger.LogWarning(
                "Seed:SeedDemoUsers is true but Seed:DemoPassword is empty. No demo users created. " +
                "Set the environment variable Seed__DemoPassword.");
            return;
        }

        await SeedDemoUsersAsync(options.DemoPassword, ct);
    }

    private async Task SeedTenantAsync(CancellationToken ct)
    {
        // IgnoreQueryFilters: the check must see the tenant even though no tenant is resolved during
        // seeding (the filter would otherwise be inert here anyway) and even if it were soft-deleted.
        var exists = await _db.Tenants.IgnoreQueryFilters()
            .AnyAsync(t => t.Id == SeedIds.Tenants.Default, ct);

        if (exists)
        {
            return;
        }

        _db.Tenants.Add(Tenant.Seed(SeedIds.Tenants.Default, SeedIds.Tenants.DefaultName, SeedIds.Tenants.DefaultCode));
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded default tenant '{Tenant}' ({Code}).",
            SeedIds.Tenants.DefaultName, SeedIds.Tenants.DefaultCode);
    }

    private async Task SeedRolesAsync(CancellationToken ct)
    {
        var existing = await _db.Roles.IgnoreQueryFilters().Select(r => r.Id).ToListAsync(ct);
        var missing = RoleSeed.Where(r => !existing.Contains(r.Id)).ToArray();

        if (missing.Length == 0)
        {
            return;
        }

        foreach (var (id, name, description) in missing)
        {
            _db.Roles.Add(Role.Seed(id, name, description));
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} role(s): {Roles}",
            missing.Length, string.Join(", ", missing.Select(r => r.Name)));
    }

    private async Task SeedPermissionsAsync(CancellationToken ct)
    {
        var existingIds = (await _db.Permissions.IgnoreQueryFilters().Select(p => p.Id).ToListAsync(ct)).ToHashSet();

        var toAdd = new List<Permission>();
        foreach (var permission in ErpPermissions.Catalogue)
        {
            var parts = permission.Split(':', 2);
            var candidate = Permission.Create(parts[0], parts[1]);

            // Matched by the name-derived deterministic id, so re-seeding is a clean no-op.
            if (existingIds.Add(candidate.Id))
            {
                toAdd.Add(candidate);
            }
        }

        if (toAdd.Count == 0)
        {
            return;
        }

        _db.Permissions.AddRange(toAdd);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} permission(s) into the catalogue.", toAdd.Count);
    }

    private async Task SeedRolePermissionsAsync(CancellationToken ct)
    {
        var permissionIdByName = await _db.Permissions.IgnoreQueryFilters()
            .ToDictionaryAsync(p => p.Name, p => p.Id, StringComparer.Ordinal, ct);

        var roles = await _db.Roles.IgnoreQueryFilters()
            .Include(r => r.RolePermissions)
            .ToListAsync(ct);

        var now = _clock.UtcNow;
        var granted = 0;

        foreach (var role in roles)
        {
            // Only seed a role that has NO grants yet. Re-running must not reset an administrator's
            // later edits back to the shipped defaults - DefaultRoleGrants is a starting point.
            if (role.RolePermissions.Count > 0)
            {
                continue;
            }

            if (!ErpPermissions.DefaultRoleGrants.TryGetValue(role.Name, out var grantNames))
            {
                continue;
            }

            var permissionIds = grantNames
                .Where(permissionIdByName.ContainsKey)
                .Select(name => permissionIdByName[name])
                .ToArray();

            role.SetPermissions(permissionIds, now);
            granted += permissionIds.Length;
        }

        if (granted > 0)
        {
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Seeded {Count} default role-permission grant(s).", granted);
        }
    }

    private async Task SeedDemoUsersAsync(string password, CancellationToken ct)
    {
        var existing = await _db.Users.IgnoreQueryFilters().Select(u => u.Id).ToListAsync(ct);
        var missing = DemoUsers.Where(u => !existing.Contains(u.Id)).ToArray();

        if (missing.Length == 0)
        {
            _logger.LogInformation("Demo users already present; nothing to seed.");
            return;
        }

        var roleIds = RoleSeed.ToDictionary(r => r.Name, r => r.Id, StringComparer.Ordinal);
        var now = _clock.UtcNow;

        // Seeding runs with no request, so there is no ambient tenant. Change(...) supplies one for
        // the duration of the save, which is what lets the TenantInterceptor stamp the demo users
        // into the default tenant. Without this the interceptor would throw (no tenant resolved).
        using (_currentTenant.Change(SeedIds.Tenants.Default))
        {
            foreach (var (id, userName, email, fullName, roles) in missing)
            {
                // User.Seed, not User.Create: the five demo ids must be identical in every environment.
                var user = User.Seed(id, userName, email, fullName, _passwordHasher.Hash(password));
                user.SetRoles(roles.Select(r => roleIds[r]), now);
                _db.Users.Add(user);
            }

            // Through the UnitOfWork, so UserCreated / UserRolesChanged land on the outbox in the same
            // transaction as the rows. HR will consume them to link employees.
            await _unitOfWork.SaveChangesAsync(ct);
        }

        _logger.LogInformation(
            "Seeded {Count} demo user(s) into tenant '{Tenant}': {Users}",
            missing.Length, SeedIds.Tenants.DefaultCode, string.Join(", ", missing.Select(u => u.UserName)));

        _logger.LogWarning(
            "DEVELOPMENT SEED: demo logins share the password from Seed:DemoPassword. " +
            "They exist only because ASPNETCORE_ENVIRONMENT=Development.");
    }
}
