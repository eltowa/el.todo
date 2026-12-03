using Carter;

namespace Api.Common.Http;

/// <summary>
/// Base class for the Carter modules. Every route is mapped inside the feature
/// area's v1 API version set, so versioning metadata, reporting and the OpenAPI
/// tags stay meaningful.
/// </summary>
public abstract class ApiModule : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        IEndpointRouteBuilder versioned = app.NewVersionedApi(AreaName);
        AddVersionedRoutes(versioned);
    }

    protected abstract void AddVersionedRoutes(IEndpointRouteBuilder app);

    // Api.Features.<Area>.<Slice> -> <Area>; fall back to the module type name.
    private string AreaName
    {
        get
        {
            string[] parts = GetType().Namespace?.Split('.') ?? [];
            return parts.Length >= 3 ? parts[2] : GetType().Name;
        }
    }
}
