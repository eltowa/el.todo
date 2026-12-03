using Api.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

// Applies the EF Core migrations before the API (and its background workers)
// starts. Aspire runs this project as a short-lived resource and the API waits
// for it to finish successfully, so a fresh database always has every table
// (including app.reminders) before the workers query it.
string? connectionString =
    Environment.GetEnvironmentVariable("ConnectionStrings__todo-db")
    ?? (args.Length > 0 ? args[0] : null);

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "A database connection string is required via ConnectionStrings__todo-db.");
}

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention()
    .Options;

await using var db = new AppDbContext(options);

const int maxAttempts = 10;
TimeSpan retryDelay = TimeSpan.FromSeconds(2);

for (int attempt = 1; ; attempt++)
{
    try
    {
        await db.Database.MigrateAsync();
        Console.WriteLine("Database migrations applied.");
        return;
    }
    catch (Exception exception) when (attempt < maxAttempts)
    {
        Console.Error.WriteLine(
            $"Migration attempt {attempt}/{maxAttempts} failed: {exception.Message}");
        await Task.Delay(retryDelay);
    }
}
