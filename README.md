<img src="assets/iconos/comicteca.svg" width="64" alt="Icono de Comicteca">

# Comicteca

Comicteca es mi lista de cómics. Funciona como el índice de una biblioteca: no guarda los tebeos, dice cuáles tengo, de qué editorial y en qué número. La empecé porque seguía las novedades en una web de pago y solo necesitaba una cosa de ella: saber cuándo sale el siguiente tomo de las series que leo.

> **Estado:** Parcial (2026-12-27). La carga y el listado funcionan en local con el conjunto de demostración y en la dirección publicada con la colección real del propietario, cuyo recuento no se publica. El modelo vigente, consolidado en el [ADR 0020](docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md), es un Catálogo local como caché o proyección de fuentes externas con asociaciones de cuenta, «Tengo» y «Leído» independientes, procedencia, adaptadores genéricos, sincronización transaccional, conflictos, mapeos y correcciones locales; la pasada local del 27 de diciembre de 2026 cerró con 458 pruebas .NET (387 de la API y el dominio y 71 del contrato compartido) y 245 del núcleo Android en verde, mientras que las 184 comprobaciones e2e web se repitieron en verde el 27 de diciembre de 2026 tras añadir la UI de fuentes y conflictos y las 25 comprobaciones de privacidad se ejecutaron en verde el 27 de diciembre de 2026. Las fuentes concretas no se versionan: viven en configuración local ignorada, variables o secretos. Las migraciones y la recuperación de la colección real se verificaron en Azure SQL el 27 de diciembre de 2026 con una restauración previa comprobada; queda pendiente conciliar la colección real, probar fuentes reales configuradas fuera del repositorio y probar clientes y cámara reales. La web está publicada en Static Web Apps y medida (19 comprobaciones); la API responde sana y la base está migrada, con la copia automática restaurada y comprobada el 29 de noviembre de 2026. La sesión con Entra ID quedó probada contra el tenant real el 29 de noviembre de 2026 en el flujo anterior (alta de serie y de tomo con 201 y bajas con 204 desde la web publicada); el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales atribuidos a la verificación de la copia. Los avisos de novedades, en diseño. El cliente Android está en **Parcial**: Core y tests pasan en Linux (245 pruebas); el APK del modelo nuevo se compiló y la e2e Android cerró 84 comprobaciones en verde en el emulador API 35 el 27 de diciembre de 2026; faltan el login con la cuenta real, la prueba en un móvil físico y la captura visual por `FLAG_SECURE`; el binario no se distribuye desde el repositorio.

Es la aplicación principal del portfolio público: los paquetes compartidos `LL.*` llegan aquí después de estar en verde en el banco de pruebas, [`lab-api-local-azure`](https://github.com/lanuzalorenzo/lab-api-local-azure). Los controles propios, como la CSP y el perfil HTTPS, nacen aquí y suben a la plataforma cuando se generalizan.

## Qué hace hoy

- Mantiene el Catálogo local de colecciones, obras y fichas —en el modelo vigente, caché o proyección de fuentes externas—: sincronización manual por alias con adaptadores genéricos por formato, procedencia visible, revisión de conflictos, mapeos y correcciones locales, además de carga inicial desde un CSV de demostración y administración por pantalla o API con alta, edición, baja e importación como apoyo. Las fuentes concretas, URL, selectores y credenciales viven en configuración local ignorada y nunca se versionan.
- Muestra las fuentes configuradas y sus ejecuciones, los conflictos pendientes o resueltos y la procedencia de cada ficha, con equivalencia entre web y Android.
- «Mi colección» se deriva del catálogo y de las asociaciones de la cuenta, agrupada por obra y editorial, con «Tengo» y «Leído» independientes por ficha; se permite «Leído» sin «Tengo» y vaciar las dos marcas retira la ficha de la colección.
- Busca por título o editorial y por EAN/ISBN, con lector local de códigos por cámara.
- Está pensada para el móvil y crece hasta tres columnas en escritorio, con tema oscuro y especificación en [`DESIGN.md`](DESIGN.md); la e2e corre a 375 px y la medición en Chromium cubre de 320 a 1440 px, con 30 combinaciones base, 8 estados vacíos o de sesión (40 medidas), 4 estados de interacción (20 medidas), panel de filtros en carga fresca, medida de líneas, zoom al 200 %, recorrido de teclado y contraste sobre píxel (56 pares, 0 fallos).
- Cliente Android propio en .NET MAUI, en **Parcial**: sesión con Entra ID y SecureStorage, «Mi colección» paginada y filtrada en el servidor, detalle de obra con estados, catálogo de administración, cuarentena, cabecera con menú superpuesto —sin pie—, Privacidad, diagnóstico y telemetría. Comparte el contrato con la web en `Comicteca.Client`. Se prueba en Linux y en el emulador API 35 (245 pruebas del núcleo y 84 comprobaciones e2e el 27 de diciembre de 2026); faltan el login con la cuenta real, la prueba en un móvil físico y la cámara real.
- CORS, cabeceras de seguridad, límite por IP, ProblemDetails y salud vienen de los paquetes compartidos `LL.Security` y `LL.Hosting`.
- La CSP y `Permissions-Policy` son propias: dependen de Blazor, de MSAL y del origen de la API. La de la API se compone con `LL.Security` 0.3.0 y las de la web viven en `docker/cabeceras.conf` (ensayo), `docker/cabeceras.prod.conf` (perfil HTTPS) y `src/Comicteca.Web/wwwroot/staticwebapp.config.json` (Static Web Apps).

## Cómo se arranca

```bash
# Sin los tres valores del registro —entra-id.md— la API no arranca.
export Autenticacion__Authority="https://login.microsoftonline.com/<tenant>/v2.0"
export Autenticacion__Audience="<client-id-de-la-api>"
export Autenticacion__CuentaPermitida="<object id>"
dotnet run --project src/Comicteca.Api   # http://localhost:5094
dotnet run --project src/Comicteca.Web   # http://localhost:5077
```

La primera vez, la API aplica las migraciones, crea la base y carga el CSV. La web toma la dirección de la API de `src/Comicteca.Web/wwwroot/appsettings.json` y la sesión de un `appsettings.Development.json` que Git ignora. La autenticación no se apaga en ningún entorno: sin valores, la API no arranca y la web muestra qué falta, en vez de arrancar abierta.

### Con Docker

Desde un clon limpio hacen falta seis valores: los tres de la API, los dos de sesión de la web y un token de solo lectura del feed de GitHub Packages. Van en `.env`, que Git ignora. Se copia el ejemplo, se rellena una vez y no se sube:

```bash
cp .env.example .env
scripts/comicteca-sesion && docker compose up -d --build
```

La web queda en `http://localhost:5077` y la API en `http://localhost:5094`, con la base en el volumen `comicteca_datos`: `docker compose down` no la borra. Para empezar de cero, `docker compose down -v`. El token debe tener `read:packages` para leer los paquetes `LL.*` del feed de GitHub Packages y se pasa al `Dockerfile` como secreto de BuildKit.

## Cómo está organizado

| Carpeta | Qué hay dentro |
|---|---|
| `src/Comicteca.Domain` | Las reglas: Catálogo local, asociaciones de cuenta, estados, procedencia externa y auditoría |
| `src/Comicteca.Application` | DTOs y puertos del catálogo, «Mi colección», estados de cuenta, fuentes y procedencia, conciliación y cuarentena |
| `src/Comicteca.Infrastructure` | La base de datos, la carga inicial del CSV de demostración, los adaptadores de fuentes y la sincronización |
| `src/Comicteca.Infrastructure.SqlServer` | Las migraciones de Azure SQL |
| `src/Comicteca.Api` | La puerta por la que pregunta la web, con las rutas de fuentes y procedencia |
| `src/Comicteca.Web` | «Mi colección», detalle de obra, catálogo con fuentes y conflictos, cuarentena e inicio de sesión |
| `src/Comicteca.Client` | DTOs, rutas, formato, validación y presentación del catálogo, «Mi colección» y fuentes compartidos por la web y el Android; el filtrado y el corte los hace la API |
| `infra/` | La infraestructura de la fase 2 en Bicep, desplegada en `rg-comicteca-dev` el 2026-11-28 |
| `tests/` | Las pruebas |

## Documentación

| Documento | Qué cuenta |
|---|---|
| [`docs/adr/`](docs/adr/) | Por qué tomé cada decisión y qué alternativas había |
| [`docs/datos.md`](docs/datos.md) | De dónde salen los datos y qué puedo afirmar |
| [`docs/capacidades.md`](docs/capacidades.md) | Qué está probado y qué no |
| [`docs/pruebas.md`](docs/pruebas.md) | Cómo se prueba en local: suite, interfaz, contenedores y checklist manual |
| [`docs/entra-id.md`](docs/entra-id.md) | Registro de aplicación en Entra ID y dónde se escriben sus valores |
| [`docs/android.md`](docs/android.md) | Cliente Android: configuración, compilación, firma e instalación |
| [`docs/plan.md`](docs/plan.md) | Los pasos que faltan |
| [`SECURITY.md`](SECURITY.md) | Cómo avisar de una vulnerabilidad |

## Datos

`data/coleccion.csv` es un conjunto inventado de fichas de demostración, con la misma forma que la exportación de mi colección. Está ahí como conjunto de demostración; la colección real se carga con `Datos__RutaCsv` y, desde el 2026-11-28, está en la instancia de Azure. No está en la copia actual ni en el historial alcanzable, y su recuento no se publica.

## Comprobación

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

La guía completa —arranque, prueba de interfaz en Chromium a 375 px, ensayo con Docker y checklist manual— está en [`docs/pruebas.md`](docs/pruebas.md).

## Integración continua

El CI repite esa comprobación en cada push y en cada pull request, junto con la revisión de enlaces y anclas de la documentación, el escaneo de secretos del historial completo, el análisis estático con CodeQL, la compilación y el escaneo de la infraestructura Bicep, la auditoría de dependencias NuGet, el escaneo de las imágenes de la API y la web con Trivy y la prueba de interfaz en Chromium a 375 px. En `main` publica además las imágenes de la API y la web en GHCR con su SBOM CycloneDX, su firma y su atestación, verificadas en el mismo run; en una pull request solo construye, sin publicar. Los escaneos publican su SARIF en el análisis de código del repositorio.

El cliente Android tiene su propio workflow, `.github/workflows/android.yml`, fuera del CI de la solución: prueba Core con cobertura, audita dependencias, genera el SBOM CycloneDX y compila el APK Release. En una pull request usa una clave efímera, verifica que el APK existe y lo descarta; en `main` lo firma con la clave del propietario y lo publica en la release del canal privado ([`docs/android.md`](docs/android.md)). La prueba e2e en emulador API 35 vive aparte en `.github/workflows/android-e2e.yml`: se lanza a mano o cada noche y no es check de PR. El APK **no se sube como artefacto del run**: un artefacto de un repositorio público lo descarga cualquiera. La cobertura y el SBOM sí se publican. La mayor parte del trabajo lo hacen las acciones de [`lanuzalorenzo/core`](https://github.com/lanuzalorenzo/core): compilar y probar, revisar enlaces, escanear secretos, analizar el código, escanear las imágenes y arrancar la pila para la prueba de navegador.

Los controles comunes —CORS, cabeceras de seguridad, límite por IP, ProblemDetails y salud— no se copian aquí: vienen de los paquetes `LL.Security` y `LL.Hosting`, publicados en el feed de GitHub Packages del propietario y fijados por versión, nunca por rango flotante.
