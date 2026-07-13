using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartERP.HR.Application.Services;

namespace SmartERP.HR.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddHrApplication(this IServiceCollection services)
    {
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IDesignationService, DesignationService>();
        services.AddScoped<IEmployeeService, EmployeeService>();

        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly(), ServiceLifetime.Scoped);

        return services;
    }
}
