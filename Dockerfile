# syntax=docker/dockerfile:1

# Build stage: restore, then publish the API and the EF Core migrator.
# The migrator is shipped in the same image so the deploy step can run it as a
# one-off job (`docker run <image> dotnet migrator/Migrator.dll`) before the API.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Packages.props ./
COPY src/Api/Api.csproj src/Api/
COPY src/ServiceDefaults/ServiceDefaults.csproj src/ServiceDefaults/
COPY src/Migrator/Migrator.csproj src/Migrator/
RUN dotnet restore src/Migrator/Migrator.csproj

COPY src/Api/ src/Api/
COPY src/ServiceDefaults/ src/ServiceDefaults/
COPY src/Migrator/ src/Migrator/
RUN dotnet publish src/Api/Api.csproj --configuration Release --no-restore --output /app
RUN dotnet publish src/Migrator/Migrator.csproj --configuration Release --no-restore --output /app/migrator

# Runtime stage: one image, two run roles. The API is the default entry point;
# the migrator is invoked by overriding the command.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
COPY --from=build /app ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Api.dll"]
