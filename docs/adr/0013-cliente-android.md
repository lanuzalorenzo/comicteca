# 0013 — Cliente Android con .NET MAUI y distribución privada

**Fecha:** 28 de noviembre de 2026
**Estado:** Aceptada (2026-11-28); sustituida en parte por el [ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md)

## De qué iba

La web ya cubre la colección en el navegador, pero el uso diario es el móvil. Quería un cliente Android propio, con la misma sesión de Entra ID y la misma API, sin arrastrar el workload de Android al CI de la solución principal ni convertir el repositorio público en un canal de distribución de binarios.

El riesgo no es solo técnico. Un APK en los artefactos de un repositorio público lo puede descargar cualquiera, aunque el workflow sea privado: los artefactos de GitHub Actions heredan la visibilidad del repositorio. Y un cliente que guarda el token en preferencias normales, permite copias de seguridad o habla HTTP en claro convierte una aplicación de uso propio en una exposición.

## Qué decidí

1. **Tres proyectos y una frontera clara.** `src/Comicteca.Client` es `net10.0` y contiene el contrato que comparten la web y el Android: DTOs, rutas, formato, validación, filtro y paginación. `src/Comicteca.App.Core` es `net10.0` sin MAUI: cliente HTTP, sesión, ViewModels de listado y detalle, telemetría y registro. `src/Comicteca.App` es `net10.0-android` y solo aporta XAML, MSAL, SecureStorage y plataforma. Todo lo que se puede probar en Linux vive fuera de la página y el contrato no se duplica.
2. **El cliente Android queda fuera de `Comicteca.slnx`.** `Comicteca.Client` sí entra, porque lo referencia la web; el CI de la web no instala `maui-android` ni cambia de ritmo. El cliente tiene su propio workflow, con tests de Core, cobertura, SBOM y compilación Release.
3. **Paridad de pantalla con la web, no una inspiración.** El listado muestra solo series con título, editorial y recuento; el detalle abre los tomos, el alta y las bajas con confirmación. El listado pagina de 24 en 24 y filtra por editorial y texto, y cambiar el filtro reinicia la página. La cabecera y el pie de identidad están en todas las pantallas. Los mensajes y estados son equivalentes; el género no se inventa porque el modelo no lo tiene.
4. **MSAL.NET con navegador del sistema y PKCE.** Cliente público, sin secreto. La URI de vuelta es `msal<client-id>://auth` y el esquema se genera al compilar desde el mismo client ID; el valor real vive en `Android.props`, ignorado por Git. El token se guarda en SecureStorage y el cierre de sesión borra la caché de MSAL y las tres claves del almacén.
5. **El APK no se publica como artefacto.** El workflow compila y verifica que el APK existe, y lo descarta al terminar. El binario firmado se genera en local y se lleva al canal privado del propietario, que no se nombra desde este repositorio. La cobertura y el SBOM sí pueden ser públicos: no llevan binario ni secretos.
6. **La seguridad es del cliente, no de la red.** `allowBackup=false`, copia y transferencia excluidas, `usesCleartextTraffic=false`, `networkSecurityConfig` sin excepciones, solo el permiso INTERNET y `FLAG_SECURE` en la actividad principal. Release sin `debuggable`, con trimming parcial, R8 y AOT.
7. **La configuración se versiona vacía y se rellena en local.** `appsettings.json` lleva marcadores; `appsettings.Local.json` y `Android.props` están ignorados. Si faltan claves, la aplicación monta una pantalla que las nombra, igual que la web. Ningún identificador del directorio se escribe en Git.
8. **La API se llama con un pipeline único.** `SocketsHttpHandler` con vida de conexión y descompresión, autorización por delegado, registro sin PII y telemetría; la resiliencia viene de `Microsoft.Extensions.Http.Resilience` (reintentos con jitter, cortocircuito y timeout total). Los POST no se reintentan para no duplicar altas.
9. **Observabilidad sin servicio externo obligatorio.** Serilog escribe un archivo rotativo en el almacenamiento privado; `ActivitySource` y `Meter` miden peticiones, fallos y latencia; el exportador OTLP solo se crea si hay endpoint. La pantalla de diagnóstico enseña versión, API, salud, latencia, caducidad y conectividad, y copia un texto sin secretos.

## Qué cambió la paridad

La web pasó a un listado general con paginación y a una pantalla de detalle separada. El cliente Android se ajustó en el mismo lote: DTOs, rutas, formato, validación, filtro y paginación se movieron a `Comicteca.Client`; el listado dejó de anidar tomos y formularios de tomo; el detalle concentra las acciones destructivas; la cabecera y el pie son los mismos en todas las pantallas. La regla que queda es explícita: un cambio de modelo, endpoint, validación, mensaje o patrón de pantalla se aplica a los dos clientes o se declara pendiente, y entonces no se marca Validado. La parte de modelo y pantallas de este ADR queda sustituida en parte por el [ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md), que fija el Catálogo canónico, los estados de cuenta y las pantallas equivalentes en web y Android; la arquitectura de proyectos, la seguridad del cliente y la distribución del APK siguen vigentes.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Cliente dentro de la solución principal | Un solo `dotnet build` | El workload de Android entra en el CI de la web y en cada clon; el cliente aún está en Parcial |
| Blazor Hybrid o WebView | Reutilizar la web | No resuelve la sesión nativa ni el almacén cifrado, y añade una capa WebView que no aporta al caso |
| Un único proyecto MAUI con lógica en code-behind | Menos proyectos | La lógica no se prueba en Linux y el CI solo podría compilar, no cubrir |
| Artefacto APK en GitHub Actions | Descarga cómoda | En un repositorio público lo descarga cualquiera; el binario no es un artefacto público |
| Keystore del propietario en secretos del CI | Firmar en cada run | La clave de distribución no vive en un workflow público; el CI solo compila con una clave efímera y descarta el APK |
| Guardar el token solo en la caché de MSAL | Menos código | El requisito es SecureStorage y un cierre que borre las dos copias |
| Emisor OTLP obligatorio | Telemetría central | Un cliente personal no debe exigir un colector para arrancar |

## Qué gano y qué pierdo

- **Gano** un cliente fino, con la lógica y los tests en un proyecto que corre en Linux, un contrato compartido con la web y un CI de Android separado que no frena la web.
- **Gano** una distribución que no expone el binario: el repositorio público solo publica cobertura y SBOM.
- **Gano** controles de seguridad explícitos y comprobables en el manifiesto, la configuración de red y el ciclo de sesión.
- **Pierdo** la comodidad de descargar el APK desde el run: la firma, la instalación y la prueba en un dispositivo real quedan en manos del propietario.
- **Pierdo** tamaño y tiempo de compilación: MAUI, MSAL, Serilog y OpenTelemetry suman dependencias y el build Release con AOT es más lento.
- **Queda pendiente** de validar en un móvil real el login, la instalación, el detalle y la pantalla de diagnóstico. Hasta entonces, el estado del cliente es **Parcial**, no Validado.
