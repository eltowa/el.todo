using Api.Infrastructure.Security;
using Api.Services.Identity;

namespace Api.Configurations;

/// <summary>
/// Wires the global Identity permission catalogue. PostgreSQL stores the
/// definitions and the Identity claims; Redis caches reads when a connection is
/// configured and tests use a null cache so database setup is never shadowed.
/// </summary>
public static class PermissionConfigurationExtensions
{
    public static IHostApplicationBuilder AddPermissionCatalogue(this IHostApplicationBuilder builder)
    {
        if (builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddScoped<IAuthorizationCache, NullAuthorizationCache>();
        }
        else
        {
            string? redis = builder.Configuration.GetConnectionString("redis");
            if (string.IsNullOrWhiteSpace(redis))
            {
                builder.Services.AddDistributedMemoryCache();
            }
            else
            {
                builder.Services.AddStackExchangeRedisCache(options =>
                {
                    options.Configuration = redis;
                    options.InstanceName = "el-todo:";
                });
            }

            builder.Services.AddScoped<IAuthorizationCache, DistributedAuthorizationCache>();
        }

        builder.Services.AddScoped<IPermissionStore, PermissionStore>();
        return builder;
    }
}
