# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```bash
# Build entire solution
dotnet build

# Run the Web API (development) — port 5191
dotnet run --project Web.API

# Run the Worker Service
dotnet run --project WorkerServiceJobVacancyCompany

# Add EF Core migration
dotnet ef migrations add <MigrationName> --project Infrastructure --startup-project Web.API

# Apply EF Core migrations manually
dotnet ef database update --project Infrastructure --startup-project Web.API
```

Migrations are auto-applied on startup when `ASPNETCORE_ENVIRONMENT=Development`.

## Architecture

This is a .NET 9 solution using Clean Architecture with CQRS (via MediatR). It consists of two independently runnable services:

- **Web.API** — ASP.NET Core Minimal API exposing REST endpoints on `http://localhost:5191`
- **WorkerServiceJobVacancyCompany** — .NET Worker Service that fetches remote job listings every 5 minutes from the Jobicy API (`https://jobicy.com/api/v2/remote-jobs?count=50&geo=latam`) and POSTs them to the Web.API `/upsert` endpoint

### Layer Dependencies

```
Web.API → Application + Infrastructure
WorkerServiceJobVacancyCompany (standalone, calls Web.API over HTTP)
Application → Domain
Infrastructure → Domain + Application
Domain (no project dependencies)
```

### Domain Layer (`Domain/`)

`Company` and `JobVacancy` entities inherit from `AggregateRoot`. The `AggregateRoot` base class collects domain events (`DomainEvent` records implementing `INotification`) that are published by `ApplicationDbContext.SaveChangesAsync` via MediatR **after** the DB save completes. Repository interfaces (`ICompanyRepository`, `IJobVacancyRepository`) and `IUnitOfWork` are defined here.

### Application Layer (`Application/`)

CQRS handlers using MediatR. All request/response types are co-located in the same folder as their handler. Key operations:

- `CreateCompanyCommand` / `UpdateCompanyCommand`
- `CreateJobVacancyCommand` / `UpdateJobVacancyCommand`
- `UpsertJobVacanciesCompaniesCommand` — bulk upsert: for each item, checks company by name → create or update company → check job vacancy by `ApiId` → create or update vacancy. Internally dispatches sub-commands via `ISender`.
- `GetAllJobVacanciesQuery` — returns job vacancies with joined company data

FluentValidation validators are auto-registered from the assembly via `DependencyInjection.cs`.

### Infrastructure Layer (`Infrastructure/`)

`ApplicationDbContext` implements both `IApplicationDbContext` and `IUnitOfWork`. EF configurations are in `Persistence/Configuration/` using Fluent API. Repositories are scoped services.

### Web.API Layer (`Web.API/`)

Minimal API — no controllers. All endpoints are defined directly in `Program.cs`, grouped with `#region` blocks:

- `POST /companies`, `PUT /companies`
- `POST /job-vacancies`, `PUT /job-vacancies`, `GET /job-vacancies`
- `POST /upsert` — bulk upsert consumed by the worker service

### Worker Service (`WorkerServiceJobVacancyCompany/`)

Completely isolated from the main solution layers — has its own DI setup, domain DTOs, and no project references to `Application`, `Domain`, or `Infrastructure`. Uses Hangfire with SQL Server storage and a recurring job every 5 minutes (`*/5 * * * *`). Logs upsert responses as JSON files to `D:\JobVacancyCompany_Upsert\`.

## Database

SQL Server. Both services connect to the same database using the connection string key `SqlServer`, configured independently in each service's own `appsettings.json`.

- Server: `localhost`, Database: `testDB`, User: `sa`

## Team Conventions

- **Command handlers are `internal`**, not `public`. Only the command/query records are public.
- **CQRS types are co-located**: command, handler, and request/response records all live in the same folder (e.g., `Application/JobVacancies/Create/`).
- **Domain entity identity fields use `private set`** (`Id`, `CompanyName`). Mutable attributes use `public set`.
- **Endpoint grouping**: Minimal API endpoints in `Program.cs` are separated using `#region` / `#endregion` blocks by entity.
- **Worker is fully decoupled**: do not add project references from `WorkerServiceJobVacancyCompany` to `Application`, `Domain`, or `Infrastructure`. Communication is HTTP only.

## Gotchas

- **`D:\JobVacancyCompany_Upsert\` must exist** on disk before running the worker service. It does not create the directory automatically — the service will throw if it's missing.
- **Worker depends on Web.API running first.** The worker hardcodes `http://localhost:5191/upsert`. Start Web.API before the worker, or the upsert calls will fail silently (status logged to file, no exception bubbles up).
- **Domain events publish after save.** `ApplicationDbContext.SaveChangesAsync` saves to DB first, then publishes events. Event handlers cannot roll back the transaction.
- **`AddPersistance` is a known typo** (missing an 's') in `Infrastructure/DependencyInjection.cs`. Do not rename it without updating the caller in `AddInfrastructure`.
- **`WeatherForecast` record in `Program.cs`** is unused scaffolding left over from the project template. It is safe to delete.
- **Hangfire requires its own schema** in SQL Server. On first run, Hangfire auto-creates its tables in the `testDB` database. If the DB doesn't exist yet, run Web.API first (it applies EF migrations) before starting the worker.
