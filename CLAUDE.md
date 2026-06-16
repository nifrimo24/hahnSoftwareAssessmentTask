# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```bash
# Build entire solution
dotnet build

# Run the API
dotnet run --project Web.API

# Run the worker service
dotnet run --project WorkerServiceJobVacancyCompany

# Apply EF Core migrations
dotnet ef database update --project Infrastructure --startup-project Web.API

# Add a new migration
dotnet ef migrations add <MigrationName> --project Infrastructure --startup-project Web.API

# Run tests (if present)
dotnet test
```

## Architecture

This is a **.NET 9 Clean Architecture** solution with 5 projects:

| Project | Role |
|---|---|
| `Domain` | Entities, repository interfaces, domain events — no external dependencies |
| `Application` | MediatR commands/queries, FluentValidation validators, DTOs |
| `Infrastructure` | EF Core `ApplicationDbContext`, repository implementations, SQL Server migrations |
| `Web.API` | ASP.NET Core minimal API endpoints, DI wiring, auto-migration on dev startup |
| `WorkerServiceJobVacancyCompany` | Hangfire background service that polls an external jobs API every 5 minutes |

### Data Flow

External job data → Worker service (Hangfire, every 5 min) → `POST /upsert` on Web.API → `UpsertJobVacanciesCompaniesCommand` (MediatR) → Infrastructure repositories → SQL Server.

All commands and queries go through MediatR. The Application layer never references Infrastructure directly — only through the interfaces defined in Domain (`ICompanyRepository`, `IJobVacancyRepository`, `IUnitOfWork`).

### Key Domain Entities

- **`Company`** — Id, CompanyName, CompanyLogo, GeoLocation, Industry
- **`JobVacancy`** — Id, CompanyId (FK), ApiId, Title, Description, Excerpt, Level, Type, Url, PostedDate, CreatedAt, AnnualSalaryMin/Max, Currency

### API Endpoints (Minimal API)

```
POST   /companies        CreateCompanyCommand
PUT    /companies        UpdateCompanyCommand
GET    /job-vacancies    GetAllJobVacanciesQuery
POST   /job-vacancies    CreateJobVacancyCommand
PUT    /job-vacancies    UpdateJobVacancyCommand
POST   /upsert           UpsertJobVacanciesCompaniesCommand  (bulk create/update)
```

### Worker Service

Fetches from `https://jobicy.com/api/v2/remote-jobs?count=50&geo=latam` and calls `/upsert`. Logs results to `D:\JobVacancyCompany_Upsert\` with timestamps.

### Database

SQL Server. Dev connection string is in `Web.API/appsettings.Development.json`:
```
Server=localhost;Database=testDB;User Id=sa;Password=Cnf.2023;Encrypt=false
```

Auto-migration runs on startup in Development environment (`Web.API/Program.cs`).


## Team Conventions

- **Branch naming:** `reto/paulo`
- **Commit style:** conventional commits (`feat:`, `fix:`, `refactor:`, `docs:`)
- **New endpoint:** define el MediatR command/query en `Application`, registra el handler, luego mapea en `Web.API/Endpoints/`. No uses controllers.
- **New entity:** agrega en `Domain`, crea la EF config en `Infrastructure/Configurations/`, luego genera migration.
- **Validators:** todo comando con input externo lleva su `AbstractValidator<T>` en la misma carpeta que el command.

## Known Gotchas

- La migración se aplica automáticamente al arrancar en modo Development. En producción hay que correrla manualmente.
- El worker service necesita que la API esté corriendo antes — llama a `/upsert` vía HTTP, no directamente a la base de datos.
- `IUnitOfWork.SaveChangesAsync()` debe llamarse explícitamente al final de cada command handler; los repositorios no hacen auto-save.
- El campo `ApiId` en `JobVacancy` es la clave de idempotencia del upsert — duplicar un registro externo depende de que este valor sea único.
