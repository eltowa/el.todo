using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.ChangeEmail;

public static class ChangeEmail
{
    public sealed record Request(string NewEmail, string Password);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.NewEmail).NotEmpty().EmailAddress().MaximumLength(256);
            RuleFor(x => x.Password).NotEmpty();
        }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/me/email/change", async (
                Request request,
                Handler handler,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<bool> result = await handler.Handle(request, cancellationToken);
                return !result.IsError
                    ? Results.Accepted()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        IIdentityEmailSender emailSender,
        IAuditWriter audit,
        AppDbContext db,
        ICurrentUser current)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (current.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            if (!await users.CheckPasswordAsync(user, request.Password))
                return (Error.Validation("invalid_password", "The password is invalid."));

            string newEmail = request.NewEmail.Trim().ToLowerInvariant();
            TodoIdentityUser? existing = await users.FindByEmailAsync(newEmail);
            if (existing is not null && existing.Id != user.Id)
                return (Error.Conflict("email_already_registered", "The email address is already registered."));

            string token = await users.GenerateChangeEmailTokenAsync(user, newEmail);
            audit.Security(SecurityAuditType.EmailChangeRequested, user.Id, user.Id);
            await db.SaveChangesAsync(cancellationToken);
            await emailSender.SendEmailChangeAsync(newEmail, token, cancellationToken);
            return (true);
        }
    }
}
