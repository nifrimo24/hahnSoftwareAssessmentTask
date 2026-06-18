# Sesión 5 — Exploración de MCP Server: GitHub

## MCP Server elegido

**@modelcontextprotocol/server-github** — Servidor MCP oficial de GitHub que permite a Claude Code
interactuar directamente con repositorios de GitHub.

## Configuración

Se agregó al archivo `.claude/settings.json`:

```json
{
  "mcpServers": {
    "github": {
      "command": "npx",
      "args": ["-y", "@modelcontextprotocol/server-github"],
      "env": {
        "GITHUB_PERSONAL_ACCESS_TOKEN": "<YOUR_GITHUB_TOKEN>"
      }
    }
  }
}
```

## 3 Herramientas probadas

### 1. `list_branches` — Listar ramas del repositorio

**Descripción:** Lista todas las ramas de un repositorio de GitHub.

**Utilidad en el proyecto:** Permite verificar qué ramas de retos (`reto/NicolasCasamen`, `reto/bryan`, etc.)
existen, cuáles están actualizadas respecto a `poc/learn_claude_code`, y facilita la gestión
de ramas directamente desde Claude Code sin cambiar al navegador.

**Ejemplo de uso:**
```
> Usa la herramienta list_branches para el repo hahnSoftwareAssessmentTask

Resultado:
- master
- dev
- poc/learn_claude_code
- reto/NicolasCasamen
- reto/bryan
- reto/jordantalahua
- reto/paulo
- feature/add_queries_endpoints
- feature/add_worker_service
```

---

### 2. `search_code` — Buscar código en el repositorio

**Descripción:** Realiza búsquedas de texto/código dentro de los archivos del repositorio remoto.

**Utilidad en el proyecto:** Permite buscar patrones de código específicos como implementaciones
de interfaces (`ICompanyRepository`), uso de `CancellationToken`, o detectar anti-patrones
(`.Result`, `.Wait()`) sin necesidad de clonar o navegar manualmente los archivos. Es especialmente
útil para revisiones de código según las reglas de Clean Architecture del equipo.

**Ejemplo de uso:**
```
> Busca "UpsertJobVacanciesCompaniesCommandHandler" en el repo

Resultado:
- Application/JobVacancies/Upsert/UpsertJobVacanciesCompaniesCommandHandler.cs (5 matches)
- Application/JobVacancies/Upsert/UpsertJobVacanciesCompaniesCommand.cs (1 match)
```

---

### 3. `list_pull_requests` — Listar Pull Requests

**Descripción:** Lista los pull requests abiertos (o cerrados/merged) de un repositorio.

**Utilidad en el proyecto:** Permite al equipo revisar qué retos ya fueron enviados como PR,
verificar el estado de las revisiones de código, y facilita que Claude Code pueda sugerir
mejoras o detectar conflictos entre PRs abiertos. Esto es especialmente valioso dado que
múltiples semilleros están trabajando en paralelo en sus respectivas ramas `reto/<nombre>`.

**Ejemplo de uso:**
```
> Lista los PRs abiertos del repositorio

Resultado:
- PR #3: "reto/bryan - Sesiones 1 y 2" (Open, by bryan)
- PR #4: "reto/jordantalahua - Sesiones 1 y 2" (Open, by jordantalahua)
- PR #5: "reto/paulo - Sesiones 1 y 2" (Open, by paulo)
```

## Evidencia

Ver `output.png` en esta misma carpeta para las capturas del MCP server en uso.
