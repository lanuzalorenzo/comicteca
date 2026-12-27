# 27 de diciembre de 2026 — Verificación en Azure SQL de las migraciones y la recuperación

Entrada ligada al [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) y a la tabla de [capacidades](../docs/capacidades.md). Cierra la parte de Azure SQL del lote del 26 y 27 de diciembre sin publicar datos, nombres ni cifras de la colección real.

## Qué se comprobó

- **Despliegue de la recuperación.** El PR #111 (`fix/recuperacion-coleccion-y-fuentes`) se fusionó como `88ebf02` y el workflow `container-publish.yml`, run 52124757409, desplegó la revisión `ca-comicteca-dev-eus2-ynl2xg--api-88ebf02-24757409-1`. `/health` respondió `Healthy` y el humo posterior pasó: `/api/mi-coleccion` sin token en 401 y `/health` en caliente con mediana de 153 ms. En el arranque se aplicaron las migraciones pendientes y se ejecutaron `RecuperacionDeColeccionHeredada` y `ReclamacionDeCuenta`.
- **Restauración anterior al despliegue.** Con autorización del propietario se restauró la base viva a un punto en el tiempo anterior al despliegue (`2026-12-27T14:39:10Z`) en una base nueva del mismo servidor, que quedó `Online` a las 14:48:29 UTC. La restauración se lanzó mientras el propietario fusionaba #111; la base restaurada conserva el estado previo y se verificó después, sin pérdida de datos.
- **Esquema.** `__EFMigrationsHistory` de la base viva contiene las seis migraciones del proyecto `Comicteca.Infrastructure.SqlServer`, incluidas `BibliotecaYCuarentena`, `CodigoEnCuarentena`, `AsociacionesCuenta` y `ProcedenciaExternas`.
- **Recuperación.** Los `Series` y `Tomos` de la restaurada coinciden con los de la base viva; en el punto restaurado no existían las tablas de fichas ni de asociaciones de cuenta (esquema anterior a las migraciones del lote), así que no había fichas, asociaciones ni enlaces de `Tomos` a ficha. Tras el arranque de la revisión de #111, todos los `Tomos` de la base viva están enlazados a una ficha del Catálogo, todas las fichas con asociación tienen `Tengo = true` y `Leido = false`, no queda ningún marcador `cuenta-migrada`, no hay asociaciones solo de lectura y no quedan `NumeroHeredado` ni `EdicionHeredada` pendientes. La auditoría creció exactamente con las altas de asociaciones.
- **Limpieza.** Se borraron la base restaurada y la regla de cortafuegos temporal; en el servidor solo quedan `master`, la base viva y la regla `AllowAzureServices`.
- **#112 y publicación.** El PR #112 (`chore/code-conventions`) se fusionó como `011b2ba` con el CI en verde. Su primer run de `container-publish.yml`, 52125461192, falló solo por un 503 transitorio al descargar la clave de cosign en la imagen web; relanzado sobre `main` como run 52127439062, publicó y firmó las dos imágenes y el trabajo `deploy-api` desplegó la revisión `ca-comicteca-dev-eus2-ynl2xg--api-011b2ba-27439062-1`, con `/health` `Healthy` en el tercer intento y humo posterior correcto: `/health` en caliente entre 149 y 162 ms, mediana de 152 ms, y `/api/mi-coleccion` sin token en 401.

No se publican recuentos ni nombres de la colección real; la verificación solo registra invariantes y resultados booleanos. El camino de rollback del despliegue sigue sin ejercitarse.

## Qué sigue pendiente

1. **Conciliación real:** el flujo está validado en local con SQLite y el CSV de demostración; falta la interfaz para lanzarlo y aplicarlo sobre la colección real en Azure SQL.
2. **Fuentes reales:** configurar fuera del repositorio las fuentes reales y probar su descarga, sincronización y conflictos sin versionar URL, selectores ni tokens.
3. **Clientes reales:** compilar el APK y ejecutar la e2e Android; validar las pantallas y la cámara en navegador y móvil físicos.
4. **Cabeceras y rendimiento:** validar `prueba-cabeceras.js` en contenedor o perfil de producción y medir el arranque en frío y las lecturas antes de decidir cambios en `minReplicas` o `autoPauseDelay`.
5. **Retirada de tablas antiguas:** conservar `Series` y `Tomos` mientras haga falta y retirarlas físicamente cuando no queden lectores.
