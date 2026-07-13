using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Mapping;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Services;

public interface IEmployeeService
{
    Task<PagedResult<EmployeeDto>> GetPagedAsync(EmployeeQuery query, CancellationToken ct = default);
    Task<HrSummaryDto> GetSummaryAsync(CancellationToken ct = default);
    Task<EmployeeDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<EmployeeDto> CreateAsync(CreateEmployeeRequest request, CancellationToken ct = default);
    Task<EmployeeDto> UpdateAsync(Guid id, UpdateEmployeeRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public sealed class EmployeeService : IEmployeeService
{
    private static readonly Dictionary<string, Func<IQueryable<Employee>, bool, IQueryable<Employee>>> Sorters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["code"] = (q, d) => d ? q.OrderByDescending(e => e.Code) : q.OrderBy(e => e.Code),
            ["firstName"] = (q, d) => d ? q.OrderByDescending(e => e.FirstName) : q.OrderBy(e => e.FirstName),
            ["fullName"] = (q, d) => d ? q.OrderByDescending(e => e.FirstName).ThenByDescending(e => e.LastName)
                                       : q.OrderBy(e => e.FirstName).ThenBy(e => e.LastName),
            ["email"] = (q, d) => d ? q.OrderByDescending(e => e.Email) : q.OrderBy(e => e.Email),
            ["joiningDate"] = (q, d) => d ? q.OrderByDescending(e => e.JoiningDate) : q.OrderBy(e => e.JoiningDate),
            ["salary"] = (q, d) => d ? q.OrderByDescending(e => e.Salary) : q.OrderBy(e => e.Salary),
        };

    private readonly IEmployeeRepository _employees;
    private readonly IDepartmentRepository _departments;
    private readonly IDesignationRepository _designations;
    private readonly IUnitOfWork _unitOfWork;

    public EmployeeService(
        IEmployeeRepository employees,
        IDepartmentRepository departments,
        IDesignationRepository designations,
        IUnitOfWork unitOfWork)
    {
        _employees = employees;
        _departments = departments;
        _designations = designations;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<EmployeeDto>> GetPagedAsync(EmployeeQuery p, CancellationToken ct = default)
    {
        var query = _employees.Query();

        if (p.DepartmentId.HasValue)
        {
            query = query.Where(e => e.DepartmentId == p.DepartmentId.Value);
        }

        if (p.Status.HasValue)
        {
            query = query.Where(e => e.Status == p.Status.Value);
        }

        if (p.NormalisedSearch is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(e =>
                EF.Functions.Like(e.Code, pattern) ||
                EF.Functions.Like(e.FirstName, pattern) ||
                EF.Functions.Like(e.LastName, pattern) ||
                EF.Functions.Like(e.Email, pattern) ||
                (e.Phone != null && EF.Functions.Like(e.Phone, pattern)));
        }

        var total = await query.CountAsync(ct);
        if (total == 0)
        {
            return PagedResult<EmployeeDto>.Empty(p.PageNumber, p.PageSize);
        }

        query = Sorters.TryGetValue(p.SortBy ?? string.Empty, out var sorter)
            ? sorter(query, p.IsDescending)
            : query.OrderBy(e => e.Code);

        var employees = await query
            .Skip(p.Skip)
            .Take(p.PageSize)
            .Include(e => e.Department)
            .Include(e => e.Designation)
            .ToListAsync(ct);

        var items = employees.Select(EmployeeMapper.ToDto).ToArray();
        return new PagedResult<EmployeeDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<HrSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        // All counts are scoped to the caller's tenant by the global query filter.
        var employees = _employees.Query();

        return new HrSummaryDto
        {
            TotalEmployees = await employees.CountAsync(ct),
            ActiveEmployees = await employees.CountAsync(e => e.Status == EmploymentStatus.Active, ct),
            OnLeaveEmployees = await employees.CountAsync(e => e.Status == EmploymentStatus.OnLeave, ct),
            TotalDepartments = await _departments.Query().CountAsync(ct),
        };
    }

    public async Task<EmployeeDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var employee = await _employees.FindByIdAsync(id, ct)
                       ?? throw new NotFoundException(nameof(Employee), id);
        return EmployeeMapper.ToDto(employee);
    }

    public async Task<EmployeeDto> CreateAsync(CreateEmployeeRequest request, CancellationToken ct = default)
    {
        await EnsureCodeAndEmailFree(request.Code, request.Email, null, ct);
        await EnsureReferencesExist(request.DepartmentId, request.DesignationId, ct);

        var employee = Employee.Create(
            request.Code, request.FirstName, request.LastName, request.Email, request.Phone,
            request.DepartmentId, request.DesignationId, request.JoiningDate, request.Salary);

        _employees.Add(employee);
        await _unitOfWork.SaveChangesAsync(ct);

        // Re-read with navigations so the returned DTO carries the department/designation names.
        return await GetByIdAsync(employee.Id, ct);
    }

    public async Task<EmployeeDto> UpdateAsync(Guid id, UpdateEmployeeRequest request, CancellationToken ct = default)
    {
        var employee = await _employees.FindByIdAsync(id, ct)
                       ?? throw new NotFoundException(nameof(Employee), id);

        await EnsureCodeAndEmailFree(employee.Code, request.Email, id, ct); // code is immutable on update
        await EnsureReferencesExist(request.DepartmentId, request.DesignationId, ct);

        employee.UpdateDetails(
            request.FirstName, request.LastName, request.Email, request.Phone,
            request.DepartmentId, request.DesignationId, request.JoiningDate, request.Salary);
        employee.ChangeStatus(request.Status);

        await _unitOfWork.SaveChangesAsync(ct);
        return await GetByIdAsync(employee.Id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var employee = await _employees.FindByIdAsync(id, ct)
                       ?? throw new NotFoundException(nameof(Employee), id);

        _employees.Remove(employee); // soft delete
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureCodeAndEmailFree(string code, string email, Guid? excludingId, CancellationToken ct)
    {
        var normalisedCode = code.Trim().ToUpperInvariant();
        if (await _employees.CodeExistsAsync(normalisedCode, excludingId, ct))
        {
            throw ConflictException.Duplicate(nameof(Employee), "Code", normalisedCode);
        }

        var normalisedEmail = email.Trim().ToLowerInvariant();
        if (await _employees.EmailExistsAsync(normalisedEmail, excludingId, ct))
        {
            throw ConflictException.Duplicate(nameof(Employee), "Email", normalisedEmail);
        }
    }

    private async Task EnsureReferencesExist(Guid departmentId, Guid? designationId, CancellationToken ct)
    {
        if (await _departments.FindByIdAsync(departmentId, ct) is null)
        {
            throw new ValidationException(nameof(CreateEmployeeRequest.DepartmentId), "The selected department does not exist.");
        }

        if (designationId.HasValue && await _designations.FindByIdAsync(designationId.Value, ct) is null)
        {
            throw new ValidationException(nameof(CreateEmployeeRequest.DesignationId), "The selected designation does not exist.");
        }
    }
}
