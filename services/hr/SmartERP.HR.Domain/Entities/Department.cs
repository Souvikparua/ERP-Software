using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.HR.Domain.Entities;

/// <summary>
/// An organisational unit an employee belongs to: Engineering, Finance, Sales.
/// </summary>
/// <remarks>
/// Tenant-scoped (<see cref="TenantEntity"/>): each company has its own departments, isolated by the
/// global query filter. <see cref="Head"/> is a plain name rather than an employee reference, to keep
/// departments free of a circular dependency on employees - a department head is set as text and can
/// be promoted to an employee link when the org-chart feature lands.
/// </remarks>
public sealed class Department : TenantEntity
{
    /// <summary>EF materialisation constructor. Do not call.</summary>
    private Department() { }

    private Department(Guid id, string name, string code, string? head) : base(id)
    {
        Name = name;
        Code = code;
        Head = head;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Short code, unique within the tenant, e.g. "ENG". Upper-cased on the way in.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The department head's name. Optional.</summary>
    public string? Head { get; private set; }

    public bool IsActive { get; private set; }

    public static Department Create(string name, string code, string? head = null) =>
        new(SequentialGuid.NewGuid(), Clean(name, nameof(name)), NormaliseCode(code), CleanOptional(head));

    /// <summary>Deterministic-id factory for the seeder. See <c>Identity</c>'s entities for the reasoning.</summary>
    public static Department Seed(Guid id, string name, string code, string? head)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded department id must be non-empty.", nameof(id));
        }

        return new Department(id, Clean(name, nameof(name)), NormaliseCode(code), CleanOptional(head));
    }

    public void Update(string name, string code, string? head)
    {
        Name = Clean(name, nameof(name));
        Code = NormaliseCode(code);
        Head = CleanOptional(head);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static string Clean(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        return value.Trim();
    }

    private static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormaliseCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code.Trim().ToUpperInvariant();
    }
}
