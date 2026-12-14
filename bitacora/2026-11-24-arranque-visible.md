# 24 de noviembre de 2026 — La falta de sesión se ve en pantalla

Entrada ligada al [ADR 0006](../docs/adr/0006-autenticacion-siempre.md), a [`entra-id.md`](../docs/entra-id.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo del cambio va en el commit; aquí queda lo que se vio funcionar.

## Resultado observado

- Sin `Autenticacion:Authority`, `ClientId` o `ApiScope`, la web ya no se queda en blanco: monta `PantallaSinConfiguracion`, que nombra las claves ausentes y dónde se escriben.
- La comprobación es una sola, `Autenticacion.ClavesQueFaltan`, compartida por la pantalla y el registro de MSAL; se hace antes de montar `App`, así que no hay dos listas de claves que puedan divergir.
- `dotnet build` en Release sin avisos, **99 pruebas correctas**, `dotnet format` sin cambios.
- La prueba de interfaz añade un caso con los `appsettings` interceptados y vacíos: la pantalla aparece, nombra las tres claves y no desborda a 375 px. La prueba completa pasa de 21 a **26 comprobaciones** en local.

## Qué queda abierto

- El run del CI de la rama y su fusión: la fila de `capacidades.md` queda como validada en local hasta que el e2e corra en `main`.
- El error de arranque distinto de claves ausentes quedó cubierto después, el 14 de diciembre de 2026: un emisor no local en `AuthoritiesConocidas` hace fallar el arranque y la web muestra una pantalla genérica con salida «Recargar», sin exponer el detalle de la excepción, cubierta por la e2e en 320, 375, 768, 1024 y 1440 px. El límite de error de render usa la misma pantalla con texto de página; en Android falta el equivalente para fallos de render y la capacidad queda **Parcial**.
