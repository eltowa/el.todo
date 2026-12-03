using Api.Common.Http;

using ErrorOr;

using FluentValidation;
using FluentValidation.Results;

namespace Api.Common.Validation;

public sealed class ValidationFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        List<Error> errors = [];
        foreach (object? argument in context.Arguments)
        {
            if (argument is null)
            {
                continue;
            }

            Type validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            ValidationResult validation = await validator.ValidateAsync(validationContext);
            if (validation.IsValid)
            {
                continue;
            }

            // One Error per property keeps every field failure in the response.
            errors.AddRange(validation.Errors
                .GroupBy(error => error.PropertyName)
                .SelectMany(group => group.Select(error =>
                    Error.Validation(group.Key, error.ErrorMessage))));
        }

        if (errors.Count > 0)
        {
            return TypedResults.Problem(errors.ToProblemDetails(context.HttpContext));
        }

        return await next(context);
    }
}
