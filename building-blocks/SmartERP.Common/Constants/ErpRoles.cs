namespace SmartERP.Common.Constants;

/// <summary>
/// The five roles SmartERP ships with. String constants, not an enum, because they travel as
/// JWT claim values and end up in <c>[Authorize(Roles = ...)]</c> attributes, which take strings.
/// </summary>
/// <remarks>
/// A user may hold several roles; a warehouse supervisor is commonly <c>Inventory</c> + <c>Employee</c>.
/// Authorisation should be written against <see cref="ErpPolicies"/> rather than these names directly,
/// so that "who may approve leave" can change without editing every controller.
/// </remarks>
public static class ErpRoles
{
    /// <summary>Unrestricted. Manages users, roles, and master data. Grant sparingly.</summary>
    public const string Admin = "Admin";

    /// <summary>Employees, departments, leave approval, attendance, payroll-adjacent data.</summary>
    public const string HR = "HR";

    /// <summary>Customers, quotations, sales orders, invoices, receipts.</summary>
    public const string Sales = "Sales";

    /// <summary>Products, warehouses, stock movements, purchase orders, goods receipt.</summary>
    public const string Inventory = "Inventory";

    /// <summary>
    /// The floor. Every authenticated user holds this. Grants the dashboard, one's own profile,
    /// one's own attendance and leave - and nothing else.
    /// </summary>
    public const string Employee = "Employee";

    /// <summary>All roles, for seeding and for validating a role name at the boundary.</summary>
    public static readonly IReadOnlyList<string> All = [Admin, HR, Sales, Inventory, Employee];

    /// <summary>
    /// True when <paramref name="role"/> is one of the five. Case-sensitive on purpose:
    /// <c>"admin"</c> is not a role, and silently accepting it invites a claim mismatch
    /// that only shows up as a mysterious 403.
    /// </summary>
    public static bool IsValid(string? role) =>
        !string.IsNullOrWhiteSpace(role) && All.Contains(role, StringComparer.Ordinal);
}
