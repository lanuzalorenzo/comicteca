# 0017 — Listado paginado y filtrado en la API

**Fecha:** 21 de diciembre de 2026 (revisado el 27 de diciembre de 2026)
**Estado:** Aceptada (implementada y verificada en local; los límites de rendimiento se miden con `scripts/medir-rendimiento.py`)

## De qué iba

El listado inicial devolvía toda la colección agrupada, con todos sus tomos, en una sola respuesta. La web y Android cargaban la lista completa en memoria y hacían en el cliente el filtrado por texto y editorial, el corte de 24 en 24 y el cálculo de las editoriales. Con el conjunto de demostración no se nota, pero el coste de cada visita crecía con la colección: más filas leídas y serializadas, más bytes por la red y el mismo trabajo repetido en cada cliente.

## Qué decidí

1. **Una página por petición, con contrato explícito.** El listado de «Mi colección» (`GET /api/mi-coleccion`) acepta `pagina`, `porPagina`, `texto` y `editorial`, y devuelve la página de grupos por obra y editorial junto con la página efectiva, el tamaño, el total filtrado, los totales globales de «Tengo» y «Leído» y la lista de editoriales. Los clientes no necesitan una segunda llamada para pintar el resumen, el selector ni el paginado. `GET /api/mi-coleccion/{obraId}?editorial=` devuelve el detalle de una obra y editorial.
2. **La API normaliza la entrada.** La página mínima es 1, el tamaño queda entre 1 y 100 (24 por defecto), los filtros se recortan y los vacíos pasan a `null`. Si la página pedida supera la última, se ajusta a la última válida. El orden es determinista: título y después identificador.
3. **El filtrado conserva la semántica anterior.** `texto` busca sin distinguir mayúsculas en el título o la editorial; `editorial` exige coincidencia exacta sin distinguir mayúsculas. En SQLite `lower()` solo pliega ASCII; `SqliteUnicodeLowerInterceptor` registra por conexión una función con `ToLowerInvariant` para que tildes y mayúsculas coincidan con C#.
4. **Un solo lector acotado.** El lector cuenta solo lo filtrado, lee solo la página pedida y calcula totales y editoriales con consultas propias, todas con `AsNoTracking`. No se materializa la colección entera.
5. **El contrato compartido manda en los dos clientes.** Los DTOs de página viven en `Comicteca.Client` y se registran en la serialización de origen; web y `Comicteca.App.Core` los consumen. Los clientes vuelven a pedir al servidor al cambiar página o filtro, reinician la página al cambiar un filtro, muestran los totales y editoriales que devuelve la API y descartan respuestas antiguas cuando llega una búsqueda nueva. Las pruebas de contrato verifican que la página que serializa el servidor se deserializa con el contrato del cliente sin perder campos.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Seguir filtrando y paginando en el cliente | Lo más simple | No ataca el problema: el servidor seguiría leyendo y enviando todo en cada visita |
| Paginar en el servidor sin totales ni editoriales | Menos datos por respuesta | Obligaría a otra llamada para el resumen y el selector o a calcularlos con datos incompletos |
| Paginación por claves (`keyset`) | Evita `OFFSET` | La interfaz muestra página y total; el catálogo es pequeño y el desplazamiento con tamaño máximo 100 es suficiente y más legible |
| Cachear el listado o compresión a medida | Menos latencia | Añadiría invalidación en cada cambio sin una medida que lo justifique; primero se acota lo que se lee y se envía |

## Qué gano y qué pierdo

- **Gano** respuestas acotadas, filtros y paginado en el servidor, y un contrato único para web y Android.
- **Pierdo** la simplicidad de recibir toda la colección en una llamada; hay que coordinar filtros y página entre cliente y servidor y cuidar la traducción a SQLite de las comparaciones de texto.
- **Asumo** que el listado no necesita caché ni compresión propia; `scripts/medir-rendimiento.py` permite medir la API local sin imprimir datos del propietario.
