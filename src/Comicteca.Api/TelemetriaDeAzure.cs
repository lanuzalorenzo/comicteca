using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Comicteca.Api;

/// <summary>Exportador de Azure Monitor condicionado a la connection string.</summary>
public static class TelemetriaDeAzure
{
    public const string VariableDeEntorno = "APPLICATIONINSIGHTS_CONNECTION_STRING";
    public const string ClaveDeConfiguracion = "ApplicationInsights:ConnectionString";

    /// <summary>Cadena configurada, o null si no hay ninguna.</summary>
    public static string? Cadena(IConfiguration configuracion) =>
        configuracion[VariableDeEntorno] is { Length: > 0 } cadena
            && !string.IsNullOrWhiteSpace(cadena)
            ? cadena
            : configuracion[ClaveDeConfiguracion];

    /// <summary>
    /// Registra el exportador cuando hay cadena; si no, no toca el contenedor.
    /// Devuelve si quedó registrado.
    /// </summary>
    public static bool Agregar(
        IServiceCollection servicios,
        IConfiguration configuracion,
        string nombreDeLaFuente)
    {
        var cadena = Cadena(configuracion);
        if (string.IsNullOrWhiteSpace(cadena))
        {
            return false;
        }

        servicios.AddOpenTelemetry()
            .WithTracing(trazas => trazas.AddSource(nombreDeLaFuente))
            .WithMetrics(metricas => metricas.AddMeter(nombreDeLaFuente))
            .UseAzureMonitor(opciones => opciones.ConnectionString = cadena);
        return true;
    }
}
