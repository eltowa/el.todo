

using Microsoft.AspNetCore.Antiforgery;

namespace Api.Common.Http;

public sealed class AntiforgeryFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        HttpContext http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method)
            || HttpMethods.IsHead(http.Request.Method)
            || HttpMethods.IsOptions(http.Request.Method)
            || HttpMethods.IsTrace(http.Request.Method))
        {
            return await next(context);
        }

        IAntiforgery antiforgery = http.RequestServices.GetRequiredService<IAntiforgery>();
        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            var error = Error.Validation("antiforgery_invalid",
                "The antiforgery token is missing or invalid.");
            return TypedResults.Problem(error.ToProblemDetails(http));
        }

        return await next(context);
    }
}
