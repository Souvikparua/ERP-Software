using SmartERP.Inventory.Domain.Entities;

namespace SmartERP.Inventory.Application.Abstractions;

/// <summary>
/// Reads and writes the three name/code master-data tables. One generic contract instead of three
/// identical ones - the entity type is the only thing that differs. <typeparamref name="T"/> is
/// constrained to the concrete master-data entities at registration.
/// </summary>
public interface IMasterDataRepository<T> where T : class
{
    Task<T?> FindByIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, Guid? excludingId = null, CancellationToken ct = default);

    void Add(T entity);

    void Remove(T entity);

    /// <summary>No-tracking composition source. The tenant + soft-delete filter applies automatically.</summary>
    IQueryable<T> Query();
}

/// <summary>Reads and writes <see cref="Product"/> aggregates.</summary>
public interface IProductRepository
{
    /// <summary>Loads a product for a write. Tracked, so the row version participates in the save.</summary>
    Task<Product?> FindByIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> SkuExistsAsync(string sku, Guid? excludingId = null, CancellationToken ct = default);

    /// <summary>True when any product still references this category/brand/unit.</summary>
    Task<bool> AnyWithCategoryAsync(Guid categoryId, CancellationToken ct = default);
    Task<bool> AnyWithBrandAsync(Guid brandId, CancellationToken ct = default);
    Task<bool> AnyWithUnitAsync(Guid unitId, CancellationToken ct = default);

    void Add(Product product);

    void Remove(Product product);

    IQueryable<Product> Query();
}

/// <summary>Reads and writes the <see cref="StockMovement"/> ledger.</summary>
public interface IStockMovementRepository
{
    void Add(StockMovement movement);

    IQueryable<StockMovement> Query();
}

/// <summary>Commits the unit of work.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
