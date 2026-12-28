# 0005 — Compilación y paquetes centralizados

**Fecha:** 5 de noviembre de 2026
**Estado:** Aceptada

## De qué iba

La solución fue creciendo hasta tener varios proyectos (`Domain`, `Application`, `Infrastructure`, `Api`, `Client`, `Web`) y dos proyectos de pruebas. Cada `.csproj` repetía versiones de paquetes y ajustes de compilación, con riesgo de deriva entre proyectos y entre locales y CI.

## Qué decidí

- **Versiones centralizadas** en `Directory.Packages.props` (Central Package Management): los `.csproj` referencian paquetes sin versión y las versiones viven en un único archivo.
- **Ajustes comunes** en `Directory.Build.props`: `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, analizadores y idioma. La compilación Release con `-warnaserror` es la misma en local y en CI.
- **SDK fijado** en `global.json` y `dotnet-tools.json` con `dotnet-ef` en versión exacta y sin `rollForward`.
- **Paquetes `LL.*` por versión fijada** desde GitHub Packages; no se usan rangos flotantes.
- **Restore auditable:** el CI y `dotnet restore` usan `NuGetAudit` para fallar ante vulnerabilidades conocidas; Dependabot agrupa actualizaciones de NuGet, npm y acciones.
- **Solución explícita:** `Comicteca.slnx` incluye los proyectos de la API, la web, el contrato compartido y sus pruebas. El proyecto Android se compila aparte para no meter el workload `maui-android` en el CI principal.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Versiones por proyecto | Autonomía entre proyectos | Deriva y conflictos de transitivas; el centro único es más simple para un repositorio |
| Paquetes propios empaquetados en el repo | Sin feed externo | Duplicaría `LL.*` y rompería la independencia de la plataforma |
| Flotar versiones `*` o `latest` | Menos mantenimiento | Builds no reproducibles y cambios de comportamiento sin revisión |

## Qué gano y qué pierdo

- **Gano** builds reproducibles, avisos como errores y un solo sitio para actualizar versiones.
- **Pierdo** algo de flexibilidad por proyecto: un paquete nuevo exige tocar el archivo central. Es el coste esperado.
