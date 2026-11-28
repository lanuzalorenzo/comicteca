using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Comicteca.App.Core;

/// <summary>
/// Telemetría propia del cliente. No se exporta nada si no hay endpoint OTLP:
/// el ActivitySource y el Meter son locales y el coste sin escucha es mínimo.
/// Nunca se etiqueta con token, cuenta ni datos de la colección.
/// </summary>
public static class TelemetriaApi
{
    public const string NombreFuente = "Comicteca.App.Api";
    public const string NombreMedidor = "Comicteca.App";

    public static readonly ActivitySource Fuente = new(NombreFuente, "1.0.0");

    public static readonly Meter Medidor = new(NombreMedidor, "1.0.0");

    public static readonly Counter<long> Peticiones =
        Medidor.CreateCounter<long>("comicteca.api.peticiones", description: "Peticiones a la API.");

    public static readonly Counter<long> Fallos =
        Medidor.CreateCounter<long>("comicteca.api.fallos", description: "Peticiones fallidas.");

    public static readonly Histogram<double> Latencia =
        Medidor.CreateHistogram<double>("comicteca.api.latencia", unit: "ms", description: "Latencia de la API.");
}
