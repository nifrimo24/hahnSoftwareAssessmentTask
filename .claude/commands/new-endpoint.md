---
description: Use this command when the user wants to add a new API endpoint, create a new CQRS command or query, scaffold a new feature, or add a new operation following the Clean Architecture pattern of this project. Triggers on phrases like "add endpoint", "new command", "new query", "new feature", "scaffold", "agregar endpoint", "nuevo comando", "nueva query".
---

Create a complete CQRS endpoint following the exact Clean Architecture patterns of this project.

Arguments: $ARGUMENTS
Expected format: `<EntityName> <OperationType>` — e.g. `Company GetById`, `JobVacancy Delete`, `Company GetAll`

OperationType must be one of: `Create`, `Update`, `Delete`, `GetById`, `GetAll`, or a custom name.

---

## Rules to follow (DO NOT deviate from these)

- Commands/Queries are `record` types, not classes
- Handlers are `internal class`, not public
- All constructor dependencies validated with `?? throw new ArgumentNullException(nameof(...))`
- Commands return `int` (the entity Id). Queries return `IReadOnlyList<ResponseDto>` or a single DTO
- Queries NEVER call `SaveChangesAsync`. Commands ALWAYS do.
- Namespaces follow the pattern: `Application.<EntityName>s.<OperationType>`
- Response DTOs live in `Application.<EntityName>s.Common.Responses`
- After creating files, register the endpoint in `Web.API/Program.cs`

---

## Step-by-step — execute every step in order

### Step 1 — Determine the operation type
- If OperationType contains "Get" → it is a **Query** (read-only, returns DTO)
- Otherwise → it is a **Command** (mutates state, returns `int`)

### Step 2 — Create the Command or Query record

**Path:** `Application/<EntityName>s/<OperationType>/<EntityName><OperationType>Command.cs`
or `...Query.cs` for queries.

Command template:
```csharp
using Domain.<EntityName>s;
using MediatR;

namespace Application.<EntityName>s.<OperationType>;

public record <EntityName><OperationType>Command(
    // properties based on the operation
) : IRequest<int>;
```

Query template:
```csharp
using Application.<EntityName>s.Common.Responses;
using MediatR;

namespace Application.<EntityName>s.<OperationType>;

public record <EntityName><OperationType>Query() : IRequest<IReadOnlyList<<EntityName>Response>>;
```

### Step 3 — Create the Handler

**Path:** `Application/<EntityName>s/<OperationType>/<EntityName><OperationType>CommandHandler.cs`
or `...QueryHandler.cs`.

Command handler template:
```csharp
using Domain.<EntityName>s;
using Domain.Primitives;
using MediatR;

namespace Application.<EntityName>s.<OperationType>;

internal class <EntityName><OperationType>CommandHandler : IRequestHandler<<EntityName><OperationType>Command, int>
{
    private readonly I<EntityName>Repository _<entityName>Repository;
    private readonly IUnitOfWork _unitOfWork;

    public <EntityName><OperationType>CommandHandler(I<EntityName>Repository <entityName>Repository, IUnitOfWork unitOfWork)
    {
        _<entityName>Repository = <entityName>Repository ?? throw new ArgumentNullException(nameof(<entityName>Repository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<int> Handle(<EntityName><OperationType>Command command, CancellationToken cancellationToken)
    {
        // implementation
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return entity.Id;
    }
}
```

For **Update** handlers: check existence first with `ExistsAsync`, throw `ArgumentNullException` if not found, then mutate entity properties directly.

For **Delete** handlers: check existence, get entity, call `_repository.Remove(entity)`, then SaveChanges.

Query handler template:
```csharp
using Application.<EntityName>s.Common.Responses;
using Domain.<EntityName>s;
using MediatR;

namespace Application.<EntityName>s.<OperationType>;

internal class <EntityName><OperationType>QueryHandler : IRequestHandler<<EntityName><OperationType>Query, IReadOnlyList<<EntityName>Response>>
{
    private readonly I<EntityName>Repository _<entityName>Repository;

    public <EntityName><OperationType>QueryHandler(I<EntityName>Repository <entityName>Repository)
    {
        _<entityName>Repository = <entityName>Repository ?? throw new ArgumentNullException(nameof(<entityName>Repository));
    }

    public async Task<IReadOnlyList<<EntityName>Response>> Handle(<EntityName><OperationType>Query query, CancellationToken cancellationToken)
    {
        var items = await _<entityName>Repository.GetAll<EntityName>s();
        return items.Select(x => new <EntityName>Response(/* map properties */)).ToList();
    }
}
```

### Step 4 — Create Response DTO (queries only)

**Path:** `Application/<EntityName>s/Common/Responses/<EntityName>Response.cs`

```csharp
namespace Application.<EntityName>s.Common.Responses;

public record <EntityName>Response(
    // properties mirroring the domain entity
);
```

### Step 5 — Add repository method if needed

If the operation requires a new repository method (e.g. `GetAllCompanies`, `GetByIdAsync` if it doesn't exist):
1. Add the method signature to `Domain/<EntityName>s/I<EntityName>Repository.cs`
2. Implement it in `Infrastructure/Persistence/Repositories/<EntityName>Repository.cs`

### Step 6 — Register the endpoint in Web.API/Program.cs

Add the import at the top and map the endpoint following the existing pattern:

```csharp
// Import at top
using Application.<EntityName>s.<OperationType>;

// Endpoint registration (after existing endpoints)
app.Map<HttpVerb>("/<entity-name-kebab-case>", async (ISender mediator, [FromBody] <EntityName><OperationType>Command command) =>
{
    var result = await mediator.Send(command);
    return Results.Ok(result);
});
```

- POST → Create commands
- PUT → Update commands
- DELETE → Delete commands (no `[FromBody]`, use route param)
- GET → Queries (no `[FromBody]`, use `new Query()`)

### Step 7 — Report what was created

List every file created or modified with its full path.
