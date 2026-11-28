using SmartERP.Common.Abstractions;
using SmartERP.Common.Entities;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Guids;

namespace SmartERP.Inventory.Domain.Entities;

/// <summary>
/// A stock-keeping product. The aggregate root of the Inventory context.
/// </summary>
/// <remarks>
/// <para>
/// Implements <see cref="IHasRowVersion"/> - optimistic concurrency, mapped to a SQL Server
/// <c>rowversion</c>. Stock is the textbook case: two clerks dispatching the last unit at the same
/// instant must not both succeed. Without the row version, the second save silently overwrites the
/// first and the ledger goes wrong; with it, the loser gets a concurrency exception the service
/// turns into a 409.
/// </para>
/// <para>
/// <see cref="CurrentStock"/> is the running balance, changed only through <see cref="ApplyStockDelta"/>
/// so the non-negative rule lives in one place. Per-warehouse balances and transfers are a later
/// enhancement; for now stock is a single total and a movement records which warehouse it touched.
/// </para>
/// </remarks>
public sealed class Product : TenantEntity, IHasRowVersion
{
    private Product() { }

    private Product(
        Guid id, string name, string sku, string? barcode, Guid categoryId, Guid brandId, Guid unitId,
        decimal price, decimal gstRate, decimal reorderLevel, decimal openingStock) : base(id)
    {
        Name = name;
        Sku = sku;
        Barcode = barcode;
        CategoryId = categoryId;
        BrandId = brandId;
        UnitId = unitId;
        Price = price;
        GstRate = gstRate;
        ReorderLevel = reorderLevel;
        CurrentStock = openingStock;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Stock-keeping unit, unique within the tenant. Upper-cased.</summary>
    public string Sku { get; private set; } = string.Empty;

    public string? Barcode { get; private set; }

    public Guid CategoryId { get; private set; }
    public Guid BrandId { get; private set; }
    public Guid UnitId { get; private set; }

    /// <summary>Unit selling price, exclusive of tax.</summary>
    public decimal Price { get; private set; }

    /// <summary>GST rate as a percentage, e.g. 18 for 18%.</summary>
    public decimal GstRate { get; private set; }

    /// <summary>At or below this, the product is "low stock" and shows on the dashboard alert.</summary>
    public decimal ReorderLevel { get; private set; }

    public decimal CurrentStock { get; private set; }

    public bool IsActive { get; private set; }

    public string? ImageUrl { get; private set; }

    public Category Category { get; private set; } = null!;
    public Brand Brand { get; private set; } = null!;
    public Unit Unit { get; private set; } = null!;

    /// <summary>SQL Server rowversion. EF sets it; never assign it by hand.</summary>
    public byte[] RowVersion { get; set; } = [];

    /// <summary>True when stock has fallen to or below the reorder level.</summary>
    public bool IsLowStock => CurrentStock <= ReorderLevel;

    public static Product Create(
        string name, string sku, string? barcode, Guid categoryId, Guid brandId, Guid unitId,
        decimal price, decimal gstRate, decimal reorderLevel, decimal openingStock) =>
        new(SequentialGuid.NewGuid(), Clean(name, nameof(name)), Sku2(sku), Opt(barcode),
            Ref(categoryId, nameof(categoryId)), Ref(brandId, nameof(brandId)), Ref(unitId, nameof(unitId)),
            NonNeg(price, nameof(price)), Gst(gstRate), NonNeg(reorderLevel, nameof(reorderLevel)), NonNeg(openingStock, nameof(openingStock)));

    public static Product Seed(
        Guid id, string name, string sku, string? barcode, Guid categoryId, Guid brandId, Guid unitId,
        decimal price, decimal gstRate, decimal reorderLevel, decimal openingStock)
    {
        if (id == Guid.Empty) throw new ArgumentException("Seed id must be non-empty.", nameof(id));
        return new Product(id, Clean(name, nameof(name)), Sku2(sku), Opt(barcode),
            Ref(categoryId, nameof(categoryId)), Ref(brandId, nameof(brandId)), Ref(unitId, nameof(unitId)),
            NonNeg(price, nameof(price)), Gst(gstRate), NonNeg(reorderLevel, nameof(reorderLevel)), NonNeg(openingStock, nameof(openingStock)));
    }

    /// <summary>Updates the descriptive fields. Stock is NOT changed here - only through movements.</summary>
    public void UpdateDetails(
        string name, string? barcode, Guid categoryId, Guid brandId, Guid unitId,
        decimal price, decimal gstRate, decimal reorderLevel, bool isActive)
    {
        Name = Clean(name, nameof(name));
        Barcode = Opt(barcode);
        CategoryId = Ref(categoryId, nameof(categoryId));
        BrandId = Ref(brandId, nameof(brandId));
        UnitId = Ref(unitId, nameof(unitId));
        Price = NonNeg(price, nameof(price));
        GstRate = Gst(gstRate);
        ReorderLevel = NonNeg(reorderLevel, nameof(reorderLevel));
        IsActive = isActive;
    }

    public void SetImage(string? imageUrl) => ImageUrl = Opt(imageUrl);

    /// <summary>
    /// Applies a signed change to stock and returns the new balance. Positive for a stock-in,
    /// negative for a stock-out. Refuses to take stock below zero - you cannot ship what you do not
    /// have, and a negative balance is corrupt data an auditor will find.
    /// </summary>
    public decimal ApplyStockDelta(decimal delta)
    {
        var next = CurrentStock + delta;
        if (next < 0)
        {
            throw new BusinessRuleException(
                $"Not enough stock: {CurrentStock} available, {-delta} requested.", "INSUFFICIENT_STOCK");
        }

        CurrentStock = next;
        return CurrentStock;
    }

    private static string Clean(string v, string p) { ArgumentException.ThrowIfNullOrWhiteSpace(v, p); return v.Trim(); }
    private static string? Opt(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    private static string Sku2(string s) { ArgumentException.ThrowIfNullOrWhiteSpace(s); return s.Trim().ToUpperInvariant(); }
    private static Guid Ref(Guid id, string p) => id == Guid.Empty ? throw new ArgumentException($"{p} is required.", p) : id;
    private static decimal NonNeg(decimal v, string p) => v < 0 ? throw new ArgumentOutOfRangeException(p, $"{p} cannot be negative.") : v;
    private static decimal Gst(decimal v) => v is < 0 or > 100 ? throw new ArgumentOutOfRangeException(nameof(v), "GST rate must be between 0 and 100.") : v;
}
