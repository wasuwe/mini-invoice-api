# Build context is the repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so this layer is cached until a project file changes.
COPY global.json Directory.Build.props ./
COPY src/MiniInvoice.Api/MiniInvoice.Api.csproj src/MiniInvoice.Api/
COPY src/MiniInvoice.Application/MiniInvoice.Application.csproj src/MiniInvoice.Application/
COPY src/MiniInvoice.Domain/MiniInvoice.Domain.csproj src/MiniInvoice.Domain/
COPY src/MiniInvoice.Infrastructure/MiniInvoice.Infrastructure.csproj src/MiniInvoice.Infrastructure/
RUN dotnet restore src/MiniInvoice.Api/MiniInvoice.Api.csproj

COPY src/ src/
RUN dotnet publish src/MiniInvoice.Api/MiniInvoice.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "MiniInvoice.Api.dll"]
