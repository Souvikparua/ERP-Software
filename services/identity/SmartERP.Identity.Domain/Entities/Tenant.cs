using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// A company using SmartERP. The unit of data isolation.
/// </summary>
/// <remarks>
/// <para>
/// Global, not tenant-scoped: a <see cref="Tenant"/> cannot belong to a tenant, it defines one. Every
/// <c>TenantEntity</c> row carries this row's <see cref="BaseEntity.Id"/> in its <c>TenantId</c>.
/// </para>
/// <para>
/// The model is shared-database: all tenants live in the same tables, separated by the global query
/// filter. <see cref="Code"/> exists for the multi-tenant login flow that comes later - a stable slug
/// a subdomain or a login form can name to say "authenticate me against <em>this</em> company", since
/// a username is only unique within a tenant.
/// </para>
/// </remarks>
public sealed class Tenant : AuditableEntity
{
    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private Tenant() { }

    private Tenant(Guid id, string name, string code) : base(id)
    {
        Name = name;
        Code = code;
        IsActive = true;
    }

    /// <summary>Display name, e.g. "SmartERP Headquarters".</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Stable, lower-case, URL-safe slug, e.g. "hq". Unique across tenants and immutable - it will end
    /// up in subdomains, links and support tickets, and renaming it would break every one of them.
    /// </summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>A deactivated tenant's users cannot sign in. The rows remain for audit and billing.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Creates a seeded tenant with a deterministic id. See <see cref="Role.Seed"/>.</summary>
    public static Tenant Seed(Guid id, string name, string code)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded tenant id must be deterministic and non-empty.", nameof(id));
        }

        return new Tenant(id, Validate(name, nameof(name)), NormaliseCode(code));
    }

    public static Tenant Create(string name, string code) =>
        new(SequentialGuid.NewGuid(), Validate(name, nameof(name)), NormaliseCode(code));

    public void Rename(string name) => Name = Validate(name, nameof(name));

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private static string Validate(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        return value.Trim();
    }

    /// <summary>Slugs are lower-case and trimmed, so "HQ" and "hq" are the same tenant code.</summary>
    private static string NormaliseCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code.Trim().ToLowerInvariant();
    }
}
