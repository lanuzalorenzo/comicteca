using System.Diagnostics;
using Polly.Timeout;

namespace Comicteca.App.Core;

/// <summary>Resultado de la comprobación de salud, sin cuerpo ni datos de la API.</summary>
public sealed record EstadoSalud(bool Sana, TimeSpan Latencia, string Detalle);

/// <summary>
/// Comprueba /health al arrancar con un tope propio de 5 s. Usa un HttpClient
/// sin autenticación: el endpoint es anónimo y no debe pedir token.
/// </summary>
public sealed class ComprobadorDeSalud(HttpClient http, TimeProvider? reloj = null)
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    public async Task<EstadoSalud> ComprobarAsync(CancellationToken ct = default)
    {
        using var tope = CancellationTokenSource.CreateLinkedTokenSource(ct);
        tope.CancelAfter(Limite);

        var inicio = _reloj.GetTimestamp();

        try
        {
            using var respuesta = await http.GetAsync(ApiRutas.Salud, tope.Token);
            var latencia = _reloj.GetElapsedTime(inicio);

            return respuesta.IsSuccessStatusCode
                ? new EstadoSalud(true, latencia, "La API responde.")
                : new EstadoSalud(false, latencia, $"La API respondió {(int)respuesta.StatusCode}.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new EstadoSalud(
                false,
                _reloj.GetElapsedTime(inicio),
                $"La API no respondió en {Limite.TotalSeconds:0} s.");
        }
        catch (TimeoutRejectedException)
        {
            return new EstadoSalud(
                false,
                _reloj.GetElapsedTime(inicio),
                $"La API no respondió en {Limite.TotalSeconds:0} s.");
        }
        catch (HttpRequestException)
        {
            return new EstadoSalud(
                false,
                _reloj.GetElapsedTime(inicio),
                "Sin conexión con la API.");
        }
    }
}
