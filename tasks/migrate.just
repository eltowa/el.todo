set working-directory := '..'

[doc('List the migration tasks. Example: just migrate')]
default:
    @just --list migrate

[doc('Apply migrations to a local PostgreSQL database. Example: just migrate up')]
up:
    env 'ConnectionStrings__todo-db=Host=localhost;Database=todo;Username=postgres;Password=postgres' \
      dotnet ef database update \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext

[doc('Create a migration. Example: just migrate add AddTodoIndex')]
add name:
    dotnet ef migrations add {{ name }} \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext \
      --output-dir Infrastructure/Persistence/Migrations

[doc('List applied and pending migrations. Example: just migrate list')]
list:
    dotnet ef migrations list \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext

[doc('Fail when the model snapshot has uncommitted changes. Example: just migrate pending')]
pending:
    dotnet ef migrations has-pending-model-changes \
      --project src/Api/Api.csproj \
      --startup-project src/Api/Api.csproj \
      --context AppDbContext
