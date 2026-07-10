using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartERP.Common.Constants;
using SmartERP.Common.Models;
using SmartERP.Identity.Application.Dtos;
using SmartERP.Identity.Application.Services;

namespace SmartERP.Identity.Api.Controllers;

/// <summary>
/// The Users &amp; Roles admin screen.
/// </summary>
/// <remarks>
/// Guarded by <see cref="ErpPolicies.CanManageUsers"/> rather than
/// <c>[Authorize(Roles = "Admin")]</c>. When the business decides team leads may also manage users,
/// that is one edit to <c>ErpPolicies.PolicyRoles</c> instead of a find-and-replace across seven
/// services with one controller inevitably missed.
/// </remarks>
[ApiController]
[Route("api/users")]
[Produces("application/json")]
[Authorize(Policy = ErpPolicies.CanManageUsers)]
public sealed class UsersController : ControllerBase
{
    private readonly IUserQueryService _users;

    public UsersController(IUserQueryService users) => _users = users;

    /// <summary>Paged, searchable, sortable list of users.</summary>
    /// <example>GET /api/users?pageNumber=1&amp;pageSize=25&amp;search=raj&amp;sortBy=userName&amp;role=Sales</example>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<UserDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<PagedResult<UserDto>>>> GetAll(
        [FromQuery] UserQueryParameters parameters, CancellationToken ct)
    {
        var page = await _users.GetPagedAsync(parameters, ct);
        return Ok(ApiResponse<PagedResult<UserDto>>.Ok(page));
    }

    /// <summary>A single user.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<UserDto>>> GetById(Guid id, CancellationToken ct)
    {
        var user = await _users.GetByIdAsync(id, ct);
        return Ok(ApiResponse<UserDto>.Ok(user));
    }
}
