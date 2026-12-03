using Api.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Api.Configurations;

/// <summary>Persistence setup: the single application DbContext.</summary>
public static class PersistenceConfigurationExtensions
{
    public static IHostApplicationBuilder AddPersistence(this IHostApplicationBuilder builder)
    {
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("todo-db"))
                .UseSnakeCaseNamingConvention());
        return builder;
    }
}
