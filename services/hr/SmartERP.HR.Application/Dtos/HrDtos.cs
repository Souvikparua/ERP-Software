using SmartERP.Common.Models;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Dtos;

// ----- Department -----------------------------------------------------------------------------

public sealed record DepartmentDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Head { get; init; }
    public bool IsActive { get; init; }
    public int EmployeeCount { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

public sealed record CreateDepartmentRequest(string Name, string Code, string? Head);

public sealed record UpdateDepartmentRequest(string Name, string Code, string? Head, bool IsActive);

public sealed class DepartmentQuery : PagedRequest
{
    public bool? IsActive { get; set; }
}

// ----- Designation ----------------------------------------------------------------------------

public sealed record DesignationDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}

public sealed record CreateDesignationRequest(string Title, string Code);

public sealed record UpdateDesignationRequest(string Title, string Code, bool IsActive);

// ----- Dashboard summary ----------------------------------------------------------------------

/// <summary>
/// Aggregate HR figures for the dashboard. Counts only, within the caller's tenant - no per-record
/// data - so it is exposed to any authenticated user rather than gated behind employees:view.
/// </summary>
public sealed record HrSummaryDto
{
    public int TotalEmployees { get; init; }
    public int ActiveEmployees { get; init; }
    public int OnLeaveEmployees { get; init; }
    public int TotalDepartments { get; init; }
}

// ----- Employee -------------------------------------------------------------------------------

public sealed record EmployeeDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public Guid DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public Guid? DesignationId { get; init; }
    public string? DesignationTitle { get; init; }
    public DateOnly JoiningDate { get; init; }
    public decimal Salary { get; init; }
    public EmploymentStatus Status { get; init; }
    public string? PhotoUrl { get; init; }
    public Guid? UserId { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

public sealed record CreateEmployeeRequest(
    string Code,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    Guid DepartmentId,
    Guid? DesignationId,
    DateOnly JoiningDate,
    decimal Salary);

public sealed record UpdateEmployeeRequest(
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    Guid DepartmentId,
    Guid? DesignationId,
    DateOnly JoiningDate,
    decimal Salary,
    EmploymentStatus Status);

/// <summary>Query string for <c>GET /api/employees</c>. Extends the shared paging contract.</summary>
public sealed class EmployeeQuery : PagedRequest
{
    /// <summary>Filter to one department.</summary>
    public Guid? DepartmentId { get; set; }

    /// <summary>Filter by employment status.</summary>
    public EmploymentStatus? Status { get; set; }
}
