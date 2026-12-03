namespace Api.Features.Platform;

/// <summary>Registers the retention cleanup service and its worker.</summary>
public static class PlatformFeatureExtensions
{
    public static IHostApplicationBuilder AddPlatformFeature(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<Workers.RunRetentionCleanupService>();
        if (!builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddHostedService<Workers.RetentionWorker>();
        }

        return builder;
    }
}
