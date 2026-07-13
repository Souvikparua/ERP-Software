using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartERP.Common.Constants;
using SmartERP.Common.Models;
using SmartERP.HR.Api.Authorization;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Services;

namespace SmartERP.HR.Api.Controllers;

/// <summary>Employees: the people the company employs.</summary>
[ApiController]
[Route("api/employees")]
[Produces("application/json")]
[Authorize]
public sealed class EmployeesController : ControllerBase
{
    private readonly IEmployeeService _employees;

    public EmployeesController(IEmployeeService employees) => _employees = employees;

    /// <summary>Paged, searchable, sortable, filterable by department and status.</summary>
    /// <example>GET /api/employees?pageNumber=1&amp;pageSize=25&amp;search=rahul&amp;departmentId=...&amp;status=Active&amp;sortBy=fullName</example>
    [HttpGet]
    [RequirePermission(ErpModules.Employees, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<PagedResult<EmployeeDto>>>> GetAll([FromQuery] EmployeeQuery query, CancellationToken ct)
    {
        var page = await _employees.GetPagedAsync(query, ct);
        return Ok(ApiResponse<PagedResult<EmployeeDto>>.Ok(page));
    }

    /// <summary>
    /// Aggregate HR counts for the dashboard. Authenticated-only, NOT gated by employees:view:
    /// company headcount is a figure any signed-in user may see, and it exposes no per-record data.
    /// </summary>
    [HttpGet("summary")]
    public async Task<ActionResult<ApiResponse<HrSummaryDto>>> Summary(CancellationToken ct) =>
        Ok(ApiResponse<HrSummaryDto>.Ok(await _employees.GetSummaryAsync(ct)));

    [HttpGet("{id:guid}")]
    [RequirePermission(ErpModules.Employees, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<EmployeeDto>>> GetById(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<EmployeeDto>.Ok(await _employees.GetByIdAsync(id, ct)));

    [HttpPost]
    [RequirePermission(ErpModules.Employees, ErpActions.Create)]
    public async Task<ActionResult<ApiResponse<EmployeeDto>>> Create([FromBody] CreateEmployeeRequest request, CancellationToken ct)
    {
        var created = await _employees.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id },
            ApiResponse<EmployeeDto>.Ok(created, "Employee created."));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(ErpModules.Employees, ErpActions.Update)]
    public async Task<ActionResult<ApiResponse<EmployeeDto>>> Update(Guid id, [FromBody] UpdateEmployeeRequest request, CancellationToken ct) =>
        Ok(ApiResponse<EmployeeDto>.Ok(await _employees.UpdateAsync(id, request, ct), "Employee updated."));

    [HttpDelete("{id:guid}")]
    [RequirePermission(ErpModules.Employees, ErpActions.Delete)]
    public async Task<ActionResult<ApiResponse>> Delete(Guid id, CancellationToken ct)
    {
        await _employees.DeleteAsync(id, ct);
        return Ok(ApiResponse.Ok("Employee deleted."));
    }
}
