# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Solution Overview

This is a .NET 9 solution that fetches remote job vacancies from an external API and persists them to SQL Server. It consists of two runnable projects:

- **Web.API** — ASP.NET Core Minimal API (port 5191 in dev). Exposes REST endpoints consumed by the worker.
- **WorkerServiceJobVacancyCompany** — .NET Worker Service with Hangfire. Polls the Jobicy API every 5 minutes, transforms responses, and POST to Web.API's `/upsert` endpoint. Writes a JSON log file per run to `D:\JobVacancyCompany_Upsert\`.

Shared class libraries (no entry points):

- **Domain** — entities (`Company`, `JobVacancy`), repository interfaces, `IUnitOfWork`, and `AggregateRoot`/`DomainEvent` primitives.
- **Application** — MediatR commands/queries, FluentValidation validators, `IApplicationDbContext` interface.
- **Infrastructure** — EF Core `ApplicationDbContext`, repository implementations, EF entity configurations.

## Commands

```bash
# Build the whole solution
dotnet build hahnSoftwareAssessmentTask.sln

# Run the API (applies EF migrations automatically in Development)
dotnet run --project Web.API

# Run the worker service
dotnet run --project WorkerServiceJobVacancyCompany

# Add an EF Core migration
dotnet ef migrations add <MigrationName> --project Infrastructure --startup-project Web.API

# Apply migrations manually
dotnet ef database update --project Infrastructure --startup-project Web.API
```

Both projects require a SQL Server connection string in `appsettings.Development.json`:
```json
{ "ConnectionStrings": { "SqlServer": "Server=localhost;Database=testDB;User Id=sa;Password=...;Encrypt=false" } }
```

## Architecture

### Clean Architecture layers

```
Domain  ←  Application  ←  Infrastructure
                 ↑
              Web.API
```

Domain has no dependencies. Application depends only on Domain. Infrastructure implements Application interfaces. Web.API wires everything via `AddPresentation()` / `AddInfrastructure()` / `AddApplication()` extension methods.

### CQRS with MediatR

All business logic lives in `Application` as MediatR `IRequest` / `IRequestHandler` pairs. Web.API endpoints call `ISender.Send()` directly — there are no controllers. Handlers are registered via assembly scanning (`ApplicationAssemblyReference`).

### Upsert flow

The core operation is `POST /upsert` → `UpsertJobVacanciesCompaniesCommand`. For each item the handler:
1. Looks up the company by name — creates it if missing, updates it if found.
2. Looks up the job vacancy by `ApiId` — creates it if missing, updates it if found.
3. Returns a list of `UpsertJobVacancyCompanyResponse` with the resulting IDs.

### Domain events

`AggregateRoot` accumulates `DomainEvent` instances via `Raise()`. `ApplicationDbContext.SaveChangesAsync` publishes them via MediatR `IPublisher` after the DB write. No domain event handlers exist yet.

### Worker service

`UpsertJobVacancyCompanyService` hits `https://jobicy.com/api/v2/remote-jobs?count=50&geo=latam`, maps the response to `JobVacancyCompanyAPIRequest`, and POSTs to `http://localhost:5191/upsert`. The job is also registered as a Hangfire recurring job (`*/5 * * * *`) using the same SQL Server database.

### EF Core

Configurations are in `Infrastructure/Persistence/Configuration/`. `ApplicationDbContext` scans that assembly with `ApplyConfigurationsFromAssembly`. Migrations live in `Infrastructure/Persistence/Migrations/`. The API calls `ApplyMigrations()` at startup in Development via `MigrationExtension`.

## Team Conventions

- **CQRS & MediatR Strictness:** - `Commands` must mutate state and return either `void`, an ID, or a specific Response record. 
  - `Queries` must only read data and should strictly use `.AsNoTracking()` in EF Core to avoid performance overhead.
  - Keep one `IRequestHandler` per file, placed next to its corresponding `IRequest`.
- **Naming Standards:**
  - Interfaces must be prefixed with `I` (e.g., `IJobVacancyRepository`).
  - Private fields for dependency injection must be `readonly` and prefixed with an underscore (e.g., `_dbContext`).
  - Handlers should be named explicitly (e.g., `UpsertJobVacanciesCompaniesCommandHandler`).
- **Minimal API Structure:** - Group endpoints using extension methods (e.g., `app.MapJobVacancyEndpoints()`) rather than cluttering `Program.cs`. 
  - Fast fail: Validate inputs using FluentValidation before passing the request to MediatR.
- **Asynchronous Programming:** - Always use `async/await` and append `Async` to method names in Repositories and Services. 
  - Pass `CancellationToken` through all asynchronous calls, especially down to EF Core and `HttpClient` methods, to gracefully handle aborted requests.

## Known Gotchas

1. **EF Core Change Tracker in Upsert Flow:** The `POST /upsert` endpoint processes batches of job vacancies. If processing hundreds of records, EF Core's Change Tracker can become a memory bottleneck. **Rule:** If batch sizes grow, consider using `.AsNoTracking()` for the existence check and only attaching entities when an update or insert is strictly necessary.
2. **Hangfire Database Initialization:** Hangfire automatically creates its required tables in SQL Server on the first run. Ensure the connection string used by the `WorkerServiceJobVacancyCompany` has sufficient DDL permissions (like `db_ddladmin`) during the initial deployment, otherwise the worker will crash on startup.
3. **Socket Exhaustion in Worker:** The worker polls the Jobicy API every 5 minutes. Do not instantiate `new HttpClient()` directly in the `UpsertJobVacancyCompanyService`. Always use `IHttpClientFactory` registered in the DI container to manage HTTP connections efficiently and prevent socket exhaustion.
4. **Log File Permissions:** The worker writes JSON logs to `D:\JobVacancyCompany_Upsert\`. Ensure the application pool or the user running the worker service has explicit write permissions to this directory, or it will throw an `UnauthorizedAccessException`.

## Deploy & Release Commands

While the `Commands` section covers local development, use the following for deployment and production builds:

```bash
# Publish Web.API for production (Self-contained or Framework-dependent)
dotnet publish src/Web.API/Web.API.csproj -c Release -o ./publish/api

# Publish Worker Service
dotnet publish src/WorkerServiceJobVacancyCompany/WorkerServiceJobVacancyCompany.csproj -c Release -o ./publish/worker

# Build and run using Docker Compose (if a docker-compose.yml is configured)
docker-compose up --build -d

# Generate SQL script for migrations (useful for DBA reviews or CI/CD pipelines)
dotnet ef migrations script -i -o script.sql --project Infrastructure --startup-project Web.API