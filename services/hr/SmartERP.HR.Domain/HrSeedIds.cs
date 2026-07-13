namespace SmartERP.HR.Domain;

/// <summary>
/// Deterministic ids for HR's seeded master data. Hand-picked v4 GUIDs, stable across environments -
/// the same reasoning as Identity's <c>SeedIds</c>.
/// </summary>
public static class HrSeedIds
{
    public static class Departments
    {
        public static readonly Guid Engineering = new("d0000001-0001-4a5b-9c6d-000000000001");
        public static readonly Guid HumanResources = new("d0000001-0002-4a5b-9c6d-000000000002");
        public static readonly Guid Sales = new("d0000001-0003-4a5b-9c6d-000000000003");
        public static readonly Guid Finance = new("d0000001-0004-4a5b-9c6d-000000000004");
        public static readonly Guid Operations = new("d0000001-0005-4a5b-9c6d-000000000005");
    }

    public static class Designations
    {
        public static readonly Guid SoftwareEngineer = new("d0000002-0001-4a5b-9c6d-000000000001");
        public static readonly Guid SeniorEngineer = new("d0000002-0002-4a5b-9c6d-000000000002");
        public static readonly Guid Manager = new("d0000002-0003-4a5b-9c6d-000000000003");
        public static readonly Guid Accountant = new("d0000002-0004-4a5b-9c6d-000000000004");
        public static readonly Guid SalesExecutive = new("d0000002-0005-4a5b-9c6d-000000000005");
    }
}
