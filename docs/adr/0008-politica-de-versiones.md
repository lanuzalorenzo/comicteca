# 0008 — Política de versiones de la plataforma

**Fecha:** 15 de noviembre de 2026
**Estado:** Aceptada (la versión del SDK queda declarada en `global.json`; sin migración ejecutada)

## De qué iba

Comicteca nació en .NET 10: el primer commit ya declaraba `net10.0` y no ha cambiado de versión mayor. Faltaba una regla sobre cuándo cambiar, qué se toca y qué evidencia cierra el cambio. El 10 de noviembre de 2026 salió .NET 11, STS, que termina el 14 de noviembre de 2028, el mismo día que .NET 10 LTS. Migrar no alarga el soporte. La LTS siguiente, .NET 12, llega en noviembre de 2027.

## Qué decidí

1. **LTS por defecto.** Se adopta la LTS, no la STS. Una STS solo entra con un motivo concreto y escrito, y enmienda este documento antes de tocar los proyectos.
2. **Ventana de adopción.** La LTS se adopta dentro de los seis meses siguientes a su publicación y, en todo caso, antes de que caduque la versión en uso. Para .NET 12: entre noviembre de 2027 y mayo de 2028, con .NET 10 soportado hasta noviembre de 2028.
3. **Una sola versión declarada en tres sitios.** `global.json` fija la versión mayor y menor del SDK y acepta parches 10.0.xxx; `TargetFramework` va en cada `.csproj`; `Directory.Packages.props` fija los paquetes. Los tres se mueven en el mismo cambio.
4. **El cambio de versión es un cambio propio.** No se mezcla con características, arreglos ni actualizaciones de `LL.*`, y pasa por el revisor.
5. **Las mejoras no viajan con la versión.** Adoptar una característica de la plataforma es una decisión aparte y solo cuando sustituye algo que hoy se hace peor. Ver [`docs/plataforma.md`](../plataforma.md) para lo evaluado y descartado.
6. **Los parches no necesitan decisión.** Dependabot lleva los de paquetes; la etiqueta de la imagen (`sdk:10.0`, `aspnet:10.0`) trae el último parche al construir; la versión mayor y menor del SDK solo se mueve con el cambio de versión.

### Qué se toca en este repositorio

| Sitio | Qué cambia |
|---|---|
| `global.json` | La versión mayor y menor del SDK |
| Los `.csproj` de la solución (y el de Android) | `TargetFramework` |
| `Directory.Packages.props` | Paquetes del marco y transitivas fijadas (EF Core, ASP.NET Core, OpenAPI, Blazor WebAssembly, pruebas, etc.) |
| `dotnet-tools.json` | `dotnet-ef`, versión exacta y `rollForward` desactivado |
| `src/Comicteca.Api/Dockerfile` | `sdk` y `aspnet` |
| `src/Comicteca.Web/Dockerfile` | `sdk` |
| `.github/workflows/*.yml` | Versiones de `setup-dotnet` y acciones que la fijan |
| `LL.Hosting` y `LL.Security` | Comprobar que el paquete es consumible desde el TFM nuevo; si no, el cambio es de `shared-dotnet` |
| `docs/pruebas.md`, `AGENTS.md` | Requisitos y versión declarada |
| `tests/e2e` | Chromium, la API y la web con la versión nueva |

En las imágenes la versión la fija la etiqueta (`sdk:10.0`, `aspnet:10.0`), no `global.json`; el Dockerfile copia `global.json` al contexto del restore para que una etiqueta incompatible falle al construir.

### Qué cierra el cambio

1. El CI completo en verde en el PR: compilación y pruebas, enlaces, interfaz, secretos, dependencias, análisis estático e imágenes.
2. `dotnet format` sin cambios y `gitleaks` limpio.
3. Una entrada en `bitacora/` con la versión, el run y lo observado; `AGENTS.md` §Estados actualizada y los requisitos de `docs/pruebas.md`.
