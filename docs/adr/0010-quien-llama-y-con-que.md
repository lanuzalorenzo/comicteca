# 0010 — Quién llama y con qué: la identidad del servicio y la del usuario

**Fecha:** 18 de noviembre de 2026
**Actualizado:** 28 de diciembre de 2026
**Estado:** Aceptada (preparada para Azure; sin recursos desplegados)

## De qué iba

Al cerrar el mínimo privilegio de la base ([ADR 0009](0009-dos-identidades-en-la-base.md))
quedó un hueco: las dos cadenas de SQL Server llevan usuario y contraseña, y en
Azure eso es un secreto más que rotar, guardar y filtrar. La regla de
despliegue es la contraria: **la configuración de despliegue no contiene
contraseñas**. Al resolverlo aparecieron dos preguntas:

- Si el front y el back son dos aplicaciones, ¿la web se autentica como
  aplicación o solo pasa el token de la persona?
- ¿Vale la identidad gestionada para todo, o solo para lo que corre en Azure?

La confusión de fondo era una: **la identidad del servicio y la del usuario no
son lo mismo y no se sustituyen**.

## Qué se decidió

1. **La credencial de un servicio de Azure es su identidad.** Contra Azure SQL,
   Blob, Files o Key Vault, el servicio se autentica con su identidad gestionada
   y un rol de RBAC sobre el recurso. No hay usuario, contraseña ni secreto que
   rotar.
2. **Una sola forma de escribir la cadena, dos orígenes de credencial.** La
   cadena de SQL Server declara `Authentication=Active Directory Default` o
   `Active Directory Managed Identity`. En Azure, `DefaultAzureCredential` toma
   la identidad gestionada del recurso; en local, la sesión de `az login` de
   quien ejecuta. El mismo camino sirve para el ensayo y el despliegue.
3. **El navegador no tiene identidad gestionada.** La web es un cliente público:
   llama a la API con el token del usuario. Usar una credencial de aplicación
   para el front convertiría a la API en «la aplicación» y perdería a la
   persona.
4. **Las dos identidades viajan en el mismo token.** El token delegado lleva
   `oid` (quién es la persona) y `azp` (qué aplicación lo pidió), más `scp` para
   distinguir el acceso delegado del de aplicación. La API comprueba `aud`,
   `iss`, firma y `oid` y, cuando está configurada la lista opcional
   `Autenticacion:ClientesPermitidos`, también que `azp` sea uno de los clientes
   permitidos (Web y Android); sin lista sigue cerrada por la cuenta. La clave
   antigua `Autenticacion:ClientePermitido` se rechaza en el arranque.
5. **Key Vault no se crea mientras no haya un secreto que guardar.** Los valores
   de sesión son identificadores públicos ([ADR 0007](0007-valores-de-sesion-en-el-despliegue.md))
   y la cadena de SQL desaparece con la identidad.
6. **Con `SqlServer` y sin contraseña, el arranque exige un método de
   autenticación.** Si la cadena no lleva contraseña ni
   `Authentication=Active Directory Default` o
   `Active Directory Managed Identity`, la API no arranca y nombra lo que falta.
   La comprobación vive en `SqlServerComicteca`, junto al resto de la
   configuración del proveedor, y no en la API: la API no declara SqlClient.
7. **La contraseña no se prohíbe en todas partes.** El ensayo en contenedor
   (`scripts/comicteca-bd`) usa SQL auth con una clave que se genera en cada
   ejecución y no vive en ninguna configuración versionada. Lo que se prohíbe
   es la contraseña en la configuración de despliegue, y lo vigila
   `ConfiguracionDespliegueTests` sobre los `compose*.yaml`, `.env*` y
   `appsettings*.json` versionados.
8. **El servicio a servicio futuro usa su propia identidad.** La Function del
   aviso diario llamará a la API con su identidad gestionada y un App Role, no
   con la cuenta de nadie. No está implementada.

## Qué otras opciones había

- **Key Vault desde el primer día, con la cadena dentro.** El secreto guardado
  sería la contraseña de Azure SQL, que desaparece con la identidad. Se pospone
  hasta que exista un secreto que no sea sustituible por una identidad.
- **`Authentication=Active Directory Managed Identity` fijo en la cadena.**
  Rompe el ensayo local: esa credencial solo funciona dentro de Azure.
  `Active Directory Default` resuelve los dos casos con el mismo texto.
- **Identidad gestionada también para la web.** Imposible en un cliente público:
  no hay recurso que la ejecute en Azure. La variante real es un BFF con
  credencial propia, que es otra arquitectura.
- **Que el front llame a la API con un token de aplicación.** Más simple de
  escribir y peor de leer: desaparecería la autorización por persona.
- **Prohibir cualquier contraseña en cualquier cadena.** Obliga a cambiar el
  ensayo en contenedor por uno que no existe y deja el mínimo privilegio sin
  prueba ejecutable.

## Qué gano y qué pierdo

Gano que la configuración de despliegue pueda publicarse sin secretos, que el
servicio se autentique con una identidad que no caduca ni se copia, y que un
error de cadena se vea al arrancar. La identidad gestionada no se puede probar
en local sin un recurso de Azure; el ensayo local prueba la cadena sin contraseña
con una sesión de Entra y la identidad gestionada queda pendiente de un
despliegue autorizado. Desde el 28 de diciembre de 2026 no hay recursos de
Azure desplegados ([ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md)).

## Cómo se comprueba

- `SqlServerComicteca.ValidarCadena` es la regla del punto 6. `ProveedorTests`
  cubre: sin contraseña y sin método de autenticación no arranca; con
  `Active Directory Default` pasa tal cual; con contraseña se admite para el
  ensayo en contenedor; sin contraseña y con un método interactivo o con
  `Password`, `Interactive`, `Integrated` o `Service Principal` no arranca; y una
  cadena ilegible falla nombrando la variable, sin repetir su contenido.
- `ConfiguracionDespliegueTests` vigila por nombre de archivo los
  `compose*.yaml` y `.yml`, `.env` y `.env.*`, y los `appsettings*.json`
  versionados bajo `src/`. Falla si alguna línea declara una contraseña, se
  escriba `Password=`, `"password":` o `MSSQL_SA_PASSWORD:`. Exige encontrar
  `compose.yaml`, `compose.prod.yaml` y el `appsettings.json` de la API.
- `AutenticacionEntraIdTests` cubre la lista `ClientesPermitidos` con `azp` y el
  rechazo de la clave antigua.

## Qué queda abierto

- **Fijar la preautorización de clientes en Entra.** La API comprueba la lista
  opcional `ClientesPermitidos` de `azp` con prueba en local; queda declarar
  «Authorized client applications» en el registro cuando se despliegue.
- **App Roles en lugar de la lista de `oid`.** Da y quita acceso desde el
  directorio sin desplegar configuración; entra con «Varios usuarios» (fase 5).
- **BFF con credencial propia.** Es la única forma de que la web pruebe
  criptográficamente quién es; añade un servidor delante de la SPA.
