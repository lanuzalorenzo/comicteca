# 0006 — La autenticación no se apaga nunca (clave local)

**Fecha:** 14 de noviembre de 2026 (revisado el 27 y el 28 de diciembre de 2026)
**Estado:** Aceptada (implementada; validada en local el 28 de diciembre de 2026)

> **Nota de vigencia:** el [ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md) añade el modo `EntraId` por configuración. La regla de que la autenticación no se apaga nunca y de que falta de configuración detiene el arranque se mantiene en los dos modos; el modo local por defecto conserva la clave de este ADR.

## De qué iba

En la primera versión la autenticación se podía desactivar con `Autenticacion:Requerida=false`. Eso permitió arrancar sin autenticación en local más de una vez y dejar una API abierta por descuido. Al migrar a una instalación solo local con Docker, se retiró el proveedor externo de identidad y se sustituyó por una clave compartida; la regla de que el acceso no puede desactivarse se mantiene.

## Qué decidí

1. **Una sola clave local, obligatoria.** `Autenticacion:TokenLocal` es la única configuración de acceso. Si falta o está vacía, la API lanza una excepción al arrancar y no escucha. No existe interruptor para apagarla.
2. **Comparación en tiempo constante.** La API guarda solo el SHA-256 de la clave y compara el candidato con `CryptographicOperations.FixedTimeEquals`. Acepta `Authorization: Bearer <clave>` y emite una identidad con la cuenta fija `propietario`.
3. **Una cuenta local, sin roles.** La política por defecto exige autenticación y la claim de cuenta `propietario`. `/health` queda anónimo y no devuelve datos. No hay registro de usuarios ni varios perfiles.
4. **La web y Android guardan la clave en su almacén local.** La web la guarda en `localStorage` como `comicteca.clave` y la envía como `Bearer`; Android la guarda en `SecureStorage`. Cerrar sesión borra la clave. La clave no se escribe en `wwwroot`, en la imagen ni en el repositorio.
5. **Configuración fuera de Git.** La clave se define en `.env` (ignorado, `0600`) para Compose o en `Autenticacion__TokenLocal` para desarrollo. En el CI y en las pruebas se usa una clave efímera de prueba.
6. **La web no tiene página de sesión de proveedor.** La entrada es `/acceso` con un campo «Clave de acceso»; la API valida la clave y la web vuelve a `/`. Un 401 posterior devuelve a la entrada. Android pide la clave en una cabecera inline y, si la API la rechaza, la borra y vuelve a pedirla.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Mantener un interruptor de autenticación | Cómodo en local | Ya se usó para saltarse el acceso; un descuido deja la API abierta |
| Mantener Entra ID / OIDC | Usuarios y tokens estándar | La aplicación solo vive en la red de casa y el propietario decidió retirar el proveedor externo y sus credenciales |
| Usuario y contraseña con base de datos | Varias cuentas y recuperación | Exige gestión de usuarios, hash de contraseñas y sesiones que una sola cuenta local no necesita |
| Acceso solo por IP de la red de casa | Sin clave | Cualquier dispositivo de la red podría escribir; la clave protege la API aunque el puerto sea alcanzable |
| Clave en cookie de sesión firmada | No expone la clave al JS | La API ya usa un token `Bearer` simple y la web es estática; una cookie añadiría CSRF y estado de sesión |

## Qué gano y qué pierdo

- **Gano** una sola forma de arrancar y una autenticación que no depende de variables que alguien pueda olvidar. Si falta la clave, el fallo es inmediato y visible. La comparación no filtra la longitud ni el contenido por tiempo.
- **Pierdo** el acceso multiusuario y la revocación individual: cambiar la clave invalida todas las sesiones guardadas. No hay caducidad de sesión; la clave permanece en el navegador o en `SecureStorage` hasta cerrar sesión.
- **Asumo** que la clave se transporta por HTTP en la red doméstica. No se expone la API fuera de casa; si se hiciera, haría falta TLS.

## Cómo se comprueba

- `Comicteca.Tests`: la API no arranca sin `Autenticacion:TokenLocal`; 401 sin cabecera o con clave incorrecta; 200 con la clave y la cuenta `propietario`; `/health` anónimo; comparación en tiempo constante.
- `tests/e2e/prueba-web.js`: clave vacía, clave incorrecta, clave correcta, persistencia tras recargar y cierre de sesión.
- `tests/e2e/android/prueba-android.js`: acceso inline, `propietario`, `SecureStorage` y cierre de sesión (pendiente de repetir en emulador tras la migración).
