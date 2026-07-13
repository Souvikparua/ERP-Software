using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Domain;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Infrastructure.Persistence;

/// <summary>
/// Seeds HR master data - departments and designations - and a set of sample employees, all in the
/// default tenant, so the screens open with something in them.
/// </summary>
/// <remarks>
/// Idempotent: departments and designations are matched by their deterministic ids, employees by
/// their code. Seeding runs with no request, so it wraps its writes in <c>ICurrentTenant.Change</c>
/// to give the tenant interceptor a tenant to stamp.
/// </remarks>
public sealed class HrDbSeeder
{
    private static readonly (Guid Id, string Name, string Code, string Head)[] DepartmentSeed =
    [
        (HrSeedIds.Departments.Engineering, "Engineering", "ENG", "Priya Nair"),
        (HrSeedIds.Departments.HumanResources, "Human Resources", "HR", "Ananya Das"),
        (HrSeedIds.Departments.Sales, "Sales", "SAL", "Karan Mehta"),
        (HrSeedIds.Departments.Finance, "Finance", "FIN", "Meera Iyer"),
        (HrSeedIds.Departments.Operations, "Operations", "OPS", "Karan Mehta"),
    ];

    private static readonly (Guid Id, string Title, string Code)[] DesignationSeed =
    [
        (HrSeedIds.Designations.SoftwareEngineer, "Software Engineer", "SE"),
        (HrSeedIds.Designations.SeniorEngineer, "Senior Software Engineer", "SSE"),
        (HrSeedIds.Designations.Manager, "Manager", "MGR"),
        (HrSeedIds.Designations.Accountant, "Accountant", "ACC"),
        (HrSeedIds.Designations.SalesExecutive, "Sales Executive", "SEX"),
    ];

    private static readonly (string Code, string First, string Last, string Email, Guid Dept, Guid Desig, string Joined, decimal Salary)[] EmployeeSeed =
    [
        ("EMP-0001", "Rahul", "Sharma", "rahul.sharma@smarterp.local", HrSeedIds.Departments.Engineering, HrSeedIds.Designations.SoftwareEngineer, "2023-01-15", 65000m),
        ("EMP-0002", "Priya", "Nair", "priya.nair@smarterp.local", HrSeedIds.Departments.Engineering, HrSeedIds.Designations.SeniorEngineer, "2021-06-01", 120000m),
        ("EMP-0003", "Ananya", "Das", "ananya.das@smarterp.local", HrSeedIds.Departments.HumanResources, HrSeedIds.Designations.Manager, "2020-03-10", 95000m),
        ("EMP-0004", "Vikram", "Singh", "vikram.singh@smarterp.local", HrSeedIds.Departments.Sales, HrSeedIds.Designations.SalesExecutive, "2022-09-05", 55000m),
        ("EMP-0005", "Meera", "Iyer", "meera.iyer@smarterp.local", HrSeedIds.Departments.Finance, HrSeedIds.Designations.Accountant, "2021-11-20", 70000m),
        ("EMP-0006", "Arjun", "Reddy", "arjun.reddy@smarterp.local", HrSeedIds.Departments.Engineering, HrSeedIds.Designations.SoftwareEngineer, "2023-04-01", 60000m),
        ("EMP-0007", "Sneha", "Gupta", "sneha.gupta@smarterp.local", HrSeedIds.Departments.Sales, HrSeedIds.Designations.SalesExecutive, "2022-02-14", 52000m),
        ("EMP-0008", "Karan", "Mehta", "karan.mehta@smarterp.local", HrSeedIds.Departments.Operations, HrSeedIds.Designations.Manager, "2019-07-22", 110000m),
        ("EMP-0009", "Divya", "Menon", "divya.menon@smarterp.local", HrSeedIds.Departments.Finance, HrSeedIds.Designations.Accountant, "2023-08-30", 68000m),
        ("EMP-0010", "Rohan", "Verma", "rohan.verma@smarterp.local", HrSeedIds.Departments.HumanResources, HrSeedIds.Designations.Manager, "2022-05-18", 88000m),
    ];

    private readonly HrDbContext _db;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<HrDbSeeder> _logger;

    public HrDbSeeder(HrDbContext db, ICurrentTenant currentTenant, ILogger<HrDbSeeder> logger)
    {
        _db = db;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        using (_currentTenant.Change(ErpDefaults.DefaultTenantId))
        {
            await SeedDepartmentsAsync(ct);
            await SeedDesignationsAsync(ct);
            await SeedEmployeesAsync(ct);
        }
    }

    private async Task SeedDepartmentsAsync(CancellationToken ct)
    {
        var existing = (await _db.Departments.IgnoreQueryFilters().Select(d => d.Id).ToListAsync(ct)).ToHashSet();
        var missing = DepartmentSeed.Where(d => !existing.Contains(d.Id)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        foreach (var (id, name, code, head) in missing)
        {
            _db.Departments.Add(Department.Seed(id, name, code, head));
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} department(s).", missing.Length);
    }

    private async Task SeedDesignationsAsync(CancellationToken ct)
    {
        var existing = (await _db.Designations.IgnoreQueryFilters().Select(d => d.Id).ToListAsync(ct)).ToHashSet();
        var missing = DesignationSeed.Where(d => !existing.Contains(d.Id)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        foreach (var (id, title, code) in missing)
        {
            _db.Designations.Add(Designation.Seed(id, title, code));
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} designation(s).", missing.Length);
    }

    private async Task SeedEmployeesAsync(CancellationToken ct)
    {
        var existing = (await _db.Employees.IgnoreQueryFilters().Select(e => e.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = EmployeeSeed.Where(e => !existing.Contains(e.Code)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        var index = 1;
        foreach (var e in missing)
        {
            // Deterministic id derived from the ordinal, so re-seeding is stable.
            var id = new Guid($"e0000001-0000-4a5b-9c6d-{index:D12}");
            _db.Employees.Add(Employee.Seed(
                id, e.Code, e.First, e.Last, e.Email, e.Dept, e.Desig, DateOnly.Parse(e.Joined), e.Salary));
            index++;
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded {Count} employee(s).", missing.Length);
    }
}
