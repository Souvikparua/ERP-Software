using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;
using ValidationException = SmartERP.Common.Exceptions.ValidationException;

namespace SmartERP.Web.Filters;

/// <summary>
/// Runs the FluentValidation validator for every action argument that has one, before the action.
/// </summary>
/// <remarks>
/// Registered globally, so a controller never calls a validator by hand and never forgets to. Throws
/// <see cref="ValidationException"/> rather than short-circuiting, so <c>GlobalExceptionMiddleware</c>
/// owns the response shape - one place decides what an error body looks like.
/// </remarks>
public sealed class ValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;

    public ValidationFilter(IServiceProvider services) => _services = services;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var failures = new Dictionary<string, string[]>();

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument), context.HttpContext.RequestAborted);

            if (result.IsValid)
            {
                continue;
            }

            foreach (var group in result.Errors.GroupBy(e => ToCamelCase(e.PropertyName)))
            {
                failures[group.Key] = group.Select(e => e.ErrorMessage).ToArray();
            }
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures);
        }

        await next();
    }

    private static string ToCamelCase(string propertyName) =>
        string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0])
            ? propertyName
            : char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
}
