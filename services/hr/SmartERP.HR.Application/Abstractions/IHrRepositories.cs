using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Abstractions;

/// <summary>Reads and writes <see cref="Department"/> rows.</summary>
public interface IDepartmentRepository
{
    Task<Department?> FindByIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default);

    /// <summary>True when any non-deleted employee still belongs to this department.</summary>
    Task<bool> HasEmployeesAsync(Guid departmentId, CancellationToken ct = default);

    void Add(Department department);

    void Remove(Department department);

    /// <summary>No-tracking composition source for list screens. Tenant filter applies automatically.</summary>
    IQueryable<Department> Query();
}

/// <summary>Reads and writes <see cref="Designation"/> rows.</summary>
public interface IDesignationRepository
{
    Task<Designation?> FindByIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default);

    void Add(Designation designation);

    void Remove(Designation designation);

    IQueryable<Designation> Query();
}

/// <summary>Reads and writes <see cref="Employee"/> aggregates.</summary>
public interface IEmployeeRepository
{
    Task<Employee?> FindByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Finds the employee a login was created for, so the UserCreated consumer can link it.</summary>
    Task<Employee?> FindByUserIdAsync(Guid userId, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default);

    Task<bool> EmailExistsAsync(string email, Guid? excludingId = null, CancellationToken ct = default);

    void Add(Employee employee);

    void Remove(Employee employee);

    IQueryable<Employee> Query();
}

/// <summary>Commits the unit of work.</summary>
/// <remarks>
/// Thin for now - HR publishes no integration events yet, so this is a SaveChanges wrapper. It gains
/// domain-event drainage (like Identity's) the day Reporting consumes <c>EmployeeCreated</c>; the
/// service layer already depends on this abstraction, so that change touches no call site.
/// </remarks>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
