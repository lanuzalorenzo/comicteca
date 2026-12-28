# 0023 — Autenticación de doble modo y Azure preparado, sin desplegar

**Fecha:** 28 de diciembre de 2026
**Estado:** Aceptada (implementada y probada en local; Azure preparado y sin desplegar)

## De qué iba

El [ADR 0022](0022-migracion-a-docker-local.md) retiró Entra ID, SQL Server, la
telemetría de nube, la infraestructura de Azure y los workflows de publicación
para dejar Comicteca como instalación doméstica con clave local. La decisión
cumplió su objetivo, pero dejó el repositorio sin las piezas de identidad y nube
que interesan en el portfolio. El propietario pidió recuperarlas sin romper la
pila local ni desplegar nada en Azure: los recursos de la fase 2 se borraron el
28 de diciembre de 2026 y siguen sin existir.

La regla que guía este cambio es que **la aplicación funciona igual de bien en
casa** y que **lo que se recupera es código preparado, no un despliegue**.

## Qué se decidió

1. **Dos modos por configuración, sin apagar la autenticación.**
   `Autenticacion:Modo` acepta `Local` o `EntraId`; sin valor o vacío se usa
   `Local`. Un valor desconocido detiene el arranque. Si falta la configuración
   del modo elegido, la API no arranca, la web muestra una pantalla que nombra
   las claves que faltan y Android muestra su pantalla de configuración ausente.
   No hay interruptor para dejar el acceso abierto.

2. **API.**
   - En `Local`, `Autenticacion:TokenLocal` sigue siendo obligatorio, se compara
     el SHA-256 en tiempo constante y la identidad es la cuenta fija
     `propietario`.
   - En `EntraId`, la API valida JWT con `AddHardenedJwtBearer`, exige
     `Autenticacion:Authority`, `Autenticacion:Audience` y
     `Autenticacion:CuentaPermitida` (claim `oid`) y, si existe
     `Autenticacion:ClientesPermitidos` como lista, exige que `azp` sea uno de
     sus clientes. La clave antigua `Autenticacion:ClientePermitido` se rechaza
     para no dejar una comprobación a medias. La escritura usa como cuenta el
     `oid` permitido.

3. **Web.**
   - Un `ISesionWeb` común separa `SesionLocal` y `SesionEntra`; las rutas de
     acceso y de MSAL solo se montan en su modo.
   - En `Local`, `/acceso` pide la clave y se guarda en `localStorage` como
     `comicteca.clave`.
   - En `EntraId`, la web usa MSAL con PKCE, inicia y cierra sesión con las
     rutas estándar de `Microsoft.Authentication.WebAssembly.Msal`, guarda el
     token en el almacenamiento de sesión del navegador y llama a la API con
     `Authorization: Bearer`. `Authority` debe ser una URL HTTPS absoluta. La
     lista `AuthoritiesConocidas` solo admite direcciones locales y existe para
     la prueba de interfaz con emisor propio. La pantalla de diagnóstico muestra
     la cuenta y la caducidad sin enseñar el token. Sin los tres valores de la
     sesión, la web monta la pantalla que dice qué falta.
   - Los valores de sesión de la web publicada se escriben al publicar desde
     `Autenticacion__Authority`, `__ClientId` y `__ApiScope`
     ([ADR 0007](0007-valores-de-sesion-en-el-despliegue.md)); no se versionan.

4. **Android.**
   - `ConfiguracionApp` valida `Autenticacion:Modo` y las claves de cada modo.
     En `EntraId` exige `Authority` HTTPS, `ClientId` GUID, `ApiScope` sin
     espacios y `Api:BaseUrl` HTTPS salvo loopback o `10.0.2.2`. Desactivar la
     validación de autoridad solo se admite en loopback.
   - `ServicioSesion` conserva el flujo local y añade un flujo MSAL de cliente
     público con `SecureStorage`: token, cuenta y caducidad, renovación con
     margen y limpieza de claves del modo anterior al cambiar. Cerrar sesión
     borra el almacén aunque falle el cierre de MSAL.
   - La app registra MSAL solo en modo Entra y, si la configuración es inválida,
     muestra la pantalla de configuración ausente. Los valores reales viven en
     `Android.props` y `appsettings.Local.json`, ignorados por Git; el
     repositorio solo publica marcadores.

5. **Persistencia y telemetría.**
   `Datos:Proveedor` acepta `Sqlite` (por defecto) o `SqlServer`. SQL Server
   exige `ConnectionStrings:Comicteca` y una cadena separada y obligatoria
   `ConnectionStrings:ComictecaMigraciones`; las migraciones viven en
   `Comicteca.Infrastructure.SqlServer` y se aplican con la identidad de
   migraciones. La cadena debe llevar contraseña o `Authentication=Active
   Directory Default` / `Active Directory Managed Identity`
   ([ADR 0009](0009-dos-identidades-en-la-base.md) y
   [ADR 0010](0010-quien-llama-y-con-que.md)). La API exporta a Azure Monitor
   solo si hay `APPLICATIONINSIGHTS_CONNECTION_STRING` o
   `ApplicationInsights:ConnectionString`; sin ella conserva trazas y métricas
   locales de OpenTelemetry. No se restauran las fuentes externas ni la
   procedencia: el Catálogo sigue siendo propio
   ([ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md)).

6. **Azure preparado y nunca automático.**
   - `infra/` recupera Bicep con Static Web Apps, Container Apps, Azure SQL con
     base gratuita, Log Analytics/Application Insights, identidades gestionadas,
     alertas y presupuesto. Los recursos declaran `Autenticacion__Modo = EntraId`
     y, si se informa, la lista de clientes permitidos.
   - Los workflows `container-publish.yml` y `swa.yml` se quedaron como código
     de portfolio: ya no se disparan con un push a `main`. Solo se ejecutan con
     `workflow_dispatch` sobre `main`, comprueban sus variables antes de actuar,
     usan permisos mínimos y entornos de GitHub con revisión obligatoria
     (`api` y `swa`). La publicación de imágenes exige digest firmado
     ([ADR 0012](0012-publicacion-de-imagenes.md)).
   - El CI compila y escanea la infraestructura, pero no tiene credenciales de
     Azure ni despliega nada. La pila local `compose.yaml` sigue siendo el modo
     diario; `compose.prod.yaml` y `compose.imagen.yaml` son perfiles de ensayo
     que también declaran `EntraId` y no se levantan por defecto.

7. **Documentación fiel al estado.** Los recursos de Azure se borraron el 28 de
   diciembre de 2026. Todo lo relativo a Azure se describe como **preparado, no
   desplegado**, con lo que está probado en local o en el CI y lo que no. No se
   describe ningún despliegue nuevo ni validación contra un tenant real.

## Qué otras opciones había

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Volver a Entra ID como único modo | Un solo camino que mantener | Rompe la instalación doméstica que funciona sin tenant ni factura y depende de Azure para arrancar |
| Dejar solo clave local | Menos código | Pierde la parte de identidad y nube que el propietario quiere enseñar en el portfolio |
| Dos ramas o dos repositorios | Cada uno limpio | Duplica modelo, contrato y pruebas; el propietario quiere una sola línea con modos explícitos |
| Desplegar Azure para «validarlo» | Evidencia real | Los recursos se borraron por decisión del propietario y desplegar exige autorización explícita; se queda preparado |
| Recuperar también fuentes externas | Más código antiguo | El Catálogo propio es una decisión vigente (ADR 0020) y el propietario pidió no restaurarlas |

## Qué gano y qué pierdo

- **Gano** una aplicación doméstica que sigue arrancando con un comando y clave
  local, y al mismo tiempo conserva el camino Entra ID/OIDC, MSAL web y Android,
  SQL Server, Bicep, publicación firmada y workflows manuales revisables.
- **Gano** pruebas de los dos modos: unitarias y de contrato en la API, núcleo
  Android, y dos e2e web en el CI (clave local y Entra ID con emisor OIDC de
  prueba HTTPS).
- **Pierdo** la simplicidad de mantener un solo modo: cada cambio de sesión hay
  que hacerlo en API, web, Android y sus pruebas, y el CI ejecuta dos e2e.
- **Asumo** que el modo `EntraId` no está validado contra un tenant real ni
  Azure está desplegado. Las pruebas usan un emisor local de prueba y el CI
  valida la infraestructura estáticamente. Cualquier despliegue futuro exige
  autorización explícita, revisión del entorno y repetir las pruebas contra el
  tenant.

## Relación con los ADR anteriores

- **Sustituye en parte al [ADR 0022](0022-migracion-a-docker-local.md):** los
  puntos 2 y 4 (clave local como única autenticación y SQLite como única
  persistencia) y el punto 5 (sin workflows de Azure ni `infra/`) quedan
  reemplazados por este ADR. Siguen vigentes la pila local como modo diario, el
  Catálogo propio, la retirada de fuentes externas, los datos y copias, y los
  recursos de Azure borrados el 28 de diciembre de 2026.
- **Sustituye en parte al [ADR 0003](0003-hospedaje-de-la-api.md):** la pila
  local sigue siendo la decisión de uso diario; Azure queda como destino
  preparado y no desplegado.
- **Revisa el [ADR 0006](0006-autenticacion-siempre.md):** la autenticación
  sigue sin poder desactivarse, pero el modo local ya no es el único.
- **Desarrolla el [ADR 0007](0007-valores-de-sesion-en-el-despliegue.md):**
  los valores de sesión se generan al publicar, ahora con `Modo: EntraId`.

## Cómo se comprueba

- `AutenticacionTests` y `AutenticacionEntraIdTests`: ambos modos, arranque
  fallido sin configuración, rechazo de modo desconocido, `oid` y `azp`,
  audiencia/emisor/firma inválidos, compatibilidad con la clave local y
  `ClientePermitido` rechazado.
- `ProveedorTests`: SQLite/SQL Server, cadenas y migraciones de ambos
  proveedores sin cambios pendientes.
- `tests/Comicteca.App.Tests`: configuración y flujos de sesión local y MSAL.
- `tests/e2e/start.sh` + `prueba-web.js`/`prueba-entra.js`: recorrido de los dos
  modos en Chromium a 375 px y en los cinco anchos, con emisor OIDC de prueba
  sobre HTTPS en Entra ID.
- CI: compilación Bicep, `comprobar-nombres-iac.py`, `preparar-swa.py`,
  `comprobar-web-publicada.sh`, humo y rendimiento, y los dos trabajos de
  interfaz.
