using System.Diagnostics;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>Pone el token de la sesión en cada llamada. Sin token no se envía.</summary>
public sealed class ManejadorDeAutorizacion(ServicioSesion sesion) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await sesion.ObtenerTokenAsync(cancellationToken)
            ?? throw new SesionCaducadaException();

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// Registro estructurado de la llamada: método, ruta, estado y duración. Ni la
/// cabecera Authorization ni el cuerpo de la petición o de la respuesta se
/// escriben nunca en el registro.
/// </summary>
public sealed class ManejadorDeRegistro(ILogger<ManejadorDeRegistro> registro) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var inicio = Stopwatch.GetTimestamp();
        var metodo = request.Method.Method;
        var ruta = Rutas.Segura(request.RequestUri?.AbsolutePath);

        try
        {
            var respuesta = await base.SendAsync(request, cancellationToken);
            var milisegundos = Math.Round(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);

            RegistroEventos.PeticionCompletada(
                registro,
                metodo,
                ruta,
                (int)respuesta.StatusCode,
                milisegundos);

            return respuesta;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var milisegundos = Math.Round(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);

            RegistroEventos.PeticionFallida(
                registro,
                metodo,
                ruta,
                milisegundos,
                ex.GetType().Name);

            throw;
        }
    }
}

/// <summary>
/// ActivitySource y Meter por petición. Las etiquetas son método, ruta, estado
/// y tipo de error: nada que identifique a la cuenta ni a la colección.
/// </summary>
public sealed class ManejadorDeTelemetria : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var metodo = request.Method.Method;
        var ruta = Rutas.Segura(request.RequestUri?.AbsolutePath);

        using var actividad = TelemetriaApi.Fuente.StartActivity($"HTTP {metodo} {ruta}", ActivityKind.Client);
        actividad?.SetTag("http.request.method", metodo);
        actividad?.SetTag("url.path", ruta);

        var inicio = Stopwatch.GetTimestamp();

        try
        {
            var respuesta = await base.SendAsync(request, cancellationToken);
            var milisegundos = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
            var etiquetas = new TagList
            {
                { "metodo", metodo },
                { "estado", (int)respuesta.StatusCode },
            };

            actividad?.SetTag("http.response.status_code", (int)respuesta.StatusCode);
            actividad?.SetTag("duracion.ms", milisegundos);
            TelemetriaApi.Peticiones.Add(1, etiquetas);
            TelemetriaApi.Latencia.Record(milisegundos, etiquetas);

            if (!respuesta.IsSuccessStatusCode)
            {
                TelemetriaApi.Fallos.Add(1, etiquetas);
                actividad?.SetStatus(ActivityStatusCode.Error);
            }

            return respuesta;
        }
        catch (Exception ex)
        {
            var milisegundos = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
            var etiquetas = new TagList
            {
                { "metodo", metodo },
                { "estado", 0 },
                { "error", ex.GetType().Name },
            };

            actividad?.SetStatus(ActivityStatusCode.Error);
            actividad?.SetTag("error.type", ex.GetType().Name);
            TelemetriaApi.Peticiones.Add(1, etiquetas);
            TelemetriaApi.Fallos.Add(1, etiquetas);
            TelemetriaApi.Latencia.Record(milisegundos, etiquetas);

            throw;
        }
    }
}
