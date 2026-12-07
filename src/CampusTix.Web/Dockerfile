# Build from the repository root:  docker build -f src/CampusTix.Web/Dockerfile -t campustix-web .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/CampusTix.Shared/CampusTix.Shared.csproj src/CampusTix.Shared/
COPY src/CampusTix.Web/CampusTix.Web.csproj src/CampusTix.Web/
RUN dotnet restore src/CampusTix.Web/CampusTix.Web.csproj
COPY src/CampusTix.Shared/ src/CampusTix.Shared/
COPY src/CampusTix.Web/ src/CampusTix.Web/
RUN dotnet publish src/CampusTix.Web/CampusTix.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update && apt-get install -y --no-install-recommends tzdata && rm -rf /var/lib/apt/lists/*
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "CampusTix.Web.dll"]
