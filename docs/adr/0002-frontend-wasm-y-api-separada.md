# 0002 — Por qué la pantalla va en el navegador y la API aparte

**Fecha:** 3 de noviembre de 2026
**Estado:** Aceptada (revisada el 27 de diciembre de 2026: la pila local sirve web y API en el mismo origen)

## De qué iba

La pantalla es una lista con un buscador para mí solo, pensada para el móvil. Quería una interfaz ligera y una API con el dominio y la persistencia separados.

## Qué decidí

La pantalla es una aplicación Blazor WebAssembly, que se descarga y se ejecuta en el navegador, y habla con la API por HTTP. El objeto que representa una ficha lo comparte con el cliente Android a través de `Comicteca.Client` para no arrastrar el código del servidor al navegador.

Es como llevar la calculadora en el bolsillo en vez de llamar por teléfono a alguien que la tiene: funciona aunque el otro no esté.

En la pila local, nginx sirve la web y reenvía `/api/` y `/health` a la API por la red de Compose. La web usa `ApiBaseUrl: ""` y el mismo origen; la API mantiene además su propio puerto para Android en la red de casa.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Blazor Server | Menos piezas y arranque inmediato | Necesita un servidor encendido y conexión permanente; encaja peor con uso móvil intermitente |
| Blazor Web App con render automático | Un solo proyecto y lo mejor de los dos mundos | Junta la pantalla y el servidor, y complica el despliegue como archivos estáticos |
| React o Vue | Más gente, más ejemplos | Añado otra herramienta sin resolver nada que Blazor no resuelva ya |

## Qué gano y qué pierdo

- **Gano** una pantalla que se sirve como archivo estático y una API desacoplada que también consume Android. En local no hay que configurar TLS ni un origen externo: nginx unifica web y API.
- **Pierdo** comodidad en desarrollo: hay que arrancar dos procesos o la pila Compose, y la primera carga pesa más porque el navegador se descarga el runtime de WebAssembly.
- **Asumo** que, si la pantalla crece mucho, la descarga se notará en el móvil. Se medirá antes de añadir cosas pesadas.
