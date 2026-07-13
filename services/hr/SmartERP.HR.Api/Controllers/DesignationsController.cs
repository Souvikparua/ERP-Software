using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartERP.Common.Constants;
using SmartERP.Common.Models;
using SmartERP.HR.Api.Authorization;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Application.Services;

namespace SmartERP.HR.Api.Controllers;

/// <summary>Designations: the job titles employees hold. Gated by the Departments permission set.</summary>
[ApiController]
[Route("api/designations")]
[Produces("application/json")]
[Authorize]
public sealed class DesignationsController : ControllerBase
{
    private readonly IDesignationService _designations;

    public DesignationsController(IDesignationService designations) => _designations = designations;

    [HttpGet]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<PagedResult<DesignationDto>>>> GetAll([FromQuery] PagedRequest query, CancellationToken ct)
    {
        var page = await _designations.GetPagedAsync(query, ct);
        return Ok(ApiResponse<PagedResult<DesignationDto>>.Ok(page));
    }

    [HttpGet("options")]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DesignationDto>>>> GetOptions(CancellationToken ct)
    {
        var items = await _designations.GetAllActiveAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<DesignationDto>>.Ok(items));
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.View)]
    public async Task<ActionResult<ApiResponse<DesignationDto>>> GetById(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<DesignationDto>.Ok(await _designations.GetByIdAsync(id, ct)));

    [HttpPost]
    [RequirePermission(ErpModules.Departments, ErpActions.Create)]
    public async Task<ActionResult<ApiResponse<DesignationDto>>> Create([FromBody] CreateDesignationRequest request, CancellationToken ct)
    {
        var created = await _designations.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id },
            ApiResponse<DesignationDto>.Ok(created, "Designation created."));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.Update)]
    public async Task<ActionResult<ApiResponse<DesignationDto>>> Update(Guid id, [FromBody] UpdateDesignationRequest request, CancellationToken ct) =>
        Ok(ApiResponse<DesignationDto>.Ok(await _designations.UpdateAsync(id, request, ct), "Designation updated."));

    [HttpDelete("{id:guid}")]
    [RequirePermission(ErpModules.Departments, ErpActions.Delete)]
    public async Task<ActionResult<ApiResponse>> Delete(Guid id, CancellationToken ct)
    {
        await _designations.DeleteAsync(id, ct);
        return Ok(ApiResponse.Ok("Designation deleted."));
    }
}
