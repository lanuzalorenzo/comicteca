# 0007 — De dónde salen los valores de sesión en la web publicada

**Fecha:** 14 de noviembre de 2026
**Actualizado:** 28 de diciembre de 2026
**Estado:** Aceptada (opción 1, generarlos al publicar; sin despliegue autorizado)

## De qué iba

La web en modo Entra ID no monta la sesión sin `Authority`, `ClientId` y
`ApiScope`. En desarrollo eso se resuelve con un `appsettings.Development.json`
que Git ignora, porque WebAssembly no lee variables de entorno. En una web
publicada ese archivo no existe: el navegador pide `appsettings.json` y
`appsettings.Production.json`. Falta decidir de dónde reciben los valores.

La API no tiene este problema: lee variables de entorno y falla al arrancar si
faltan las de su modo de autenticación. Desde el [ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md)
la web y la API comparten la misma configuración: `Autenticacion:Modo` elige
`Local` o `EntraId`, y sin valor se usa `Local`.

## Qué opciones hay

| Opción | Cómo funciona | Lo bueno | Lo que cuesta |
|---|---|---|---|
| **Generarlos al publicar** | El publish escribe `wwwroot/appsettings.Production.json` desde variables del entorno | El repositorio y la imagen no guardan nada; cambiarlos no exige tocar código; vale para Static Web Apps y para contenedores | Hay que mantener el publish y sus variables; el valor queda en el artefacto |
| **Hornearlos en la imagen** | El `Dockerfile` recibe los valores como argumento y los copia | Una sola pieza, nada que montar | Cada cambio de tenant pide reconstruir; el valor queda en una capa de la imagen |
| **Montarlos como volumen** | El contenedor sirve un archivo del host | La imagen queda limpia | Solo vale para contenedores; Static Web Apps no monta nada |

## Qué se decidió

Opción 1: **generarlos al publicar**. Deja el repositorio y la imagen sin valores
y sirve tanto para Static Web Apps como para contenedores.

Los tres valores —emisor, identificador de cliente y ámbito— son públicos por
naturaleza: viajan en la URL de cualquier inicio de sesión y en el navegador de
quien use la aplicación. No son secretos, pero identifican el tenant, así que no
se versionan. Los secretos reales no entran aquí: la clave local vive en `.env`
o en el almacén del entorno, y en Azure las credenciales de la base usan
identidad gestionada ([ADR 0010](0010-quien-llama-y-con-que.md)).

## Cómo queda implementado

La generación vive en `src/Comicteca.Web/Comicteca.Web.csproj`:

```bash
Autenticacion__Authority=… Autenticacion__ClientId=… Autenticacion__ApiScope=… \
  dotnet publish src/Comicteca.Web -c Release -o /tmp/comicteca-publicada
```

- **Siempre existe el archivo.** Sin valores se escribe `{ }` vacío. El
  manifiesto del runtime se calcula al evaluar el proyecto, así que un archivo
  que aparezca después no se carga nunca: es lo que permite que la prueba de
  interfaz lo intercepte cuando no hay valores y que la web arranque en modo
  local o muestre la pantalla de configuración ausente si pide Entra ID.
- **Con valores** se escribe `Autenticacion:Modo = EntraId` y los tres campos.
  El publish falla si llega solo parte de los valores, nombrando el que falta,
  o si un valor lleva comilla, barra o punto y coma, que romperían el JSON.
- **`ExigirSesion=true`** detiene el publish si no hay valores. Los workflows de
  Azure lo usan para no publicar una web sin sesión; el CI prueba también que
  falla con el mensaje esperado.
- **Publication compilada.** El target se ejecuta antes de compilar; publicar
  con `--no-build` reutiliza lo último compilado y no genera ni revisa nada.
- **Un archivo sobrante no entra.** El target reescribe el contenido en cada
  compilación y `.dockerignore` deja fuera el archivo local.
- **`appsettings.Development.json` no se publica.** Queda excluido del
  artefacto para que una imagen construida en local no meta valores del tenant.

`scripts/comprobar-web-publicada.sh` revisa el artefacto: solo permite claves
públicas (`ApiBaseUrl`, `Modo`, `Autenticacion`, `Authority`, `ClientId`,
`ApiScope`), prohíbe nombres que suenen a credencial, exige los tres valores y
`Modo: EntraId` con `--exigir-sesion`, y rechaza llaves privadas y
`appsettings.Development.json`. El CI lo ejecuta sobre publicaciones vacía y
con valores.

## El camino del contenedor

La imagen de la web no lleva valores. En el perfil de producción local,
`scripts/comicteca-sesion` escribe `.sesion/appsettings.Production.json` —ignorado
por Git, con validación y escapado de JSON y `Modo: EntraId`— y Compose lo monta
en `/usr/share/nginx/html/appsettings.Production.json`. Si el archivo falta,
`docker compose` se detiene nombrando la ruta. La imagen local ordinaria
(`compose.yaml`) arranca en modo local con la clave de entorno.

`ApiBaseUrl` sigue siendo una decisión de cada instalación: la web publicada
recibe la API por el mismo origen o por la configuración de la pila. El
preparador de Static Web Apps (`scripts/preparar-swa.py`) inyecta el origen de
la API y los hashes de la CSP en el artefacto antes de desplegar y se comprueba
en el CI sin desplegar.

## Qué no cambia

- La API lee sus valores del entorno y falla si faltan los de su modo.
- El repositorio no guarda valores del tenant.
- La web no referencia capas del servidor y MSAL sigue siendo cliente público
  con PKCE.
- No hay despliegue automático: los workflows que usan estos valores se lanzan
  a mano sobre `main` y exigen revisión.
