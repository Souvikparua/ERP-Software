using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using SmartERP.Inventory.Application.Abstractions;
using SmartERP.Inventory.Application.Dtos;
using SmartERP.Inventory.Application.Mapping;
using SmartERP.Inventory.Domain.Entities;

namespace SmartERP.Inventory.Application.Services;

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetPagedAsync(ProductQuery query, CancellationToken ct = default);
    Task<InventorySummaryDto> GetSummaryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int limit = 50, CancellationToken ct = default);
    Task<ProductDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken ct = default);
    Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public sealed class ProductService : IProductService
{
    private static readonly Dictionary<string, Func<IQueryable<Product>, bool, IQueryable<Product>>> Sorters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = (q, d) => d ? q.OrderByDescending(p => p.Name) : q.OrderBy(p => p.Name),
            ["sku"] = (q, d) => d ? q.OrderByDescending(p => p.Sku) : q.OrderBy(p => p.Sku),
            ["price"] = (q, d) => d ? q.OrderByDescending(p => p.Price) : q.OrderBy(p => p.Price),
            ["currentStock"] = (q, d) => d ? q.OrderByDescending(p => p.CurrentStock) : q.OrderBy(p => p.CurrentStock),
            ["createdAtUtc"] = (q, d) => d ? q.OrderByDescending(p => p.CreatedAtUtc) : q.OrderBy(p => p.CreatedAtUtc),
        };

    private readonly IProductRepository _products;
    private readonly IMasterDataRepository<Category> _categories;
    private readonly IMasterDataRepository<Brand> _brands;
    private readonly IMasterDataRepository<Unit> _units;
    private readonly IMasterDataRepository<Warehouse> _warehouses;
    private readonly IUnitOfWork _unitOfWork;

    public ProductService(
        IProductRepository products,
        IMasterDataRepository<Category> categories,
        IMasterDataRepository<Brand> brands,
        IMasterDataRepository<Unit> units,
        IMasterDataRepository<Warehouse> warehouses,
        IUnitOfWork unitOfWork)
    {
        _products = products;
        _categories = categories;
        _brands = brands;
        _units = units;
        _warehouses = warehouses;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<ProductDto>> GetPagedAsync(ProductQuery p, CancellationToken ct = default)
    {
        var query = _products.Query();

        if (p.CategoryId.HasValue) query = query.Where(x => x.CategoryId == p.CategoryId.Value);
        if (p.BrandId.HasValue) query = query.Where(x => x.BrandId == p.BrandId.Value);
        if (p.IsActive.HasValue) query = query.Where(x => x.IsActive == p.IsActive.Value);
        if (p.LowStockOnly == true) query = query.Where(x => x.CurrentStock <= x.ReorderLevel);

        if (p.NormalisedSearch is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(x =>
                EF.Functions.Like(x.Name, pattern) ||
                EF.Functions.Like(x.Sku, pattern) ||
                (x.Barcode != null && EF.Functions.Like(x.Barcode, pattern)));
        }

        var total = await query.CountAsync(ct);
        if (total == 0)
        {
            return PagedResult<ProductDto>.Empty(p.PageNumber, p.PageSize);
        }

        query = Sorters.TryGetValue(p.SortBy ?? string.Empty, out var sorter)
            ? sorter(query, p.IsDescending)
            : query.OrderBy(x => x.Name);

        var products = await query
            .Skip(p.Skip)
            .Take(p.PageSize)
            .Include(x => x.Category)
            .Include(x => x.Brand)
            .Include(x => x.Unit)
            .ToListAsync(ct);

        var items = products.Select(ProductMapper.ToDto).ToArray();
        return new PagedResult<ProductDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<InventorySummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        // Every count/sum is scoped to the caller's tenant by the global query filter.
        var products = _products.Query();

        return new InventorySummaryDto
        {
            TotalProducts = await products.CountAsync(ct),
            ActiveProducts = await products.CountAsync(x => x.IsActive, ct),
            LowStockCount = await products.CountAsync(x => x.IsActive && x.CurrentStock <= x.ReorderLevel, ct),
            OutOfStockCount = await products.CountAsync(x => x.IsActive && x.CurrentStock <= 0, ct),
            // (decimal?) so SumAsync returns null rather than throwing on an empty set; ?? 0m folds it back.
            TotalStockValue = await products.SumAsync(x => (decimal?)(x.Price * x.CurrentStock), ct) ?? 0m,
            TotalWarehouses = await _warehouses.Query().CountAsync(ct),
        };
    }

    public async Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int limit = 50, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 200);

        var products = await _products.Query()
            .Where(x => x.IsActive && x.CurrentStock <= x.ReorderLevel)
            .OrderBy(x => x.CurrentStock) // most-depleted first
            .ThenBy(x => x.Name)
            .Take(limit)
            .Include(x => x.Category)
            .Include(x => x.Brand)
            .Include(x => x.Unit)
            .ToListAsync(ct);

        return products.Select(ProductMapper.ToDto).ToArray();
    }

    public async Task<ProductDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        // No-tracking read with navigations, so the DTO carries category/brand/unit names.
        var product = await _products.Query()
            .Where(x => x.Id == id)
            .Include(x => x.Category)
            .Include(x => x.Brand)
            .Include(x => x.Unit)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Product), id);

        return ProductMapper.ToDto(product);
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken ct = default)
    {
        await EnsureSkuFree(request.Sku, null, ct);
        await EnsureReferencesExist(request.CategoryId, request.BrandId, request.UnitId, ct);

        var product = Product.Create(
            request.Name, request.Sku, request.Barcode,
            request.CategoryId, request.BrandId, request.UnitId,
            request.Price, request.GstRate, request.ReorderLevel, request.OpeningStock);

        _products.Add(product);
        await _unitOfWork.SaveChangesAsync(ct);

        return await GetByIdAsync(product.Id, ct);
    }

    public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken ct = default)
    {
        var product = await _products.FindByIdAsync(id, ct)
                      ?? throw new NotFoundException(nameof(Product), id);

        // SKU is immutable once assigned - it prints on labels and appears on purchase orders.
        await EnsureReferencesExist(request.CategoryId, request.BrandId, request.UnitId, ct);

        product.UpdateDetails(
            request.Name, request.Barcode,
            request.CategoryId, request.BrandId, request.UnitId,
            request.Price, request.GstRate, request.ReorderLevel, request.IsActive);

        await _unitOfWork.SaveChangesAsync(ct);
        return await GetByIdAsync(product.Id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var product = await _products.FindByIdAsync(id, ct)
                      ?? throw new NotFoundException(nameof(Product), id);

        _products.Remove(product); // soft delete via the interceptor
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureSkuFree(string sku, Guid? excludingId, CancellationToken ct)
    {
        var normalised = sku.Trim().ToUpperInvariant();
        if (await _products.SkuExistsAsync(normalised, excludingId, ct))
        {
            throw ConflictException.Duplicate(nameof(Product), "SKU", normalised);
        }
    }

    private async Task EnsureReferencesExist(Guid categoryId, Guid brandId, Guid unitId, CancellationToken ct)
    {
        if (await _categories.FindByIdAsync(categoryId, ct) is null)
        {
            throw new ValidationException(nameof(CreateProductRequest.CategoryId), "The selected category does not exist.");
        }

        if (await _brands.FindByIdAsync(brandId, ct) is null)
        {
            throw new ValidationException(nameof(CreateProductRequest.BrandId), "The selected brand does not exist.");
        }

        if (await _units.FindByIdAsync(unitId, ct) is null)
        {
            throw new ValidationException(nameof(CreateProductRequest.UnitId), "The selected unit does not exist.");
        }
    }
}
