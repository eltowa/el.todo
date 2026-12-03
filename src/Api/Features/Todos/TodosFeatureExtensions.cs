namespace Api.Features.Todos;

/// <summary>Registers the Todo slice handlers next to their implementations.</summary>
public static class TodosFeatureExtensions
{
    public static IHostApplicationBuilder AddTodosFeature(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<Api.Features.Todos.CreateTodo.CreateTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.GetTodos.GetTodos.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.GetTodo.GetTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.UpdateTodo.UpdateTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.CompleteTodo.CompleteTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.ReopenTodo.ReopenTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.DeleteTodo.DeleteTodo.Handler>();
        builder.Services.AddScoped<Api.Features.Todos.RestoreTodo.RestoreTodo.Handler>();
        return builder;
    }
}
