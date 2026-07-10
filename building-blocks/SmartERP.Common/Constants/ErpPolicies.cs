namespace SmartERP.Common.Constants;

/// <summary>
/// Named authorisation policies. Controllers say <em>what capability</em> an action needs
/// (<c>CanApproveLeave</c>); this file decides <em>which roles</em> currently have it.
/// </summary>
/// <remarks>
/// <para>
/// The indirection earns its keep the first time the business says "let team leads approve leave
/// too". With <c>[Authorize(Roles = "Admin,HR")]</c> scattered across controllers that is a
/// find-and-replace across seven services, and you will miss one. With policies it is a single
/// edit to <see cref="PolicyRoles"/>.
/// </para>
/// <para>
/// Registered centrally in each API's DI setup by iterating <see cref="PolicyRoles"/>, so adding a
/// policy here makes it available everywhere without further wiring.
/// </para>
/// </remarks>
public static class ErpPolicies
{
    // ----- Identity / administration -----
    public const string CanManageUsers = nameof(CanManageUsers);
    public const string CanManageRoles = nameof(CanManageRoles);

    // ----- HR -----
    public const string CanManageEmployees = nameof(CanManageEmployees);
    public const string CanManageDepartments = nameof(CanManageDepartments);
    public const string CanApproveLeave = nameof(CanApproveLeave);
    public const string CanViewAttendanceReport = nameof(CanViewAttendanceReport);

    // ----- Inventory -----
    public const string CanManageProducts = nameof(CanManageProducts);
    public const string CanManageStock = nameof(CanManageStock);
    public const string CanManageWarehouses = nameof(CanManageWarehouses);

    // ----- Sales -----
    public const string CanManageCustomers = nameof(CanManageCustomers);
    public const string CanManageSales = nameof(CanManageSales);
    public const string CanRecordPayment = nameof(CanRecordPayment);

    // ----- Purchase -----
    public const string CanManageVendors = nameof(CanManageVendors);
    public const string CanManagePurchases = nameof(CanManagePurchases);

    // ----- Finance -----
    public const string CanManageExpenses = nameof(CanManageExpenses);

    // ----- Reporting -----
    public const string CanViewReports = nameof(CanViewReports);
    public const string CanExportReports = nameof(CanExportReports);

    /// <summary>
    /// Policy name to the roles that satisfy it. A user needs <em>any one</em> of the listed roles.
    /// </summary>
    /// <remarks>
    /// <see cref="ErpRoles.Admin"/> appears in every entry rather than being special-cased with a
    /// bypass. An explicit table is greppable and auditable; an implicit "admin can do anything"
    /// branch in a handler is neither, and is where privilege-escalation bugs hide.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string[]> PolicyRoles =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [CanManageUsers] = [ErpRoles.Admin],
            [CanManageRoles] = [ErpRoles.Admin],

            [CanManageEmployees] = [ErpRoles.Admin, ErpRoles.HR],
            [CanManageDepartments] = [ErpRoles.Admin, ErpRoles.HR],
            [CanApproveLeave] = [ErpRoles.Admin, ErpRoles.HR],
            [CanViewAttendanceReport] = [ErpRoles.Admin, ErpRoles.HR],

            [CanManageProducts] = [ErpRoles.Admin, ErpRoles.Inventory],
            [CanManageStock] = [ErpRoles.Admin, ErpRoles.Inventory],
            [CanManageWarehouses] = [ErpRoles.Admin, ErpRoles.Inventory],

            [CanManageCustomers] = [ErpRoles.Admin, ErpRoles.Sales],
            [CanManageSales] = [ErpRoles.Admin, ErpRoles.Sales],
            [CanRecordPayment] = [ErpRoles.Admin, ErpRoles.Sales],

            [CanManageVendors] = [ErpRoles.Admin, ErpRoles.Inventory],
            [CanManagePurchases] = [ErpRoles.Admin, ErpRoles.Inventory],

            [CanManageExpenses] = [ErpRoles.Admin],

            // Everyone authenticated may read the dashboard's aggregate figures.
            // Exporting a full employee-salary spreadsheet is another matter.
            [CanViewReports] = [ErpRoles.Admin, ErpRoles.HR, ErpRoles.Sales, ErpRoles.Inventory],
            [CanExportReports] = [ErpRoles.Admin, ErpRoles.HR, ErpRoles.Sales, ErpRoles.Inventory]
        };
}
