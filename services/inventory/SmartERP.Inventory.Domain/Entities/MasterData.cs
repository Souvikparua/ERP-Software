using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.Inventory.Domain.Entities;

/// <summary>A product category: Electronics, Furniture, Stationery.</summary>
public sealed class Category : TenantEntity
{
    private Category() { }
    private Category(Guid id, string name, string code) : base(id) { Name = name; Code = code; IsActive = true; }

    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }

    public static Category Create(string name, string code) => new(SequentialGuid.NewGuid(), Clean(name), Code2(code));
    public static Category Seed(Guid id, string name, string code) => new(NonEmpty(id), Clean(name), Code2(code));
    public void Update(string name, string code) { Name = Clean(name); Code = Code2(code); }
    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;

    internal static string Clean(string v) { ArgumentException.ThrowIfNullOrWhiteSpace(v); return v.Trim(); }
    internal static string Code2(string c) { ArgumentException.ThrowIfNullOrWhiteSpace(c); return c.Trim().ToUpperInvariant(); }
    internal static Guid NonEmpty(Guid id) => id == Guid.Empty ? throw new ArgumentException("Seed id must be non-empty.", nameof(id)) : id;
}

/// <summary>A product brand: Dell, Samsung, Godrej.</summary>
public sealed class Brand : TenantEntity
{
    private Brand() { }
    private Brand(Guid id, string name, string code) : base(id) { Name = name; Code = code; IsActive = true; }

    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }

    public static Brand Create(string name, string code) => new(SequentialGuid.NewGuid(), Category.Clean(name), Category.Code2(code));
    public static Brand Seed(Guid id, string name, string code) => new(Category.NonEmpty(id), Category.Clean(name), Category.Code2(code));
    public void Update(string name, string code) { Name = Category.Clean(name); Code = Category.Code2(code); }
    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;
}

/// <summary>A unit of measure: Piece (PCS), Kilogram (KG), Box (BOX).</summary>
public sealed class Unit : TenantEntity
{
    private Unit() { }
    private Unit(Guid id, string name, string code) : base(id) { Name = name; Code = code; IsActive = true; }

    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }

    public static Unit Create(string name, string code) => new(SequentialGuid.NewGuid(), Category.Clean(name), Category.Code2(code));
    public static Unit Seed(Guid id, string name, string code) => new(Category.NonEmpty(id), Category.Clean(name), Category.Code2(code));
    public void Update(string name, string code) { Name = Category.Clean(name); Code = Category.Code2(code); }
    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;
}

/// <summary>A physical stock location. Stock movements record which warehouse they happened in.</summary>
public sealed class Warehouse : TenantEntity
{
    private Warehouse() { }
    private Warehouse(Guid id, string name, string code, string? location) : base(id)
    {
        Name = name; Code = code; Location = location; IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string? Location { get; private set; }
    public bool IsActive { get; private set; }

    public static Warehouse Create(string name, string code, string? location) =>
        new(SequentialGuid.NewGuid(), Category.Clean(name), Category.Code2(code), Opt(location));
    public static Warehouse Seed(Guid id, string name, string code, string? location) =>
        new(Category.NonEmpty(id), Category.Clean(name), Category.Code2(code), Opt(location));
    public void Update(string name, string code, string? location) { Name = Category.Clean(name); Code = Category.Code2(code); Location = Opt(location); }
    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;

    private static string? Opt(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
