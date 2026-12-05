namespace Api.Features.Identity;

/// <summary>Registers the Identity slice handlers next to their implementations.</summary>
public static class IdentityFeatureExtensions
{
    public static IHostApplicationBuilder AddIdentityFeature(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<Api.Features.Identity.RegisterUser.RegisterUser.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ConfirmEmail.ConfirmEmail.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.Login.Login.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.Refresh.RefreshSession.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.RequestPasswordReset.RequestPasswordReset.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ResetPassword.ResetPassword.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ChangePassword.ChangePassword.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ResendEmailConfirmation.ResendEmailConfirmation.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.Profile.UpdateProfile.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.Profile.UpdatePreferences.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ChangeEmail.ChangeEmail.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.ChangeEmail.ConfirmEmailChange.Handler>();
        builder.Services.AddScoped<Api.Features.Identity.Account.DeleteAccount.Handler>();
        return builder;
    }
}
