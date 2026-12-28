<img src="assets/iconos/comicteca.svg" width="64" alt="Icono de Comicteca">

# Comicteca

Comicteca es mi lista de cómics. Funciona como el índice de una biblioteca: no guarda los tebeos, dice cuáles tengo, de qué editorial y en qué número. La empecé porque seguía las novedades en una web de pago y solo necesitaba una cosa de ella: saber cuándo sale el siguiente tomo de las series que leo.

> **Estado:** Parcial (2026-12-27). La aplicación vive solo en la red de casa con Docker local: API y web en un mismo `compose.yaml`, autenticación por clave local y persistencia SQLite. La colección real del propietario se carga desde un CSV montado fuera de Git y su recuento no se publica. El [ADR 0020](docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) mantiene el Catálogo local de colecciones, obras y fichas, con asociaciones de cuenta «Tengo» y «Leído» independientes, búsqueda por EAN/ISBN, administración e importación, conciliación y cuarentena; las fuentes externas se retiraron en la migración local documentada en [`docs/migracion-local.md`](docs/migracion-local.md). La notificación de novedades sigue en diseño. El cliente Android está en **Parcial**: comparte contrato con la web, guarda la clave local en SecureStorage y mantiene «Mi colección», detalle de obra, Catálogo, Privacidad, diagnóstico y cuarentena; faltan las pruebas en un móvil físico y la cámara real.

Es la aplicación principal del portfolio público: los paquetes compartidos `LL.*` llegan aquí después de estar en verde en el banco de pruebas, [`lab-api-local-azure`](https://github.com/lanuzalorenzo/lab-api-local-azure). Los controles propios, como la CSP y el perfil de cabeceras, nacen aquí y suben a la plataforma cuando se generalizan.

## Qué hace hoy

- Mantiene el Catálogo local de colecciones, obras y fichas, con alta, edición, baja, importación CSV, conciliación de una colección heredada y cuarentena de filas sin conciliar. No hay integraciones con fuentes de terceros: el catálogo es propio.
- «Mi colección» se deriva del Catálogo y de las asociaciones de la cuenta, agrupada por obra y editorial, con «Tengo» y «Leído» independientes por ficha; se permite «Leído» sin «Tengo» y vaciar las dos marcas retira la ficha de la colección.
- Busca por título o editorial y por EAN/ISBN, con lector local de códigos por cámara en Android y respaldo de entrada manual.
- Tiene una cuenta local única, `propietario`, protegida por una clave configurada fuera de Git. La web guarda la clave en el navegador y Android en SecureStorage; no hay proveedores de identidad externos ni sesiones en la API.
- Se sirve solo en la red doméstica: la web habla con la API por el mismo origen a través de nginx; la API expone además su puerto para el cliente Android. No hay dirección pública ni despliegue automático.
- Guarda la base SQLite en un volumen Docker, con copia fuera del repositorio y prueba de restauración en un volumen limpio.
- Está pensada para el móvil y crece hasta tres columnas en escritorio, con tema oscuro y especificación en [`DESIGN.md`](DESIGN.md).
- Cliente Android propio en .NET MAUI, en **Parcial**: «Mi colección» paginada y filtrada en el servidor, detalle de obra con estados, Catálogo de administración, cuarentena, cabecera con menú superpuesto, Privacidad y diagnóstico. Comparte el contrato con la web en `Comicteca.Client`.

## Cómo se arranca en local

Requisitos: Docker con Compose, .NET 10 SDK para desarrollo y Python 3 para los scripts de copia. La colección real no se versiona: se guarda en una carpeta ignorada por Git (por ejemplo `.datos/coleccion.csv`) con cabecera `Serie,Editorial,Numero,Edicion` y una quinta columna opcional `Leido`.

```bash
cp .env.example .env
# Rellena COMICTECA_CLAVE con una clave larga y aleatoria: openssl rand -base64 48
# Coloca el CSV real en la ruta de COMICTECA_CSV y exporta GH_PACKAGES_TOKEN con read:packages.
docker compose up -d --build
```

La web queda en `http://localhost:5077`, que reenvía `/api/` y `/health` a la API dentro de la red de Compose. La API también escucha en `http://localhost:5094` para el cliente Android en la red de casa. La base SQLite vive en el volumen `comicteca_datos`: `docker compose down` no la borra; `docker compose down -v` la elimina y el siguiente arranque vuelve a sembrar desde el CSV.

Sin `COMICTECA_CLAVE` la API no arranca: no existe un modo abierto. La clave también puede pasarse por entorno en desarrollo con `Autenticacion__TokenLocal`.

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
| `src/Comicteca.Infrastructure` | SQLite con EF Core, migraciones, carga inicial del CSV y lectores/escritores |
| `src/Comicteca.Api` | API mínima con autenticación local por token, límites y controles compartidos |
| `src/Comicteca.Web` | «Mi colección», detalle de obra, Catálogo, cuarentena, diagnóstico, acceso local y Privacidad |
| `src/Comicteca.Client` | DTOs, rutas, formato, validación y presentación compartidos por web y Android |
| `src/Comicteca.App.Core` | Cliente HTTP, sesión local, ViewModels y telemetría del núcleo Android |
| `src/Comicteca.App` | Cliente Android .NET MAUI: XAML, SecureStorage, cámara y plataforma |
| `docker/` | nginx y cabeceras de seguridad de la web |
| `scripts/` | Copia, restauración, comprobación de artefacto web, medición y arranque |
| `tests/` | Pruebas .NET, contrato, núcleo Android y e2e de web y Android |

## Documentación

| Documento | Qué cuenta |
|---|---|
| [`docs/adr/`](docs/adr/) | Decisiones con alternativas y consecuencias |
| [`docs/migracion-local.md`](docs/migracion-local.md) | Registro de la migración de Azure/Entra ID a Docker local y clave local |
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

El CI repite la compilación, el formato y las pruebas en cada push y pull request, junto con la revisión de enlaces, Gitleaks sobre el historial completo, la auditoría de dependencias NuGet, CodeQL, el escaneo de las imágenes con Trivy y la prueba de interfaz en Chromium. No publica imágenes, sitios ni infraestructura: las imágenes se construyen en local con `docker compose build`.

El cliente Android tiene su propio workflow, `.github/workflows/android.yml`, fuera del CI de la solución: prueba Core con cobertura, audita dependencias, genera el SBOM CycloneDX y compila el APK Release con firma efímera en CI; el binario no se publica como artefacto. La prueba e2e en emulador API 35 vive aparte en `.github/workflows/android-e2e.yml`: se lanza a mano o cada noche, levanta la API local por HTTP con una clave de prueba y no es check de PR.

Los controles comunes —CORS, cabeceras de seguridad, límite por IP, ProblemDetails y salud— no se copian aquí: vienen de los paquetes `LL.Security` y `LL.Hosting`, publicados en el feed de GitHub Packages del propietario y fijados por versión, nunca por rango flotante.
