using Riok.Mapperly.Abstractions;
using SmartERP.Inventory.Application.Dtos;
using SmartERP.Inventory.Domain.Entities;

namespace SmartERP.Inventory.Application.Mapping;

/// <summary>
/// Category, Brand and Unit are the same three fields, so their projection is a one-line record
/// constructor rather than three near-identical Mapperly declarations with nine ignore attributes
/// each. Mapperly earns its keep on the richer types below (Product, StockMovement, Warehouse),
/// where the ignore discipline actually catches a leaked field; here it would be ceremony.
/// </summary>
public static class MasterDataMapper
{
    public static MasterDataDto ToDto(Category c) => new() { Id = c.Id, Name = c.Name, Code = c.Code, IsActive = c.IsActive };
    public static MasterDataDto ToDto(Brand b) => new() { Id = b.Id, Name = b.Name, Code = b.Code, IsActive = b.IsActive };
    public static MasterDataDto ToDto(Unit u) => new() { Id = u.Id, Name = u.Name, Code = u.Code, IsActive = u.IsActive };

    public static LookupDto ToLookup(Category c) => new(c.Id, c.Name, c.Code);
    public static LookupDto ToLookup(Brand b) => new(b.Id, b.Name, b.Code);
    public static LookupDto ToLookup(Unit u) => new(u.Id, u.Name, u.Code);
    public static LookupDto ToLookup(Warehouse w) => new(w.Id, w.Name, w.Code);
}

[Mapper]
public static partial class WarehouseMapper
{
    [MapperIgnoreSource(nameof(Warehouse.TenantId))]
    [MapperIgnoreSource(nameof(Warehouse.CreatedAtUtc))]
    [MapperIgnoreSource(nameof(Warehouse.CreatedBy))]
    [MapperIgnoreSource(nameof(Warehouse.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(Warehouse.ModifiedBy))]
    [MapperIgnoreSource(nameof(Warehouse.IsDeleted))]
    [MapperIgnoreSource(nameof(Warehouse.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(Warehouse.DeletedBy))]
    [MapperIgnoreSource(nameof(Warehouse.DomainEvents))]
    public static partial WarehouseDto ToDto(Warehouse warehouse);
}

[Mapper]
public static partial class ProductMapper
{
    [MapperIgnoreSource(nameof(Product.TenantId))]
    [MapperIgnoreSource(nameof(Product.CreatedBy))]
    [MapperIgnoreSource(nameof(Product.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(Product.ModifiedBy))]
    [MapperIgnoreSource(nameof(Product.IsDeleted))]
    [MapperIgnoreSource(nameof(Product.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(Product.DeletedBy))]
    [MapperIgnoreSource(nameof(Product.DomainEvents))]
    [MapperIgnoreSource(nameof(Product.RowVersion))]
    [MapperIgnoreSource(nameof(Product.Category))]
    [MapperIgnoreSource(nameof(Product.Brand))]
    [MapperIgnoreSource(nameof(Product.Unit))]
    [MapperIgnoreTarget(nameof(ProductDto.CategoryName))]
    [MapperIgnoreTarget(nameof(ProductDto.BrandName))]
    [MapperIgnoreTarget(nameof(ProductDto.UnitName))]
    [MapperIgnoreTarget(nameof(ProductDto.UnitCode))]
    [MapperIgnoreTarget(nameof(ProductDto.StockValue))]
    private static partial ProductDto MapCore(Product product);

    /// <summary>
    /// Fills the denormalised names and the derived stock value. The caller must Include Category,
    /// Brand and Unit, or the names come back empty.
    /// </summary>
    public static ProductDto ToDto(Product product) =>
        MapCore(product) with
        {
            CategoryName = product.Category?.Name ?? string.Empty,
            BrandName = product.Brand?.Name ?? string.Empty,
            UnitName = product.Unit?.Name ?? string.Empty,
            UnitCode = product.Unit?.Code ?? string.Empty,
            StockValue = product.Price * product.CurrentStock,
        };
}

[Mapper]
public static partial class StockMovementMapper
{
    [MapperIgnoreSource(nameof(StockMovement.TenantId))]
    [MapperIgnoreSource(nameof(StockMovement.CreatedAtUtc))]
    [MapperIgnoreSource(nameof(StockMovement.CreatedBy))]
    [MapperIgnoreSource(nameof(StockMovement.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(StockMovement.ModifiedBy))]
    [MapperIgnoreSource(nameof(StockMovement.IsDeleted))]
    [MapperIgnoreSource(nameof(StockMovement.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(StockMovement.DeletedBy))]
    [MapperIgnoreSource(nameof(StockMovement.DomainEvents))]
    [MapperIgnoreSource(nameof(StockMovement.Product))]
    [MapperIgnoreSource(nameof(StockMovement.Warehouse))]
    [MapperIgnoreTarget(nameof(StockMovementDto.ProductName))]
    [MapperIgnoreTarget(nameof(StockMovementDto.ProductSku))]
    [MapperIgnoreTarget(nameof(StockMovementDto.WarehouseName))]
    private static partial StockMovementDto MapCore(StockMovement movement);

    /// <summary>Fills the product and warehouse display fields. Caller must Include both navigations.</summary>
    public static StockMovementDto ToDto(StockMovement movement) =>
        MapCore(movement) with
        {
            ProductName = movement.Product?.Name ?? string.Empty,
            ProductSku = movement.Product?.Sku ?? string.Empty,
            WarehouseName = movement.Warehouse?.Name ?? string.Empty,
        };
}
