# CampusTix

Campus event ticketing and hall rentals — 420-U54-LA team project.

## Structure

```
CampusTix.slnx
src/
  CampusTix.Web/       ASP.NET Core MVC — member + admin UI, ASP.NET Identity
    Areas/Admin/       admin pages (events, halls, approvals, calendar)
    Data/              Identity DbContext
    Services/          typed client for the WebAPI (sends the JWT)
  CampusTix.Api/       ASP.NET Core WebAPI — JWT auth, EF Core
    Controllers/
    Data/              AppDbContext, migrations
    Models/            entities: Category, Hall, Event, Booking
    Services/          BookingService (conflict detection)
  CampusTix.Shared/    DTOs and enums shared by Web and Api
    Dtos/
tests/
  CampusTix.Tests/     xUnit tests
```

## Getting started

```powershell
dotnet build
dotnet run --project src/CampusTix.Api
dotnet run --project src/CampusTix.Web
```

Secrets (connection strings, JWT key) go in `dotnet user-secrets` locally and Azure Key Vault in the cloud — never in the repo.
