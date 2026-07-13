namespace SmartERP.Common.Constants;

/// <summary>
/// Well-known ids and values shared across services.
/// </summary>
/// <remarks>
/// The default tenant is the one a single-company deployment runs as, and the tenant every service's
/// seed data belongs to. It lives here, in the shared kernel, so Identity (which creates the tenant)
/// and HR (which seeds departments into it) reference one constant rather than each hard-coding the
/// same GUID and drifting apart the day one of them is mistyped.
/// </remarks>
public static class ErpDefaults
{
    /// <summary>The default tenant's deterministic id. Created by the Identity seeder.</summary>
    public static readonly Guid DefaultTenantId = new("c1d2e3f4-0001-4a5b-9c6d-000000000001");

    public const string DefaultTenantName = "SmartERP Headquarters";

    public const string DefaultTenantCode = "hq";
}
