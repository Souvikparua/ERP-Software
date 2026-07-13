using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.HR.Domain.Entities;

/// <summary>Where an employee stands with the company. Persisted as an int, never the string name.</summary>
public enum EmploymentStatus
{
    Active = 1,
    OnLeave = 2,
    Suspended = 3,
    Terminated = 4,
}

/// <summary>
/// A person employed by the company. The aggregate root of the HR context.
/// </summary>
/// <remarks>
/// <para>
/// Tenant-scoped. <see cref="DepartmentId"/> and <see cref="DesignationId"/> reference master data in
/// the same service, so they are real navigations. <see cref="UserId"/> points at a login in the
/// Identity service and is therefore a bare <see cref="Guid"/> - no foreign key crosses a service
/// boundary - set by the <c>UserCreated</c> consumer when a login is created for this employee.
/// </para>
/// <para>
/// Salary lives here for now; when Payroll is built it moves behind that module's stricter access,
/// and this column becomes a reference. Flagged so it is not forgotten.
/// </para>
/// </remarks>
public sealed class Employee : TenantEntity
{
    private Employee() { }

    private Employee(
        Guid id, string code, string firstName, string lastName, string email,
        string? phone, Guid departmentId, Guid? designationId, DateOnly joiningDate, decimal salary) : base(id)
    {
        Code = code;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Phone = phone;
        DepartmentId = departmentId;
        DesignationId = designationId;
        JoiningDate = joiningDate;
        Salary = salary;
        Status = EmploymentStatus.Active;
    }

    /// <summary>Human-facing employee code, unique within the tenant, e.g. "EMP-0001".</summary>
    public string Code { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string LastName { get; private set; } = string.Empty;

    /// <summary>Convenience only. Not mapped - search and sort use the two name columns.</summary>
    public string FullName => $"{FirstName} {LastName}".Trim();

    public string Email { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid? DesignationId { get; private set; }

    public DateOnly JoiningDate { get; private set; }

    public decimal Salary { get; private set; }

    public EmploymentStatus Status { get; private set; }

    /// <summary>Relative path to the uploaded profile photo, or null.</summary>
    public string? PhotoUrl { get; private set; }

    /// <summary>The Identity login linked to this employee, if one has been created. Cross-service id.</summary>
    public Guid? UserId { get; private set; }

    public Department Department { get; private set; } = null!;

    public Designation? Designation { get; private set; }

    public static Employee Create(
        string code, string firstName, string lastName, string email, string? phone,
        Guid departmentId, Guid? designationId, DateOnly joiningDate, decimal salary)
    {
        if (departmentId == Guid.Empty)
        {
            throw new ArgumentException("An employee must belong to a department.", nameof(departmentId));
        }

        return new Employee(
            SequentialGuid.NewGuid(),
            NormaliseCode(code), Clean(firstName, nameof(firstName)), Clean(lastName, nameof(lastName)),
            NormaliseEmail(email), CleanOptional(phone), departmentId, designationId,
            joiningDate, ValidateSalary(salary));
    }

    public static Employee Seed(
        Guid id, string code, string firstName, string lastName, string email,
        Guid departmentId, Guid? designationId, DateOnly joiningDate, decimal salary)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded employee id must be non-empty.", nameof(id));
        }

        return new Employee(
            id, NormaliseCode(code), Clean(firstName, nameof(firstName)), Clean(lastName, nameof(lastName)),
            NormaliseEmail(email), null, departmentId, designationId, joiningDate, ValidateSalary(salary));
    }

    public void UpdateDetails(
        string firstName, string lastName, string email, string? phone,
        Guid departmentId, Guid? designationId, DateOnly joiningDate, decimal salary)
    {
        if (departmentId == Guid.Empty)
        {
            throw new ArgumentException("An employee must belong to a department.", nameof(departmentId));
        }

        FirstName = Clean(firstName, nameof(firstName));
        LastName = Clean(lastName, nameof(lastName));
        Email = NormaliseEmail(email);
        Phone = CleanOptional(phone);
        DepartmentId = departmentId;
        DesignationId = designationId;
        JoiningDate = joiningDate;
        Salary = ValidateSalary(salary);
    }

    public void ChangeStatus(EmploymentStatus status) => Status = status;

    public void SetPhoto(string? photoUrl) => PhotoUrl = CleanOptional(photoUrl);

    /// <summary>
    /// Links this employee to an Identity login. Idempotent - re-linking the same user is a no-op,
    /// which matters because the <c>UserCreated</c> consumer may see the same event more than once.
    /// </summary>
    public void LinkUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id cannot be empty.", nameof(userId));
        }

        UserId = userId;
    }

    private static string Clean(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        return value.Trim();
    }

    private static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormaliseEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return email.Trim().ToLowerInvariant();
    }

    private static string NormaliseCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code.Trim().ToUpperInvariant();
    }

    private static decimal ValidateSalary(decimal salary)
    {
        if (salary < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(salary), "Salary cannot be negative.");
        }

        return salary;
    }
}
