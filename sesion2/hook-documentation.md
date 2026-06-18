# Sesión 2 — Hook PostToolUse: Build Automático

## Regla del equipo protegida

> Todo código .NET debe compilar correctamente antes de hacer commit.

## Descripción del Hook

Se configuró un hook `PostToolUse` en `.claude/settings.json` que se activa automáticamente
cada vez que Claude Code edita o crea un archivo con extensión `.cs`, `.csproj` o `.sln`.

### Comportamiento

1. **Matcher:** `Edit|Write` — se activa después de cualquier operación de edición o escritura de archivos.
2. **Filtro:** Solo actúa sobre archivos `.cs`, `.csproj` y `.sln`. Para otros tipos de archivo, el hook sale sin hacer nada (`exit 0`).
3. **Acción:** Ejecuta `dotnet build` en PowerShell.
4. **Resultado:** Devuelve `BUILD SUCCEEDED` o `BUILD FAILED` como contexto adicional al agente, permitiéndole auto-corregir errores de compilación inmediatamente.
5. **Timeout:** 120 segundos para compilaciones grandes.

### Configuración (`.claude/settings.json`)

```json
{
  "hooks": {
    "PostToolUse": [
      {
        "matcher": "Edit|Write",
        "hooks": [
          {
            "type": "command",
            "command": "...(ver archivo .claude/settings.json)...",
            "shell": "powershell",
            "timeout": 120,
            "statusMessage": "Running dotnet build..."
          }
        ]
      }
    ]
  }
}
```

## Evidencia

Ver `output.png` en esta misma carpeta para la captura del hook ejecutándose.
