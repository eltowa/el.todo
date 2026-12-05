using System.Text.Json.Serialization;

using Api.Common.Http;
using Api.Features.Identity.RegisterUser;

using Asp.Versioning;
using Asp.Versioning.ApiExplorer;

using Carter;

using FluentValidation;

namespace Api.Configurations;

/// <summary>
/// Cross-cutting API setup: OpenAPI/JSON, ambient context, validators, the Carter
/// modules and API versioning.
/// </summary>
public static class ApiConfigurationExtensions
{
    public static IHostApplicationBuilder AddApiConfiguration(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOpenApi();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddCarter();
        builder.Services.AddValidatorsFromAssemblyContaining<RegisterUser.Validator>();
        builder.Services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        })
        .AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = true;
        });
        return builder;
    }
}
