# Entra ID: registro y valores de la sesión

> **Estado:** Runbook preparado (2026-12-28). Documentado y **no ejecutado en un
> tenant real tras el borrado de recursos del 28 de diciembre de 2026**; sin
> despliegue ni tenant validado. La instalación diaria usa el modo `Local` con
> clave local. Este runbook sirve para crear o rehacer el registro de Entra ID
> si se decide desplegar o probar con un tenant real; los pasos de portal se
> ejecutaron en un tenant hoy inexistente para este proyecto y no se han
> repetido tras borrar los recursos de Azure. La prueba automatizada del modo
> Entra ID es el e2e con emisor OIDC local.

La API y la web pueden trabajar con Entra ID. Ninguna guarda los valores del
directorio en Git: la API los lee de configuración y la web de un `appsettings`
local o de los valores que se escriben al publicar
([ADR 0007](adr/0007-valores-de-sesion-en-el-despliegue.md) y
[ADR 0023](adr/0023-autenticacion-doble-modo-y-azure-preparado.md)).

## 1. Qué hace falta

| Pieza | Para qué |
|---|---|
| Registro de la **API** | Da una audiencia y un permiso con los que se pide el token |
| Registro de la **web** | Cliente público: pide el token en nombre del usuario con PKCE |
| Registro del **cliente Android** | Cliente público distinto, con su URI de retorno `msal<client-id>://auth` |
| Cuenta permitida | El `oid` de la única cuenta que puede entrar |

La web y Android son clientes **públicos**: usan PKCE y **no llevan secreto**.
Un secreto en WebAssembly o en un APK no se puede guardar, así que no se crea ni
se configura.

## 2. Registro de la API

1. En <https://portal.azure.com> → **Microsoft Entra ID** → **App
   registrations** → **New registration**.
2. Nombre `Comicteca API`; cuentas *solo de este directorio*; sin URI de
   redirección.
3. **Expose an API** → *Application ID URI* `api://comicteca-api`.
4. Crea un scope `acceso` con consentimiento de administrador. Queda como
   `api://comicteca-api/acceso`.
5. En **Manifest**, comprueba `accessTokenAcceptedVersion` en `2`. El cliente
   pide scopes de la versión 2 y, si el recurso sigue en la 1, el `aud` del
   token no coincide con la audiencia configurada y la API responde 401.

## 3. Registro de la web

1. **New registration**: nombre `Comicteca Web`, cuentas *solo de este
   directorio*.
2. **Authentication** → **Add a platform** → **Single-page application** → dos
   URI de redirección: `http://localhost:5077/authentication/login-callback` y
   `http://localhost:5077/authentication/logout-callback`. El origen solo no
   basta: MSAL vuelve a esas rutas. Tienen que coincidir carácter a carácter,
   sin barra final. Si cambias el puerto de la web, cambia los dos valores.
   Para el perfil `compose.prod.yaml`, que sirve `https://comicteca.localhost:5443`,
   registra también las mismas dos rutas en ese origen. En Static Web Apps, el
   host real necesita sus dos rutas `/authentication/login-callback` y
   `/authentication/logout-callback`.
3. **API permissions** → **Add a permission** → **My APIs** → `Comicteca API`
   → permiso delegado `acceso` → **Grant admin consent**.
4. No crees **Certificates & secrets**.

## 4. Registro del cliente Android

1. **New registration**: nombre `Comicteca Android`, cuentas *solo de este
   directorio*.
2. **Authentication** → **Add a platform** → **Android** → URI de redirección
   `msal<client-id-del-cliente-android>://auth`. El esquema lleva el client ID:
   debe coincidir con `AndroidClientId` de `src/Comicteca.App/Android.props` y
   con `Autenticacion:ClientId` de `appsettings.Local.json`; los dos están
   ignorados por Git.
3. **API permissions** → **Add a permission** → **My APIs** → `Comicteca API`
   → permiso delegado `acceso` → **Grant admin consent**.
4. No crees **Certificates & secrets**.

Valores locales del cliente Android, nunca versionados:

| Clave | Valor |
|---|---|
| `Autenticacion:Modo` | `EntraId` |
| `Autenticacion:Authority` | `https://login.microsoftonline.com/<tenant-id>/v2.0` |
| `Autenticacion:ClientId` | client ID de `Comicteca Android` |
| `Autenticacion:ApiScope` | `api://comicteca-api/acceso` |
| `Api:BaseUrl` | URL https de la API |

El procedimiento de compilación, firma e instalación está en
[`android.md`](android.md).

## 5. Valores y dónde se escriben

Ningún valor va al repositorio. El modo se elige con `Autenticacion:Modo`:
`Local` (por defecto) o `EntraId`. Un valor desconocido o la falta de una clave
del modo elegido detiene el arranque.

**API** (`Autenticacion`), por variable de entorno o configuración del host:

| Clave | Valor |
|---|---|
| `Autenticacion__Modo` | `EntraId` |
| `Autenticacion__Authority` | `https://login.microsoftonline.com/<tenant-id>/v2.0` |
| `Autenticacion__Audience` | client ID de Comicteca API (no la URI `api://`, que da 401) |
| `Autenticacion__CuentaPermitida` | `oid` de la cuenta permitida |
| `Autenticacion__ClientesPermitidos__0` | client ID de **Comicteca Web** (opcional pero recomendado) |
| `Autenticacion__ClientesPermitidos__1` | client ID de **Comicteca Android** (opcional pero recomendado) |

`ClientesPermitidos` es una lista de client IDs comparada con la claim `azp`. Si
no se configura, la puerta sigue cerrada por `oid`; si se configura vacía o con
un formato incorrecto, el arranque falla. La clave antigua
`Autenticacion:ClientePermitido` se rechaza: hay que usar la lista.

**Web** (`Autenticacion` en `appsettings.json` o en el archivo de configuración
local, nunca versionado):

| Clave | Valor |
|---|---|
| `Autenticacion:Modo` | `EntraId` |
| `Autenticacion:Authority` | `https://login.microsoftonline.com/<tenant-id>/v2.0` (HTTPS absoluta) |
| `Autenticacion:ClientId` | client ID de `Comicteca Web` |
| `Autenticacion:ApiScope` | `api://comicteca-api/acceso` |
| `Autenticacion:AuthoritiesConocidas` | vacío con el tenant real; solo direcciones locales para la prueba de interfaz |

Al publicar la web, los tres valores se pasan como `Autenticacion__Authority`,
`Autenticacion__ClientId` y `Autenticacion__ApiScope`. Sin ellos el publish
escribe `{ }`; con `-p:ExigirSesion=true` falla. Los workflows de Azure no
dependen de este documento para ejecutarse: su disparo es manual y exige
aprobación del entorno.

## 6. Cómo se prueba en el CI sin tenant

El trabajo `web-e2e-entra` y `tests/e2e/start.sh` con
`COMICTECA_AUTH_MODE=EntraId` levantan `tests/e2e/idp-prueba.js` sobre HTTPS con
un certificado efímero, emiten tokens con `oid` y `azp` de prueba y configuran
la API y la web igual que con un tenant real, salvo el emisor local. La prueba
`tests/e2e/prueba-entra.js` recorre inicio de sesión, token en el almacenamiento
de sesión, diagnóstico, recarga, cierre, pantalla de configuración ausente y
error de arranque. No sustituye una prueba contra Entra ID real.

## 7. Comprobar un registro real cuando exista

Con una sesión de Azure CLI en un contenedor desechable —sin instalar nada en el
equipo ni guardar credenciales en el repositorio— se puede consultar el registro,
solo lectura:

```bash
docker run --rm -v azcli:/root/.azure mcr.microsoft.com/azure-cli:2.92.0 \
  az login --use-device-code
```

```bash
docker run --rm -v azcli:/root/.azure mcr.microsoft.com/azure-cli:2.92.0 \
  az ad app list --display-name "Comicteca API" \
  --query "[].{appId:appId,uris:identifierUris,ver:api.requestedAccessTokenVersion,scopes:api.oauth2PermissionScopes[].{value:value,id:id}}" -o json
```

Esperado: `api://comicteca-api`, versión `2` y un scope `acceso`. Del token de
la API —sin copiarlo a ningún sitio— se comprueban `aud`, `scp`, `ver`, `oid` y
`azp`; `aud` tiene que ser el **client ID** de la API, no su Application ID URI,
y `azp` uno de `ClientesPermitidos`. Al terminar, `az logout` y borrar el volumen
`azcli`.

## 8. Qué queda pendiente si se despliega

- Crear o rehacer los registros y fijar las URI reales.
- Declarar «Authorized client applications» en `Comicteca API` si se usa la lista
  de clientes.
- Repetir el login real con la cuenta permitida y comprobar 401 sin token, 403
  con otra cuenta y 403 con otro cliente.
- Probar el flujo real de cierre de sesión y la caducidad del token.
