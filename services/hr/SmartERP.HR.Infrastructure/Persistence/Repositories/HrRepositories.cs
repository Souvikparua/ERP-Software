using Microsoft.EntityFrameworkCore;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Infrastructure.Persistence.Repositories;

public sealed class DepartmentRepository : IDepartmentRepository
{
    private readonly HrDbContext _db;

    public DepartmentRepository(HrDbContext db) => _db = db;

    public Task<Department?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Departments.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default) =>
        _db.Departments.AnyAsync(d => d.Code == code && (excludingId == null || d.Id != excludingId), ct);

    public Task<bool> HasEmployeesAsync(Guid departmentId, CancellationToken ct = default) =>
        _db.Employees.AnyAsync(e => e.DepartmentId == departmentId, ct);

    public void Add(Department department) => _db.Departments.Add(department);

    public void Remove(Department department) => _db.Departments.Remove(department);

    public IQueryable<Department> Query() => _db.Departments.AsNoTracking();
}

public sealed class DesignationRepository : IDesignationRepository
{
    private readonly HrDbContext _db;

    public DesignationRepository(HrDbContext db) => _db = db;

    public Task<Designation?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Designations.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default) =>
        _db.Designations.AnyAsync(d => d.Code == code && (excludingId == null || d.Id != excludingId), ct);

    public void Add(Designation designation) => _db.Designations.Add(designation);

    public void Remove(Designation designation) => _db.Designations.Remove(designation);

    public IQueryable<Designation> Query() => _db.Designations.AsNoTracking();
}

public sealed class EmployeeRepository : IEmployeeRepository
{
    private readonly HrDbContext _db;

    public EmployeeRepository(HrDbContext db) => _db = db;

    public Task<Employee?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Employees
            .Include(e => e.Department)
            .Include(e => e.Designation)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

    public Task<Employee?> FindByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        _db.Employees.FirstOrDefaultAsync(e => e.UserId == userId, ct);

    public Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default) =>
        _db.Employees.AnyAsync(e => e.Code == code && (excludingId == null || e.Id != excludingId), ct);

    public Task<bool> EmailExistsAsync(string email, Guid? excludingId = null, CancellationToken ct = default) =>
        _db.Employees.AnyAsync(e => e.Email == email && (excludingId == null || e.Id != excludingId), ct);

    public void Add(Employee employee) => _db.Employees.Add(employee);

    public void Remove(Employee employee) => _db.Employees.Remove(employee);

    public IQueryable<Employee> Query() => _db.Employees.AsNoTracking();
}

/// <summary>
/// Thin unit of work over <see cref="HrDbContext"/>. Gains domain-event drainage when HR starts
/// publishing integration events; the interface already lets that change without touching services.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly HrDbContext _db;

    public UnitOfWork(HrDbContext db) => _db = db;

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
