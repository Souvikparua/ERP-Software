using Riok.Mapperly.Abstractions;
using SmartERP.HR.Application.Dtos;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Application.Mapping;

/// <summary>
/// Source-generated entity to DTO mappers. Every unmapped source member is ignored explicitly - the
/// same discipline as Identity's mapper: an entity gaining a field does not silently start leaking it
/// through a DTO, it becomes a build warning here first.
/// </summary>
[Mapper]
public static partial class DepartmentMapper
{
    [MapperIgnoreSource(nameof(Department.TenantId))]
    [MapperIgnoreSource(nameof(Department.CreatedBy))]
    [MapperIgnoreSource(nameof(Department.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(Department.ModifiedBy))]
    [MapperIgnoreSource(nameof(Department.IsDeleted))]
    [MapperIgnoreSource(nameof(Department.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(Department.DeletedBy))]
    [MapperIgnoreSource(nameof(Department.DomainEvents))]
    [MapperIgnoreTarget(nameof(DepartmentDto.EmployeeCount))]
    private static partial DepartmentDto MapCore(Department department);

    /// <param name="department">The department to project.</param>
    /// <param name="employeeCount">Counted separately - it is an aggregate over another table.</param>
    public static DepartmentDto ToDto(Department department, int employeeCount = 0) =>
        MapCore(department) with { EmployeeCount = employeeCount };
}

[Mapper]
public static partial class DesignationMapper
{
    [MapperIgnoreSource(nameof(Designation.TenantId))]
    [MapperIgnoreSource(nameof(Designation.CreatedAtUtc))]
    [MapperIgnoreSource(nameof(Designation.CreatedBy))]
    [MapperIgnoreSource(nameof(Designation.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(Designation.ModifiedBy))]
    [MapperIgnoreSource(nameof(Designation.IsDeleted))]
    [MapperIgnoreSource(nameof(Designation.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(Designation.DeletedBy))]
    [MapperIgnoreSource(nameof(Designation.DomainEvents))]
    public static partial DesignationDto ToDto(Designation designation);
}

[Mapper]
public static partial class EmployeeMapper
{
    [MapperIgnoreSource(nameof(Employee.TenantId))]
    [MapperIgnoreSource(nameof(Employee.CreatedBy))]
    [MapperIgnoreSource(nameof(Employee.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(Employee.ModifiedBy))]
    [MapperIgnoreSource(nameof(Employee.IsDeleted))]
    [MapperIgnoreSource(nameof(Employee.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(Employee.DeletedBy))]
    [MapperIgnoreSource(nameof(Employee.DomainEvents))]
    [MapperIgnoreSource(nameof(Employee.Department))]
    [MapperIgnoreSource(nameof(Employee.Designation))]
    [MapperIgnoreTarget(nameof(EmployeeDto.DepartmentName))]
    [MapperIgnoreTarget(nameof(EmployeeDto.DesignationTitle))]
    private static partial EmployeeDto MapCore(Employee employee);

    /// <summary>
    /// Fills the denormalised display names from the loaded navigations. The caller must Include
    /// Department (and Designation, when present), or these come back empty.
    /// </summary>
    public static EmployeeDto ToDto(Employee employee) =>
        MapCore(employee) with
        {
            DepartmentName = employee.Department?.Name ?? string.Empty,
            DesignationTitle = employee.Designation?.Title,
        };
}
