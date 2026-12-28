<img src="assets/iconos/comicteca.svg" width="64" alt="Icono de Comicteca">

# Comicteca

Comicteca es mi lista de cómics. Funciona como el índice de una biblioteca: no guarda los tebeos, dice cuáles tengo, de qué editorial y en qué número. La empecé porque seguía las novedades en una web de pago y solo necesitaba una cosa de ella: saber cuándo sale el siguiente tomo de las series que leo.

> **Estado:** Parcial (2026-12-28). La aplicación se usa a diario en la red de casa con Docker local: API y web en un mismo `compose.yaml`, autenticación por clave local en modo `Local` y persistencia SQLite. La colección real del propietario se carga desde un CSV montado fuera de Git y su recuento no se publica. El [ADR 0020](docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) mantiene el Catálogo local de colecciones, obras y fichas, con asociaciones de cuenta «Tengo» y «Leído» independientes, búsqueda por EAN/ISBN, administración e importación, conciliación y cuarentena; las fuentes externas siguen fuera. El [ADR 0023](docs/adr/0023-autenticacion-doble-modo-y-azure-preparado.md) añade el modo `EntraId` (OIDC/MSAL) y recupera SQL Server, telemetría de Azure Monitor, Bicep y workflows de publicación como **código preparado, no desplegado**: los recursos de Azure se borraron el 28 de diciembre de 2026 y no hay tenant ni suscripción activos. La notificación de novedades sigue en diseño. El cliente Android está en **Parcial**: comparte contrato con la web, admite los dos modos de autenticación y suma 261 pruebas de núcleo en verde; faltan la compilación del APK en este equipo por falta de SDK, la e2e en emulador, el móvil físico y la cámara real.

Es la aplicación principal del portfolio público: los paquetes compartidos `LL.*` llegan aquí después de estar en verde en el banco de pruebas, [`lab-api-local-azure`](https://github.com/lanuzalorenzo/lab-api-local-azure). Los controles propios, como la CSP y el perfil de cabeceras, nacen aquí y suben a la plataforma cuando se generalizan.

## Qué hace hoy

- Mantiene el Catálogo local de colecciones, obras y fichas, con alta, edición, baja, importación CSV, conciliación de una colección heredada y cuarentena de filas sin conciliar. No hay integraciones con fuentes de terceros: el catálogo es propio.
- «Mi colección» se deriva del Catálogo y de las asociaciones de la cuenta, agrupada por obra y editorial, con «Tengo» y «Leído» independientes por ficha; se permite «Leído» sin «Tengo» y vaciar las dos marcas retira la ficha de la colección.
- Busca por título o editorial y por EAN/ISBN, con lector local de códigos por cámara en Android y respaldo de entrada manual.
- Autenticación por configuración (`Autenticacion:Modo`): `Local` (por defecto) usa una clave única para la cuenta `propietario`, guardada en el navegador como `comicteca.clave` y en Android en SecureStorage; `EntraId` valida JWT de Entra ID en la API y usa MSAL con PKCE en web y Android, con una cuenta permitida por `oid` y, opcionalmente, clientes permitidos por `azp`. La falta de configuración o un modo desconocido impide arrancar o muestra una pantalla de configuración ausente; la autenticación no se puede desactivar.
- En la instalación diaria se sirve solo en la red doméstica: la web habla con la API por el mismo origen a través de nginx; la API expone además su puerto para el cliente Android. No hay dirección pública ni despliegue automático.
- Guarda la base SQLite en un volumen Docker, con copia fuera del repositorio y prueba de restauración en un volumen limpio. El proveedor SQL Server y su cadena de migraciones están preparados; la integración se validó en local en un contenedor SQL Server 2025 desechable, sin Azure SQL desplegado.
- Está pensada para el móvil y crece hasta tres columnas en escritorio, con tema oscuro y especificación en [`DESIGN.md`](DESIGN.md).
- Cliente Android propio en .NET MAUI, en **Parcial**: «Mi colección» paginada y filtrada en el servidor, detalle de obra con estados, Catálogo de administración, cuarentena, cabecera con menú superpuesto, Privacidad, diagnóstico y sesión local o Entra ID. Comparte el contrato con la web en `Comicteca.Client`.

## Cómo se arranca en local

Requisitos: Docker con Compose, .NET 10 SDK para desarrollo y Python 3 para los scripts de copia. La colección real no se versiona: se guarda en una carpeta ignorada por Git (por ejemplo `.datos/coleccion.csv`) con cabecera `Serie,Editorial,Numero,Edicion` y una quinta columna opcional `Leido`.

```bash
cp .env.example .env
# Rellena COMICTECA_CLAVE con una clave larga y aleatoria: openssl rand -base64 48
# Coloca el CSV real en la ruta de COMICTECA_CSV y exporta GH_PACKAGES_TOKEN con read:packages.
docker compose up -d --build
```

La web queda en `http://localhost:5077`, que reenvía `/api/` y `/health` a la API dentro de la red de Compose. La API también escucha en `http://localhost:5094` para el cliente Android en la red de casa. La base SQLite vive en el volumen `comicteca_datos`: `docker compose down` no la borra; `docker compose down -v` la elimina y el siguiente arranque vuelve a sembrar desde el CSV.

Sin `COMICTECA_CLAVE` la API no arranca en modo `Local`: no existe un modo abierto. La clave también puede pasarse por entorno en desarrollo con `Autenticacion__TokenLocal`. El modo `EntraId`, los perfiles `compose.prod.yaml` y `compose.imagen.yaml`, los valores de sesión de la web y la infraestructura Bicep están preparados pero no desplegados; los pasos están en [`docs/entra-id.md`](docs/entra-id.md) e [`infra/README.md`](infra/README.md).

### Copia y restauración

```bash
scripts/comicteca-copia                              # copia UTC 0600 en $HOME/copias/comicteca (0700)
scripts/comicteca-probar-restauracion <copia.db>     # restaura en un volumen limpio y compara huellas
scripts/comicteca-restaura <copia.db>                # reemplaza el volumen actual, con confirmación
```

La copia se detiene la API, usa la API de respaldo de SQLite, comprueba integridad y deja el archivo con permisos `0600`. La prueba de restauración usa un volumen temporal, verifica integridad, recuentos por tabla y huellas SHA-256 por tabla, y borra el volumen temporal al terminar. El protocolo completo está en [`docs/pruebas.md`](docs/pruebas.md).

## Cómo está organizado

| Carpeta | Qué hay dentro |
|---|---|
| `src/Comicteca.Domain` | Reglas: Catálogo local, asociaciones de cuenta, estados, cuarentena y auditoría |
| `src/Comicteca.Application` | DTOs y puertos del catálogo, «Mi colección», estados de cuenta, conciliación y cuarentena |
| `src/Comicteca.Infrastructure` | EF Core sobre SQLite, migraciones, carga inicial del CSV y lectores/escritores |
| `src/Comicteca.Infrastructure.SqlServer` | Migraciones y configuración de EF Core para SQL Server, preparadas y validadas en un contenedor local; sin Azure SQL desplegado |
| `src/Comicteca.Api` | API mínima con autenticación local o Entra ID por configuración, límites, controles compartidos y telemetría condicional |
| `src/Comicteca.Web` | «Mi colección», detalle de obra, Catálogo, cuarentena, diagnóstico, acceso local o MSAL y Privacidad |
| `src/Comicteca.Client` | DTOs, rutas, formato, validación y presentación compartidos por web y Android |
| `src/Comicteca.App.Core` | Cliente HTTP, sesión local o Entra ID, ViewModels y telemetría del núcleo Android |
| `src/Comicteca.App` | Cliente Android .NET MAUI: XAML, SecureStorage, MSAL, cámara y plataforma |
| `docker/` | nginx y cabeceras de seguridad de la web (local y producción preparada) |
| `infra/` | Bicep de Azure preparado, presupuesto y guía de despliegue manual; no desplegado |
| `scripts/` | Copia, restauración, comprobación de artefacto web, medición y preparación de SWA/sesión/base/TLS |
| `tests/` | Pruebas .NET, contrato, núcleo Android y e2e web (modo local y Entra ID de prueba) y Android |

## Documentación

| Documento | Qué cuenta |
|---|---|
| [`docs/adr/`](docs/adr/) | Decisiones con alternativas y consecuencias |
| [`docs/migracion-local.md`](docs/migracion-local.md) | Registro de la migración de Azure/Entra ID a Docker local; el ADR 0023 recupera parte como código preparado |
| [`docs/entra-id.md`](docs/entra-id.md) | Registro de aplicaciones, valores de sesión y prueba del modo Entra ID; sin tenant desplegado |
| [`docs/costes-observabilidad.md`](docs/costes-observabilidad.md) | Cálculo de costes de Azure Monitor preparado, sin recursos desplegados |
| [`docs/datos.md`](docs/datos.md) | De dónde salen los datos y qué puedo afirmar |
| [`docs/capacidades.md`](docs/capacidades.md) | Qué está probado y qué no |
| [`docs/pruebas.md`](docs/pruebas.md) | Cómo se prueba en local: suite, interfaz, Docker, copia y checklist |
| [`docs/android.md`](docs/android.md) | Cliente Android: configuración, compilación, firma e instalación |
| [`docs/modelo-de-amenaza.md`](docs/modelo-de-amenaza.md) | Amenazas por endpoint, controles y huecos |
| [`docs/plan.md`](docs/plan.md) | Fases, condiciones de cierre y riesgos |
| [`SECURITY.md`](SECURITY.md) | Cómo avisar de una vulnerabilidad |

## Datos

`data/coleccion.csv` es un conjunto inventado de fichas de demostración, con la misma forma que la exportación de mi colección. La colección real no está en el repositorio ni en su historial alcanzable: se monta en el contenedor con `COMICTECA_CSV` y se guarda en el volumen local. No se publican nombres ni recuentos de la colección real.

## Comprobación

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

La guía completa —arranque, prueba de interfaz en Chromium, e2e Android, Docker, cabeceras y copia/restauración— está en [`docs/pruebas.md`](docs/pruebas.md).

## Integración continua

El CI repite la compilación, el formato y las pruebas en cada push y pull request, junto con la revisión de enlaces, Gitleaks sobre el historial completo, la auditoría de dependencias NuGet, CodeQL, el escaneo de las imágenes con Trivy, la compilación de Bicep y su escaneo estático, las comprobaciones de publicación de la web y la prueba de interfaz en Chromium en dos modos: con clave local y con Entra ID contra un emisor OIDC local de prueba. No publica imágenes, sitios ni infraestructura automáticamente.

El cliente Android tiene su propio workflow, `.github/workflows/android.yml`, fuera del CI de la solución: prueba Core con cobertura, audita dependencias, genera el SBOM CycloneDX y compila el APK Release con firma efímera en CI; el binario no se publica como artefacto. La prueba e2e en emulador API 35 vive aparte en `.github/workflows/android-e2e.yml`: se lanza a mano o cada noche, levanta la API local por HTTP con una clave de prueba y no es check de PR.

Los workflows `.github/workflows/container-publish.yml` y `.github/workflows/swa.yml` son manuales (`workflow_dispatch` sobre `main` y con aprobación de los entornos `api`/`swa` que hay que configurar en GitHub). Nunca se disparan con pushes ni publican nada por sí solos. Los pasos y secretos están en [`infra/README.md`](infra/README.md).

Los controles comunes —CORS, cabeceras de seguridad, límite por IP, ProblemDetails y salud— no se copian aquí: vienen de los paquetes `LL.Security` y `LL.Hosting`, publicados en el feed de GitHub Packages del propietario y fijados por versión, nunca por rango flotante.
