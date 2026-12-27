# 0004 — Consumir los controles compartidos, no extraer paquetes

**Fecha:** 4 de noviembre de 2026
**Estado:** Aceptada (implementada; CI en verde y pila local validada el 27 de diciembre de 2026)

## De qué iba

La API necesita CORS, cabeceras de seguridad, límite de peticiones, tope de cuerpo, ProblemDetails para errores no controlados y `/health`. Son controles generales que ya existían en paquetes compartidos `LL.Security` y `LL.Hosting` del repositorio `shared-dotnet`, consumidos desde GitHub Packages por versión fijada. La tentación era copiar el código en este repositorio o extraer aquí un paquete nuevo.

## Qué decidí

1. **Consumir `LL.Security` y `LL.Hosting` por versión fijada** desde GitHub Packages (`GH_PACKAGES_TOKEN` con `read:packages`). No se copia su código en Comicteca.
2. **Registrar los controles compartidos sin duplicarlos.** CORS con denegación por defecto y orígenes configurados; cabeceras de seguridad; límite de 120 peticiones por minuto y por IP; tope de cuerpo con 413; `ProblemDetails` para el 500; `/health` anónimo y sin datos.
3. **Mantener en Comicteca solo lo específico.** La CSP de la web, el perfil de cabeceras de nginx (`docker/cabeceras.conf`), la autenticación local y el resto de reglas de negocio viven aquí y se prueban con el contrato de la API.
4. **Subir a la plataforma solo lo general.** Un control que falte se resuelve primero en `shared-dotnet` o `core` con su prueba genérica; si depende de esta aplicación, se queda en este repositorio.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Copiar los interceptores y middlewares en cada API | Sin dependencia de paquetes | Duplica código y las correcciones no llegan; cada copia diverge |
| Extraer un paquete desde Comicteca | Reutilización inmediata | La plataforma ya es el origen; extraer desde aquí invierte la dependencia y arrastra decisiones de esta aplicación |
| Escribir controles propios solo para esta API | Control total | Repite lo ya probado y multiplica los sitios que revisar |

## Qué gano y qué pierdo

- **Gano** menos código propio, correcciones compartidas y pruebas de contrato centradas en lo que Comicteca añade.
- **Pierdo** algo de independencia: un cambio incompatible en `LL.*` exige coordinación y actualizar la versión. Se compensa con versiones fijadas y con el banco de pruebas antes de subir.
- **Asumo** que `GH_PACKAGES_TOKEN` con `read:packages` está disponible para restaurar en local y en el CI.
