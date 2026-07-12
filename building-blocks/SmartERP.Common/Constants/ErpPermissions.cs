namespace SmartERP.Common.Constants;

/// <summary>
/// The verbs in the permission matrix. A permission is a <c>module:action</c> pair, e.g.
/// <c>employees:approve</c>.
/// </summary>
/// <remarks>
/// These are the columns of the fine-grained matrix that replaces coarse role checks. A role no
/// longer implies "can do everything HR"; it is composed of explicit <c>module:action</c> grants, so
/// "HR may create employees but only a manager may approve leave" is data, not code.
/// </remarks>
public static class ErpActions
{
    public const string View = "view";
    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";
    public const string Approve = "approve";
    public const string Reject = "reject";
    public const string Export = "export";
    public const string Import = "import";
    public const string Print = "print";

    public static readonly IReadOnlyList<string> All =
        [View, Create, Update, Delete, Approve, Reject, Export, Import, Print];
}

/// <summary>
/// The modules a permission can apply to - the rows of the matrix.
/// </summary>
/// <remarks>
/// Kebab-case, stable identifiers. A module maps loosely to a screen or an aggregate; it is not the
/// same as a microservice (Inventory the service owns <c>products</c>, <c>stock</c> and
/// <c>warehouses</c>). Add a module here and to <see cref="ErpPermissions.Matrix"/> when its service
/// lands - do not invent permission strings ad hoc at a call site.
/// </remarks>
public static class ErpModules
{
    // Administration (Identity)
    public const string Users = "users";
    public const string Roles = "roles";
    public const string Tenants = "tenants";

    // HR
    public const string Employees = "employees";
    public const string Departments = "departments";
    public const string Leave = "leave";
    public const string Attendance = "attendance";

    // Inventory
    public const string Products = "products";
    public const string Stock = "stock";
    public const string Warehouses = "warehouses";

    // Sales
    public const string Customers = "customers";
    public const string Sales = "sales";

    // Purchase
    public const string Vendors = "vendors";
    public const string Purchases = "purchases";

    // Finance
    public const string Expenses = "expenses";

    // Reporting
    public const string Reports = "reports";
}

/// <summary>
/// The catalogue of every valid permission, and the default grants each seeded role receives.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Matrix"/> lists, per module, the actions that actually make sense there - a report can
/// be viewed and exported but never "approved", so <c>reports:approve</c> is not a permission that
/// exists. Generating the full cartesian product instead would let a UI offer, and an admin grant,
/// meaningless permissions.
/// </para>
/// <para>
/// <see cref="DefaultRoleGrants"/> is what the seeder writes into <c>RolePermissions</c>. It is the
/// starting point, not a cage: once seeded, an administrator edits grants per role in the database.
/// Admin is granted everything explicitly rather than through a bypass, so an audit of "who can
/// delete invoices" returns a row rather than a special case.
/// </para>
/// </remarks>
public static class ErpPermissions
{
    /// <summary>Composes a <c>module:action</c> permission string.</summary>
    public static string For(string module, string action) => $"{module}:{action}";

    private static readonly string[] Crud = [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Delete];

    private static readonly string[] CrudExport =
        [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Delete, ErpActions.Export];

    private static readonly string[] FullDocument =
    [
        ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Delete,
        ErpActions.Approve, ErpActions.Reject, ErpActions.Export, ErpActions.Print
    ];

    /// <summary>Module to the actions that are valid on it.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Matrix =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [ErpModules.Users] = Crud,
            [ErpModules.Roles] = Crud,
            [ErpModules.Tenants] = [ErpActions.View, ErpActions.Create, ErpActions.Update],

            [ErpModules.Employees] = [.. CrudExport, ErpActions.Import, ErpActions.Print],
            [ErpModules.Departments] = Crud,
            [ErpModules.Leave] = [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Approve, ErpActions.Reject],
            [ErpModules.Attendance] = [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Export],

            [ErpModules.Products] = [.. CrudExport, ErpActions.Import, ErpActions.Print],
            [ErpModules.Stock] = [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Approve, ErpActions.Export],
            [ErpModules.Warehouses] = Crud,

            [ErpModules.Customers] = [.. CrudExport, ErpActions.Import],
            [ErpModules.Sales] = FullDocument,

            [ErpModules.Vendors] = CrudExport,
            [ErpModules.Purchases] = FullDocument,

            [ErpModules.Expenses] = [ErpActions.View, ErpActions.Create, ErpActions.Update, ErpActions.Delete, ErpActions.Approve, ErpActions.Reject],

            [ErpModules.Reports] = [ErpActions.View, ErpActions.Export, ErpActions.Print],
        };

    /// <summary>Every valid permission string, in a stable order. The catalogue the seeder writes.</summary>
    public static readonly IReadOnlyList<string> Catalogue =
        Matrix.SelectMany(m => m.Value.Select(a => For(m.Key, a)))
              .OrderBy(p => p, StringComparer.Ordinal)
              .ToArray();

    /// <summary>Everything a module allows - the natural grant for a role that owns that module.</summary>
    private static IEnumerable<string> AllOf(params string[] modules) =>
        modules.SelectMany(m => Matrix[m].Select(a => For(m, a)));

    /// <summary>Read-only across a set of modules - view, export, print where offered.</summary>
    private static IEnumerable<string> ReadOnlyOf(params string[] modules) =>
        modules.SelectMany(m => Matrix[m]
            .Where(a => a is ErpActions.View or ErpActions.Export or ErpActions.Print)
            .Select(a => For(m, a)));

    /// <summary>
    /// Role name to the permissions the seeder grants it. Admin gets the entire catalogue;
    /// each functional role gets its own modules plus read access to the dashboard's report figures.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> DefaultRoleGrants =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [ErpRoles.Admin] = Catalogue.ToArray(),

            [ErpRoles.HR] =
            [
                .. AllOf(ErpModules.Employees, ErpModules.Departments, ErpModules.Leave, ErpModules.Attendance),
                .. ReadOnlyOf(ErpModules.Reports)
            ],

            [ErpRoles.Sales] =
            [
                .. AllOf(ErpModules.Customers, ErpModules.Sales),
                .. ReadOnlyOf(ErpModules.Products, ErpModules.Reports)
            ],

            [ErpRoles.Inventory] =
            [
                .. AllOf(ErpModules.Products, ErpModules.Stock, ErpModules.Warehouses, ErpModules.Vendors, ErpModules.Purchases),
                .. ReadOnlyOf(ErpModules.Reports)
            ],

            // The floor. An ordinary employee sees the dashboard's figures and their own records;
            // "their own" is enforced by row ownership in each module, not by a grant here.
            [ErpRoles.Employee] =
            [
                For(ErpModules.Leave, ErpActions.View),
                For(ErpModules.Leave, ErpActions.Create),
                For(ErpModules.Attendance, ErpActions.View),
                For(ErpModules.Attendance, ErpActions.Create),
                For(ErpModules.Reports, ErpActions.View)
            ],
        };

    /// <summary>True when <paramref name="permission"/> is a real <c>module:action</c> in the catalogue.</summary>
    public static bool IsValid(string permission)
    {
        var parts = permission.Split(':', 2);
        return parts.Length == 2
            && Matrix.TryGetValue(parts[0], out var actions)
            && actions.Contains(parts[1]);
    }
}
