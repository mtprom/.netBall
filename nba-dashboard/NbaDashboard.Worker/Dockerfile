FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore dependencies first (layer-cached)
COPY ["NbaDashboard.Worker/NbaDashboard.Worker.csproj", "NbaDashboard.Worker/"]
COPY ["NbaDashboard.Core/NbaDashboard.Core.csproj", "NbaDashboard.Core/"]
COPY ["NbaDashboard.Infrastructure/NbaDashboard.Infrastructure.csproj", "NbaDashboard.Infrastructure/"]
RUN dotnet restore "NbaDashboard.Worker/NbaDashboard.Worker.csproj"

COPY . .
WORKDIR "/src/NbaDashboard.Worker"
# Skia ships a library for every platform. Keep only this one, or the image grows by about 400 MB.
RUN dotnet publish -c Release --use-current-runtime --self-contained false -o /app/publish

FROM base AS final
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
RUN touch /app/desk-enabled
ENTRYPOINT ["dotnet", "NbaDashboard.Worker.dll"]
