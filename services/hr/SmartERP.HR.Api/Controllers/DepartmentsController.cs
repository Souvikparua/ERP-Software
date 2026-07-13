using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartERP.Common.Constants;
using SmartERP.Common.Models;
using SmartERP.HR.Api.Authorization;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Services;

namespace SmartERP.HR.Api.Controllers;

/// <summary>Departments: the organisational units employees belong to.</summary>
[ApiController]
[Route("api/departments")]
[Produces("application/json")]
[Authorize]
public sealed class DepartmentsController : ControllerBase
{
    private readonly IDepartmentService _departments;

    public DepartmentsController(IDepartmentService departments) => _departments = departments;

    /// <summary>Paged, searchable, sortable list.</summary>
    [HttpGet]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<PagedResult<DepartmentDto>>>> GetAll([FromQuery] DepartmentQuery query, CancellationToken ct)
    {
        var page = await _departments.GetPagedAsync(query, ct);
        return Ok(ApiResponse<PagedResult<DepartmentDto>>.Ok(page));
    }

    /// <summary>Active departments, for a select control. No paging.</summary>
    [HttpGet("options")]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DepartmentDto>>>> GetOptions(CancellationToken ct)
    {
        var items = await _departments.GetAllActiveAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<DepartmentDto>>.Ok(items));
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<DepartmentDto>>> GetById(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<DepartmentDto>.Ok(await _departments.GetByIdAsync(id, ct)));

    [HttpPost]
    [RequirePermission(ErpModules.Departments, ErpActions.Create)]
    public async Task<ActionResult<ApiResponse<DepartmentDto>>> Create([FromBody] CreateDepartmentRequest request, CancellationToken ct)
    {
        var created = await _departments.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id },
            ApiResponse<DepartmentDto>.Ok(created, "Department created."));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.Update)]
    public async Task<ActionResult<ApiResponse<DepartmentDto>>> Update(Guid id, [FromBody] UpdateDepartmentRequest request, CancellationToken ct) =>
        Ok(ApiResponse<DepartmentDto>.Ok(await _departments.UpdateAsync(id, request, ct), "Department updated."));

    [HttpDelete("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.Delete)]
    public async Task<ActionResult<ApiResponse>> Delete(Guid id, CancellationToken ct)
    {
        await _departments.DeleteAsync(id, ct);
        return Ok(ApiResponse.Ok("Department deleted."));
    }
}
