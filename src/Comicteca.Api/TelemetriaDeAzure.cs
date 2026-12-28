using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Comicteca.Api;

/// <summary>
/// Azure Monitor solo cuando hay cadena de conexión: sin ella la API arranca
/// igual y la fuente y el medidor quedan listos para un colector. La cadena
/// puede llegar por variable de entorno del entorno de ejecución o por
/// configuración.
/// </summary>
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
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var cadena = Cadena(configuracion);
        if (string.IsNullOrWhiteSpace(cadena))
        {
            return false;
        }

        ValidarCadena(cadena);

        try
        {
            servicios.AddOpenTelemetry()
                .WithTracing(trazas => trazas.AddSource(nombreDeLaFuente))
                .WithMetrics(metricas => metricas.AddMeter(nombreDeLaFuente))
                .UseAzureMonitor(opciones => opciones.ConnectionString = cadena);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
        {
            // La cadena puede llevar la clave de instrumentación: el mensaje
            // original no se propaga para que no acabe en un registro.
            throw new InvalidOperationException(
                "La cadena de Application Insights no es válida: revisa su formato en la configuración.");
        }

        return true;
    }

    private static void ValidarCadena(string cadena)
    {
        var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var par in cadena.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separador = par.IndexOf('=');
            if (separador <= 0 || separador == par.Length - 1)
            {
                throw CadenaInvalida();
            }

            valores[par[..separador].Trim()] = par[(separador + 1)..].Trim();
        }

        if (!valores.TryGetValue("InstrumentationKey", out var clave)
            || !Guid.TryParse(clave, out var guid)
            || guid == Guid.Empty)
        {
            throw CadenaInvalida();
        }

        foreach (var nombre in new[] { "IngestionEndpoint", "LiveEndpoint", "ProfilerEndpoint", "SnapshotEndpoint" })
        {
            if (valores.TryGetValue(nombre, out var endpoint)
                && (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
            {
                throw CadenaInvalida();
            }
        }
    }

    private static InvalidOperationException CadenaInvalida() =>
        new("La cadena de Application Insights no es válida: revisa su formato en la configuración.");
}
