using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using SmartERP.Inventory.Application.Abstractions;
using SmartERP.Inventory.Application.Dtos;
using SmartERP.Inventory.Application.Mapping;
using SmartERP.Inventory.Domain.Entities;

namespace SmartERP.Inventory.Application.Services;

public interface IStockService
{
    Task<PagedResult<StockMovementDto>> GetPagedAsync(StockMovementQuery query, CancellationToken ct = default);
    Task<StockMovementDto> RecordMovementAsync(RecordStockMovementRequest request, CancellationToken ct = default);
}

public sealed class StockService : IStockService
{
    private readonly IProductRepository _products;
    private readonly IStockMovementRepository _movements;
    private readonly IMasterDataRepository<Warehouse> _warehouses;
    private readonly IUnitOfWork _unitOfWork;

    public StockService(
        IProductRepository products,
        IStockMovementRepository movements,
        IMasterDataRepository<Warehouse> warehouses,
        IUnitOfWork unitOfWork)
    {
        _products = products;
        _movements = movements;
        _warehouses = warehouses;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<StockMovementDto>> GetPagedAsync(StockMovementQuery p, CancellationToken ct = default)
    {
        var query = _movements.Query();

        if (p.ProductId.HasValue) query = query.Where(m => m.ProductId == p.ProductId.Value);
        if (p.WarehouseId.HasValue) query = query.Where(m => m.WarehouseId == p.WarehouseId.Value);
        if (p.Type.HasValue) query = query.Where(m => m.Type == p.Type.Value);

        var total = await query.CountAsync(ct);
        if (total == 0)
        {
            return PagedResult<StockMovementDto>.Empty(p.PageNumber, p.PageSize);
        }

        // A ledger reads newest-first. Order is not caller-configurable - it is the whole point.
        var movements = await query
            .OrderByDescending(m => m.OccurredAtUtc)
            .Skip(p.Skip)
            .Take(p.PageSize)
            .Include(m => m.Product)
            .Include(m => m.Warehouse)
            .ToListAsync(ct);

        var items = movements.Select(StockMovementMapper.ToDto).ToArray();
        return new PagedResult<StockMovementDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<StockMovementDto> RecordMovementAsync(RecordStockMovementRequest request, CancellationToken ct = default)
    {
        // Tracked load: the product's row version must travel with the UPDATE so a concurrent
        // movement on the same product is caught rather than silently overwritten.
        var product = await _products.FindByIdAsync(request.ProductId, ct)
                      ?? throw new NotFoundException(nameof(Product), request.ProductId);

        if (await _warehouses.FindByIdAsync(request.WarehouseId, ct) is null)
        {
            throw new ValidationException(nameof(request.WarehouseId), "The selected warehouse does not exist.");
        }

        var signedQuantity = ToSignedQuantity(request.Type, request.Quantity);

        // Applies the non-negative rule; throws BusinessRuleException (INSUFFICIENT_STOCK) on an
        // over-issue. This mutates the tracked product, so the save writes the new balance.
        var balanceAfter = product.ApplyStockDelta(signedQuantity);

        var movement = StockMovement.Record(
            product.Id, request.WarehouseId, request.Type,
            signedQuantity, balanceAfter, request.Reference, request.Reason);
        _movements.Add(movement);

        try
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two clerks moved the same product's stock at the same instant. The row version on the
            // product no longer matches, so this save lost the race. 409, not 500 - it is a legitimate
            // conflict the caller resolves by reloading and retrying, not a server fault.
            throw new ConflictException(
                "This product's stock changed while you were recording this movement. Reload and try again.");
        }

        // Re-read with navigations so the returned line carries product + warehouse names.
        var saved = await _movements.Query()
            .Where(m => m.Id == movement.Id)
            .Include(m => m.Product)
            .Include(m => m.Warehouse)
            .FirstAsync(ct);

        return StockMovementMapper.ToDto(saved);
    }

    /// <summary>
    /// Turns the request's magnitude into a signed delta: In adds, Out subtracts, Adjustment is
    /// already a signed correction. The validator has guaranteed the sign preconditions per type.
    /// </summary>
    private static decimal ToSignedQuantity(StockMovementType type, decimal quantity) => type switch
    {
        StockMovementType.In => quantity,
        StockMovementType.Out => -quantity,
        StockMovementType.Adjustment => quantity,
        _ => throw new ValidationException(nameof(type), "Unknown stock movement type."),
    };
}
