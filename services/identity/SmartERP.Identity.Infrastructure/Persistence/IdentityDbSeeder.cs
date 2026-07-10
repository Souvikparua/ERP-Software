using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
/// Creates the five roles, and - in Development only - five demo logins.
/// </summary>
/// <remarks>
/// Idempotent: safe to run on every start. Roles are matched by their deterministic
/// <see cref="SeedIds"/>, so a second run updates nothing and inserts nothing.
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
    private readonly ILogger<IdentityDbSeeder> _logger;

    public IdentityDbSeeder(
        IdentityDbContext db,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ILogger<IdentityDbSeeder> logger)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task SeedAsync(SeedOptions options, string environmentName, CancellationToken ct = default)
    {
        await SeedRolesAsync(ct);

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

    private async Task SeedRolesAsync(CancellationToken ct)
    {
        var existing = await _db.Roles.Select(r => r.Id).ToListAsync(ct);
        var missing = RoleSeed.Where(r => !existing.Contains(r.Id)).ToArray();

        if (missing.Length == 0)
        {
            return;
        }

        foreach (var (id, name, description) in missing)
        {
            _db.Roles.Add(Role.Seed(id, name, description));
        }

        // Roles raise no domain events, so the plain DbContext save is enough here - and it must run
        // before users, whose UserCreated event needs to resolve role names by id.
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} role(s): {Roles}", missing.Length, string.Join(", ", missing.Select(r => r.Name)));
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

        // Hash once. Five BCrypt hashes at work factor 12 is ~1.25 seconds of startup, and they are
        // all the same password anyway - the salt differs per call, so the hashes still differ.
        var roleIds = RoleSeed.ToDictionary(r => r.Name, r => r.Id, StringComparer.Ordinal);

        foreach (var (id, userName, email, fullName, roles) in missing)
        {
            // User.Seed, not User.Create: the five demo ids must be identical in every environment.
            var user = User.Seed(id, userName, email, fullName, _passwordHasher.Hash(password));

            user.SetRoles(roles.Select(r => roleIds[r]), DateTime.UtcNow);

            _db.Users.Add(user);
        }

        // Through the UnitOfWork, so UserCreated / UserRolesChanged land on the outbox in the same
        // transaction as the rows. HR will consume them to link employees.
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Seeded {Count} demo user(s): {Users}",
            missing.Length, string.Join(", ", missing.Select(u => u.UserName)));

        _logger.LogWarning(
            "DEVELOPMENT SEED: demo logins share the password from Seed:DemoPassword. " +
            "They exist only because ASPNETCORE_ENVIRONMENT=Development.");
    }
}
