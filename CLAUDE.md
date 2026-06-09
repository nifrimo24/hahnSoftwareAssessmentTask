# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```bash
# Build entire solution
dotnet build

# Run the Web API (development)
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

This is a .NET 9 solution using Clean Architecture with CQRS (via MediatR). It consists of two runnable services:

- **Web.API** — ASP.NET Core Minimal API exposing REST endpoints
- **WorkerServiceJobVacancyCompany** — .NET Worker Service that fetches remote job listings every 5 minutes (Hangfire cron) from the Jobicy API and POSTs them to the Web.API `/upsert` endpoint

### Layer Dependencies

```
Web.API → Application + Infrastructure
WorkerServiceJobVacancyCompany (standalone, calls Web.API over HTTP)
Application → Domain
Infrastructure → Domain + Application
Domain (no project dependencies)
```

### Domain Layer (`Domain/`)

Contains `Company` and `JobVacancy` entities, both inheriting from `AggregateRoot`. The `AggregateRoot` base class collects domain events (`DomainEvent` records implementing `INotification`) that are published by `ApplicationDbContext.SaveChangesAsync` via MediatR. Repository interfaces (`ICompanyRepository`, `IJobVacancyRepository`) and `IUnitOfWork` are defined here.

### Application Layer (`Application/`)

CQRS handlers using MediatR. Command handlers are `internal` classes. FluentValidation validators are registered alongside handlers via `DependencyInjection.cs`. All request/response types live in the same folder as their handler.

Key operations:
- `CreateCompanyCommand` / `UpdateCompanyCommand`
- `CreateJobVacancyCommand` / `UpdateJobVacancyCommand`
- `UpsertJobVacanciesCompaniesCommand` — bulk upsert: for each item, checks company existence by name, creates or updates company, then creates or updates job vacancy by `ApiId`
- `GetAllJobVacanciesQuery` — returns job vacancies with joined company data

### Infrastructure Layer (`Infrastructure/`)

`ApplicationDbContext` implements both `IApplicationDbContext` and `IUnitOfWork`. Entity configurations are in `Persistence/Configuration/` using EF Core Fluent API. Repositories are scoped services.

### Web.API Layer (`Web.API/`)

Minimal API — no controllers. Endpoints are registered in `Extensions/`. Available routes:
- `POST /companies`, `PUT /companies`
- `POST /job-vacancies`, `PUT /job-vacancies`, `GET /job-vacancies`
- `POST /upsert` — bulk upsert used by the worker service

### Worker Service (`WorkerServiceJobVacancyCompany/`)

Has its own DI setup and domain DTOs independent of the main solution layers. Uses Hangfire with SQL Server storage. Logs upsert responses to `D:\JobVacancyCompany_Upsert\`.

## Database

SQL Server. Connection string in `Web.API/appsettings.Development.json`:
- Server: `localhost`, Database: `testDB`, User: `sa`

The worker service also requires a Hangfire SQL Server connection configured in its own `appsettings.json`.