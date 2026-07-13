using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Mapping;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Services;

public interface IDepartmentService
{
    Task<PagedResult<DepartmentDto>> GetPagedAsync(DepartmentQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<DepartmentDto>> GetAllActiveAsync(CancellationToken ct = default);
    Task<DepartmentDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<DepartmentDto> CreateAsync(CreateDepartmentRequest request, CancellationToken ct = default);
    Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public sealed class DepartmentService : IDepartmentService
{
    private static readonly Dictionary<string, Func<IQueryable<Department>, bool, IQueryable<Department>>> Sorters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = (q, desc) => desc ? q.OrderByDescending(d => d.Name) : q.OrderBy(d => d.Name),
            ["code"] = (q, desc) => desc ? q.OrderByDescending(d => d.Code) : q.OrderBy(d => d.Code),
            ["createdAtUtc"] = (q, desc) => desc ? q.OrderByDescending(d => d.CreatedAtUtc) : q.OrderBy(d => d.CreatedAtUtc),
        };

    private readonly IDepartmentRepository _departments;
    private readonly IEmployeeRepository _employees;
    private readonly IUnitOfWork _unitOfWork;

    public DepartmentService(IDepartmentRepository departments, IEmployeeRepository employees, IUnitOfWork unitOfWork)
    {
        _departments = departments;
        _employees = employees;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<DepartmentDto>> GetPagedAsync(DepartmentQuery p, CancellationToken ct = default)
    {
        var query = _departments.Query();

        if (p.IsActive.HasValue)
        {
            query = query.Where(d => d.IsActive == p.IsActive.Value);
        }

        if (p.NormalisedSearch is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(d => EF.Functions.Like(d.Name, pattern) || EF.Functions.Like(d.Code, pattern));
        }

        var total = await query.CountAsync(ct);
        if (total == 0)
        {
            return PagedResult<DepartmentDto>.Empty(p.PageNumber, p.PageSize);
        }

        query = Sorters.TryGetValue(p.SortBy ?? string.Empty, out var sorter)
            ? sorter(query, p.IsDescending)
            : query.OrderBy(d => d.Name);

        var departments = await query.Skip(p.Skip).Take(p.PageSize).ToListAsync(ct);

        // Employee counts for just this page's departments, in one grouped query rather than N.
        var ids = departments.Select(d => d.Id).ToList();
        var counts = await _employees.Query()
            .Where(e => ids.Contains(e.DepartmentId))
            .GroupBy(e => e.DepartmentId)
            .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);

        var items = departments
            .Select(d => DepartmentMapper.ToDto(d, counts.GetValueOrDefault(d.Id)))
            .ToArray();

        return new PagedResult<DepartmentDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<IReadOnlyList<DepartmentDto>> GetAllActiveAsync(CancellationToken ct = default)
    {
        // For the Employee form's department dropdown. Active only, name order, no paging.
        var departments = await _departments.Query()
            .Where(d => d.IsActive)
            .OrderBy(d => d.Name)
            .ToListAsync(ct);

        return departments.Select(d => DepartmentMapper.ToDto(d)).ToArray();
    }

    public async Task<DepartmentDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var department = await _departments.FindByIdAsync(id, ct)
                         ?? throw new NotFoundException(nameof(Department), id);
        return DepartmentMapper.ToDto(department);
    }

    public async Task<DepartmentDto> CreateAsync(CreateDepartmentRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _departments.CodeExistsAsync(code, null, ct))
        {
            throw ConflictException.Duplicate(nameof(Department), "Code", code);
        }

        var department = Department.Create(request.Name, request.Code, request.Head);
        _departments.Add(department);
        await _unitOfWork.SaveChangesAsync(ct);

        return DepartmentMapper.ToDto(department);
    }

    public async Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentRequest request, CancellationToken ct = default)
    {
        var department = await _departments.FindByIdAsync(id, ct)
                         ?? throw new NotFoundException(nameof(Department), id);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _departments.CodeExistsAsync(code, id, ct))
        {
            throw ConflictException.Duplicate(nameof(Department), "Code", code);
        }

        department.Update(request.Name, request.Code, request.Head);
        if (request.IsActive)
        {
            department.Activate();
        }
        else
        {
            department.Deactivate();
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return DepartmentMapper.ToDto(department);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var department = await _departments.FindByIdAsync(id, ct)
                         ?? throw new NotFoundException(nameof(Department), id);

        // A department holding employees cannot be deleted - their department_id would dangle.
        // Deactivate it instead, or move the employees first.
        if (await _departments.HasEmployeesAsync(id, ct))
        {
            throw new BusinessRuleException(
                "This department still has employees. Reassign or remove them before deleting it.",
                "DEPARTMENT_NOT_EMPTY");
        }

        _departments.Remove(department); // soft delete via the interceptor
        await _unitOfWork.SaveChangesAsync(ct);
    }
}
