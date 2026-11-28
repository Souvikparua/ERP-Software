namespace SmartERP.Inventory.Domain;

/// <summary>
/// Deterministic ids for Inventory's seeded master data. Hand-picked v4 GUIDs, stable across
/// environments so the seeder is idempotent and products can reference categories/brands/units by
/// a known id - the same reasoning as HR's <c>HrSeedIds</c>.
/// </summary>
public static class InventorySeedIds
{
    public static class Categories
    {
        public static readonly Guid Electronics = new("e0000001-0001-4a5b-9c6d-000000000001");
        public static readonly Guid Furniture = new("e0000001-0002-4a5b-9c6d-000000000002");
        public static readonly Guid Stationery = new("e0000001-0003-4a5b-9c6d-000000000003");
    }

    public static class Brands
    {
        public static readonly Guid Dell = new("e0000002-0001-4a5b-9c6d-000000000001");
        public static readonly Guid Samsung = new("e0000002-0002-4a5b-9c6d-000000000002");
        public static readonly Guid Godrej = new("e0000002-0003-4a5b-9c6d-000000000003");
        public static readonly Guid Generic = new("e0000002-0004-4a5b-9c6d-000000000004");
    }

    public static class Units
    {
        public static readonly Guid Piece = new("e0000003-0001-4a5b-9c6d-000000000001");
        public static readonly Guid Box = new("e0000003-0002-4a5b-9c6d-000000000002");
        public static readonly Guid Kilogram = new("e0000003-0003-4a5b-9c6d-000000000003");
    }

    public static class Warehouses
    {
        public static readonly Guid Main = new("e0000004-0001-4a5b-9c6d-000000000001");
        public static readonly Guid Secondary = new("e0000004-0002-4a5b-9c6d-000000000002");
    }

    public static class Products
    {
        public static readonly Guid Laptop = new("e0000005-0001-4a5b-9c6d-000000000001");
        public static readonly Guid Monitor = new("e0000005-0002-4a5b-9c6d-000000000002");
        public static readonly Guid OfficeChair = new("e0000005-0003-4a5b-9c6d-000000000003");
        public static readonly Guid Notebook = new("e0000005-0004-4a5b-9c6d-000000000004");
        public static readonly Guid Pen = new("e0000005-0005-4a5b-9c6d-000000000005");
    }
}
