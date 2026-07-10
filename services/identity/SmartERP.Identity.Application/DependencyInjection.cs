using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartERP.Identity.Application.Services;

namespace SmartERP.Identity.Application;

/// <summary>
/// Registers everything the Application layer owns. Knows nothing about SQL Server, JWT or HTTP.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserQueryService, UserQueryService>();

        // Picks up every AbstractValidator<T> in this assembly. Scoped, because a validator may
        // depend on a repository (checking a username is unique needs the database).
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly(), ServiceLifetime.Scoped);

        return services;
    }
}
