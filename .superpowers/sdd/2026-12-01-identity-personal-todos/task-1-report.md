# Task 1 Report

- **Status:** Implemented and verified.
- **Commits:** None.
- **TDD:** Not applicable; Task 1 is package/project/AppHost configuration scaffolding.
- **Restore:** `dotnet restore el.todo.slnx --nologo` — passed.
- **Build:** `dotnet build el.todo.slnx --no-restore --nologo` — passed with 0 warnings and 0 errors.
- **Weather scaffold:** Removed `Program.cs` weather forecast endpoint and record. Existing `src/Api/Api.http` retains a weather request outside the Task 1 file scope.
- **Staged implementation:** `src/Api/Api.csproj`, `src/Api/Program.cs`, `src/AppHost/AppHost.cs`, `src/AppHost/AppHost.csproj`, `el.todo.slnx`, `Directory.Packages.props`, `tests/Directory.Build.props`, `tests/Unit/Unit.csproj`, `tests/Integration/Integration.csproj`, and `tests/Architecture/Architecture.csproj`.
- **Concerns:** Central package management requires compatible ASP.NET Core/EF/Npgsql versions; the manifest uses matching .NET 11 release-candidate EF/Identity and release-candidate Npgsql versions. The existing ServiceDefaults project is excluded from central package management because it uses framework-aligned package versions.

## Round 1 Fix

- **Change:** Removed the obsolete weather forecast request block from `src/Api/Api.http`.
- **Verification command:** `rg -n -i 'weatherforecast|WeatherForecast' src/Api`
- **Output:** no matches; `rg` exit code 1 is expected because the pattern was absent.
- **Staged scope:** `src/Api/Api.http` only for this fix.
