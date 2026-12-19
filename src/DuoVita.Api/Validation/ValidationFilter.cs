using FluentValidation;
using Microsoft.AspNetCore.Builder;

namespace DuoVita.Api.Validation;

/// <summary>Runs FluentValidation before the endpoint handler and returns a 400 ValidationProblemDetails.</summary>
public sealed class ValidationFilter<T> : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var model = context.Arguments.OfType<T>().FirstOrDefault();
        if (model is null)
        {
            return await next(context);
        }

        var validator = context.HttpContext.RequestServices.GetRequiredService<IValidator<T>>();
        var validationResult = await validator.ValidateAsync(model);
        if (validationResult.IsValid)
        {
            return await next(context);
        }

        var errors = validationResult
            .Errors
            .GroupBy(failure => failure.PropertyName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(failure => failure.ErrorMessage).ToArray(),
                StringComparer.Ordinal);

        return Results.ValidationProblem(errors);
    }
}

public static class ValidationFilterExtensions
{
    public static RouteHandlerBuilder AddValidationFilter<T>(this RouteHandlerBuilder builder)
    {
        builder.AddEndpointFilterFactory((context, next) =>
            invocationContext => new ValidationFilter<T>().InvokeAsync(invocationContext, next));
        return builder;
    }
}