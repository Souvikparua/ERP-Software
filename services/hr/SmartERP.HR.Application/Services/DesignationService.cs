using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Mapping;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Services;

public interface IDesignationService
{
    Task<PagedResult<DesignationDto>> GetPagedAsync(PagedRequest query, CancellationToken ct = default);
    Task<IReadOnlyList<DesignationDto>> GetAllActiveAsync(CancellationToken ct = default);
    Task<DesignationDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<DesignationDto> CreateAsync(CreateDesignationRequest request, CancellationToken ct = default);
    Task<DesignationDto> UpdateAsync(Guid id, UpdateDesignationRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public sealed class DesignationService : IDesignationService
{
    private readonly IDesignationRepository _designations;
    private readonly IUnitOfWork _unitOfWork;

    public DesignationService(IDesignationRepository designations, IUnitOfWork unitOfWork)
    {
        _designations = designations;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<DesignationDto>> GetPagedAsync(PagedRequest p, CancellationToken ct = default)
    {
        var query = _designations.Query();

        if (p.NormalisedSearch is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(d => EF.Functions.Like(d.Title, pattern) || EF.Functions.Like(d.Code, pattern));
        }

        var total = await query.CountAsync(ct);
        if (total == 0)
        {
            return PagedResult<DesignationDto>.Empty(p.PageNumber, p.PageSize);
        }

        query = string.Equals(p.SortBy, "code", StringComparison.OrdinalIgnoreCase)
            ? (p.IsDescending ? query.OrderByDescending(d => d.Code) : query.OrderBy(d => d.Code))
            : (p.IsDescending ? query.OrderByDescending(d => d.Title) : query.OrderBy(d => d.Title));

        var designations = await query.Skip(p.Skip).Take(p.PageSize).ToListAsync(ct);
        var items = designations.Select(DesignationMapper.ToDto).ToArray();

        return new PagedResult<DesignationDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<IReadOnlyList<DesignationDto>> GetAllActiveAsync(CancellationToken ct = default)
    {
        var designations = await _designations.Query()
            .Where(d => d.IsActive)
            .OrderBy(d => d.Title)
            .ToListAsync(ct);

        return designations.Select(DesignationMapper.ToDto).ToArray();
    }

    public async Task<DesignationDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var designation = await _designations.FindByIdAsync(id, ct)
                          ?? throw new NotFoundException(nameof(Designation), id);
        return DesignationMapper.ToDto(designation);
    }

    public async Task<DesignationDto> CreateAsync(CreateDesignationRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _designations.CodeExistsAsync(code, null, ct))
        {
            throw ConflictException.Duplicate(nameof(Designation), "Code", code);
        }

        var designation = Designation.Create(request.Title, request.Code);
        _designations.Add(designation);
        await _unitOfWork.SaveChangesAsync(ct);

        return DesignationMapper.ToDto(designation);
    }

    public async Task<DesignationDto> UpdateAsync(Guid id, UpdateDesignationRequest request, CancellationToken ct = default)
    {
        var designation = await _designations.FindByIdAsync(id, ct)
                          ?? throw new NotFoundException(nameof(Designation), id);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _designations.CodeExistsAsync(code, id, ct))
        {
            throw ConflictException.Duplicate(nameof(Designation), "Code", code);
        }

        designation.Update(request.Title, request.Code);
        if (request.IsActive)
        {
            designation.Activate();
        }
        else
        {
            designation.Deactivate();
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return DesignationMapper.ToDto(designation);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var designation = await _designations.FindByIdAsync(id, ct)
                          ?? throw new NotFoundException(nameof(Designation), id);

        _designations.Remove(designation);
        await _unitOfWork.SaveChangesAsync(ct);
    }
}
