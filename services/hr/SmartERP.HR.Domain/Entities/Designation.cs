using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.HR.Domain.Entities;

/// <summary>
/// A job title an employee holds: Software Engineer, Accountant, Sales Executive.
/// </summary>
/// <remarks>
/// Master data, tenant-scoped. Kept separate from <see cref="Department"/> because the two vary
/// independently - a "Manager" designation exists across Engineering and Sales alike.
/// </remarks>
public sealed class Designation : TenantEntity
{
    private Designation() { }

    private Designation(Guid id, string title, string code) : base(id)
    {
        Title = title;
        Code = code;
        IsActive = true;
    }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Short code, unique within the tenant, e.g. "SE". Upper-cased.</summary>
    public string Code { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public static Designation Create(string title, string code) =>
        new(SequentialGuid.NewGuid(), Clean(title), NormaliseCode(code));

    public static Designation Seed(Guid id, string title, string code)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded designation id must be non-empty.", nameof(id));
        }

        return new Designation(id, Clean(title), NormaliseCode(code));
    }

    public void Update(string title, string code)
    {
        Title = Clean(title);
        Code = NormaliseCode(code);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static string Clean(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value.Trim();
    }

    private static string NormaliseCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code.Trim().ToUpperInvariant();
    }
}
