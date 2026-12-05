using Api.Configurations;
using Api.Features.Identity;
using Api.Features.Notifications;
using Api.Features.Platform;
using Api.Features.Scheduling;
using Api.Features.Todos;

using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// Composition root only: each step lives in Configurations/ (shared setup) or in
// the feature folder it belongs to (FeatureExtensions next to the slices).
builder.AddServiceDefaults();
builder.AddApiConfiguration();
builder.AddPersistence();
builder.AddPermissionCatalogue();
builder.AddApiSecurity();
builder.AddApiIdentity();
builder.AddIdentityFeature();
builder.AddTodosFeature();
builder.AddNotificationsFeature();
builder.AddSchedulingFeature();
builder.AddPlatformFeature();

var app = builder.Build();

await app.PrepareApiAsync();
app.UseApiPipeline();
app.MapApiEndpoints();
app.Run();
