using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartERP.Common.Exceptions;
using ValidationException = SmartERP.Common.Exceptions.ValidationException;

namespace SmartERP.Identity.Api.Filters;

/// <summary>
/// Runs the FluentValidation validator for every action argument that has one, before the action runs.
/// </summary>
/// <remarks>
/// <para>
/// Registered globally, so a controller never calls a validator by hand and never forgets to. By the
/// time an action body executes, its DTO's shape is guaranteed.
/// </para>
/// <para>
/// Throws <see cref="ValidationException"/> rather than short-circuiting with a
/// <c>BadRequestObjectResult</c>: the global exception middleware owns the response shape, and having
/// exactly one place that decides what an error body looks like is worth the cost of an exception.
/// </para>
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

            // IValidator<T> for the argument's runtime type. Resolves nothing for primitives and
            // for DTOs nobody wrote a validator for, which is fine - not every DTO needs one.
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());

            if (_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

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
