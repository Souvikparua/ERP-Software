using SmartERP.Common.Models;
using SmartERP.Inventory.Domain.Entities;

namespace SmartERP.Inventory.Application.Dtos;

// ----- Master data (Category / Brand / Unit) --------------------------------------------------
// The three share an identical shape - name, code, active flag - so they share one DTO and one
// pair of request records rather than three near-identical copies. Warehouse differs (it has a
// location) and gets its own below.

public sealed record MasterDataDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}

public sealed record CreateMasterDataRequest(string Name, string Code);

public sealed record UpdateMasterDataRequest(string Name, string Code, bool IsActive);

// ----- Warehouse ------------------------------------------------------------------------------

public sealed record WarehouseDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Location { get; init; }
    public bool IsActive { get; init; }
}

public sealed record CreateWarehouseRequest(string Name, string Code, string? Location);

public sealed record UpdateWarehouseRequest(string Name, string Code, string? Location, bool IsActive);

// ----- Lookups --------------------------------------------------------------------------------

/// <summary>A dropdown option: just enough to render and bind a select.</summary>
public sealed record LookupDto(Guid Id, string Name, string Code);

/// <summary>Everything the product form's dropdowns need, in one round trip.</summary>
public sealed record ProductFormOptionsDto
{
    public IReadOnlyList<LookupDto> Categories { get; init; } = [];
    public IReadOnlyList<LookupDto> Brands { get; init; } = [];
    public IReadOnlyList<LookupDto> Units { get; init; } = [];
    public IReadOnlyList<LookupDto> Warehouses { get; init; } = [];
}

// ----- Product --------------------------------------------------------------------------------

public sealed record ProductDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Sku { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public Guid CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public Guid BrandId { get; init; }
    public string BrandName { get; init; } = string.Empty;
    public Guid UnitId { get; init; }
    public string UnitName { get; init; } = string.Empty;
    public string UnitCode { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public decimal GstRate { get; init; }
    public decimal ReorderLevel { get; init; }
    public decimal CurrentStock { get; init; }
    public bool IsLowStock { get; init; }
    public bool IsActive { get; init; }
    public string? ImageUrl { get; init; }

    /// <summary>Price x current stock. The value of this line sitting on the shelf.</summary>
    public decimal StockValue { get; init; }

    public DateTime CreatedAtUtc { get; init; }
}

public sealed record CreateProductRequest(
    string Name,
    string Sku,
    string? Barcode,
    Guid CategoryId,
    Guid BrandId,
    Guid UnitId,
    decimal Price,
    decimal GstRate,
    decimal ReorderLevel,
    decimal OpeningStock);

public sealed record UpdateProductRequest(
    string Name,
    string? Barcode,
    Guid CategoryId,
    Guid BrandId,
    Guid UnitId,
    decimal Price,
    decimal GstRate,
    decimal ReorderLevel,
    bool IsActive);

/// <summary>Query string for <c>GET /api/products</c>. Extends the shared paging contract.</summary>
public sealed class ProductQuery : PagedRequest
{
    public Guid? CategoryId { get; set; }
    public Guid? BrandId { get; set; }
    public bool? IsActive { get; set; }

    /// <summary>When true, returns only products at or below their reorder level.</summary>
    public bool? LowStockOnly { get; set; }
}

// ----- Stock movements ------------------------------------------------------------------------

public sealed record StockMovementDto
{
    public Guid Id { get; init; }
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string ProductSku { get; init; } = string.Empty;
    public Guid WarehouseId { get; init; }
    public string WarehouseName { get; init; } = string.Empty;
    public StockMovementType Type { get; init; }
    public decimal Quantity { get; init; }
    public decimal BalanceAfter { get; init; }
    public string? Reference { get; init; }
    public string? Reason { get; init; }
    public DateTime OccurredAtUtc { get; init; }
}

/// <summary>
/// A request to move stock. <see cref="Quantity"/> is a positive magnitude for In and Out
/// (the service applies the sign from <see cref="Type"/>); for an Adjustment it is a signed delta,
/// so a stock-take that finds three fewer units sends -3.
/// </summary>
public sealed record RecordStockMovementRequest(
    Guid ProductId,
    Guid WarehouseId,
    StockMovementType Type,
    decimal Quantity,
    string? Reference,
    string? Reason);

public sealed class StockMovementQuery : PagedRequest
{
    public Guid? ProductId { get; set; }
    public Guid? WarehouseId { get; set; }
    public StockMovementType? Type { get; set; }
}

// ----- Dashboard summary ----------------------------------------------------------------------

/// <summary>
/// Aggregate inventory figures for the dashboard. Counts and sums only, within the caller's tenant -
/// no per-record data - so it is exposed to any authenticated user rather than gated behind
/// products:view. This is what makes the dashboard's "Stock Alerts" real.
/// </summary>
public sealed record InventorySummaryDto
{
    public int TotalProducts { get; init; }
    public int ActiveProducts { get; init; }

    /// <summary>Products at or below their reorder level. The "Stock Alerts" figure.</summary>
    public int LowStockCount { get; init; }

    public int OutOfStockCount { get; init; }

    /// <summary>Sum of price x current stock across all products. Inventory on hand, at cost-to-list.</summary>
    public decimal TotalStockValue { get; init; }

    public int TotalWarehouses { get; init; }
}
