using Api.Common.Http;


using Microsoft.AspNetCore.Antiforgery;

namespace Api.Features.Workspaces;

internal static class WorkspaceAntiforgery
{
    public static async Task<IResult?> ValidateAsync(IAntiforgery antiforgery, HttpContext http)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(http);
            return null;
        }
        catch (AntiforgeryValidationException)
        {
            var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
            return Results.Json(error.ToProblemDetails(http), statusCode: 400);
        }
    }
}
