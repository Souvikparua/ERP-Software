using SmartERP.Common.Entities;
using SmartERP.Common.Guids;

namespace SmartERP.Inventory.Domain.Entities;

/// <summary>How a stock movement changed the balance.</summary>
public enum StockMovementType
{
    /// <summary>Goods received - a purchase, a return inward. Increases stock.</summary>
    In = 1,

    /// <summary>Goods issued - a sale, a return outward, damage. Decreases stock.</summary>
    Out = 2,

    /// <summary>A correction after a physical count. Can be up or down.</summary>
    Adjustment = 3,
}

/// <summary>
/// An immutable ledger line: one change to one product's stock, at one warehouse, at one moment.
/// The product's running balance is derived by applying these in order; <see cref="BalanceAfter"/>
/// snapshots what it became so history reads without replaying the whole ledger.
/// </summary>
public sealed class StockMovement : TenantEntity
{
    private StockMovement() { }

    private StockMovement(
        Guid id, Guid productId, Guid warehouseId, StockMovementType type,
        decimal quantity, decimal balanceAfter, string? reference, string? reason) : base(id)
    {
        ProductId = productId;
        WarehouseId = warehouseId;
        Type = type;
        Quantity = quantity;
        BalanceAfter = balanceAfter;
        Reference = reference;
        Reason = reason;
        OccurredAtUtc = DateTime.UtcNow;
    }

    public Guid ProductId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public StockMovementType Type { get; private set; }

    /// <summary>
    /// The signed change to stock: positive for a stock-in, negative for a stock-out or a downward
    /// adjustment. Storing the sign (rather than a magnitude plus the type) means the balance is a
    /// plain SUM over this column.
    /// </summary>
    public decimal Quantity { get; private set; }

    /// <summary>The product's balance immediately after this movement was applied.</summary>
    public decimal BalanceAfter { get; private set; }

    /// <summary>An external document number - PO, invoice, GRN - if any.</summary>
    public string? Reference { get; private set; }

    /// <summary>Free-text note, e.g. "damaged in transit".</summary>
    public string? Reason { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    public Product Product { get; private set; } = null!;
    public Warehouse Warehouse { get; private set; } = null!;

    /// <summary>
    /// Records a movement. <paramref name="signedQuantity"/> is already signed - positive in,
    /// negative out - and <paramref name="balanceAfter"/> is the product balance once it is applied.
    /// </summary>
    public static StockMovement Record(
        Guid productId, Guid warehouseId, StockMovementType type,
        decimal signedQuantity, decimal balanceAfter, string? reference, string? reason) =>
        new(SequentialGuid.NewGuid(), Ref(productId, nameof(productId)), Ref(warehouseId, nameof(warehouseId)),
            type, signedQuantity, balanceAfter, Opt(reference), Opt(reason));

    private static Guid Ref(Guid id, string p) => id == Guid.Empty ? throw new ArgumentException($"{p} is required.", p) : id;
    private static string? Opt(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
