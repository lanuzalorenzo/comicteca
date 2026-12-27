# 0013 — Cliente Android con .NET MAUI y contrato compartido

**Fecha:** 28 de noviembre de 2026 (revisado el 27 de diciembre de 2026)
**Estado:** Aceptada (2026-11-28); sustituida en parte por el [ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md)

## De qué iba

La web cubre la colección en el navegador, pero el uso diario es el móvil. Quería un cliente Android propio con la misma API y el mismo contrato que la web, sin arrastrar el workload de Android al CI principal ni convertir el repositorio público en un canal de distribución de binarios.

## Qué decidí

1. **Tres proyectos con una frontera clara.** `Comicteca.Client` (`net10.0`) contiene DTOs, rutas, formato y validación que comparten web y Android. `Comicteca.App.Core` contiene ViewModels, servicios, sesión y el flujo de escáner tras interfaces para probarlo sin emulador. `Comicteca.App` es la app .NET MAUI con XAML, cámara y `SecureStorage`.
2. **Android fuera de la solución principal.** `Comicteca.slnx` incluye `Comicteca.Client` y sus pruebas; `Comicteca.App` y `Comicteca.App.Tests` se compilan en `.github/workflows/android.yml` para no instalar `maui-android` en cada build de la API o la web.
3. **Autenticación local por clave.** La app pide la clave en una cabecera inline, la guarda en `SecureStorage` y la envía como `Authorization: Bearer` contra la API local. No hay MSAL, Entra ID ni navegador del sistema. Si la API responde 401, borra la clave y vuelve a pedirla.
4. **HTTP local en la red de casa.** La API local se sirve por HTTP; el manifiesto permite tráfico en claro y desactiva copias de seguridad. La clave protege el acceso, no cifra el transporte: no se usa fuera de la red doméstica.
5. **Escáner local.** El permiso `CAMERA` se pide solo al pulsar «Escanear»; la lectura usa `ZXing.Net.Maui.Controls` y alimenta la búsqueda por EAN/ISBN. No envía vídeo ni fotogramas, no guarda imágenes y cae a la entrada manual si falla. El flujo está en `App.Core` detrás de `IEscannerDeCodigo`.
6. **El contrato compartido manda.** `Comicteca.Client` y `Comicteca.App.Core` consumen los mismos DTOs y rutas que la web; las pruebas de contrato verifican la deserialización sin perder campos.
7. **El APK no se publica.** El CI compila con una firma efímera y descarta el binario; el SBOM y la cobertura sí se suben. Un APK firmado para uso propio se guarda fuera de Git.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Cliente dentro de la solución principal | Un solo `dotnet build` | El workload de Android entra en el CI de la web y en cada clon; el cliente es un corte vertical aparte |
| Web envolvente o PWA | Menos código | El escáner local, la cabecera nativa y el uso en el móvil pedían una app propia; además la web en HTTP por LAN no tiene contexto seguro para la cámara |
| Suscripción/pago o canal de distribución | Actualizaciones cómodas | Es una app personal; no se publica en una tienda ni en un canal que filtre binarios |
| Guardar la clave en preferencias normales | Menos configuración | `SecureStorage` es el almacén cifrado del sistema y se limpia al cerrar sesión |

## Qué gano y qué pierdo

- **Gano** un cliente móvil con el mismo contrato, sesión local sencilla y cámara local, probado en su núcleo sin emulador.
- **Pierdo** comodidad de distribución: instalar el APK es manual y el build Android va en su propio workflow. La app depende del núcleo y la cámara real siguen **Parciales** hasta probarlos en un móvil físico.
- **Asumo** que el móvil está en la misma red de casa que el equipo que sirve Comicteca.
