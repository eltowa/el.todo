using Api.Common.Http;

using Microsoft.AspNetCore.Antiforgery;

namespace Api.Features.Identity.GetAntiforgeryToken;

public static class GetAntiforgeryToken
{
    public sealed record Response(string Token);
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/auth/antiforgery", (
                HttpContext http,
                IAntiforgery antiforgery) =>
            {
                AntiforgeryTokenSet set = antiforgery.GetAndStoreTokens(http);
                return Results.Ok(new Response(set.RequestToken ?? ""));
            }).AllowAnonymous();
        }
    }
}
