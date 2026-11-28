using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Comicteca.App;

/// <summary>Exportadores OTLP opcionales; sin endpoint no se crea ninguno.</summary>
public sealed class ProveedoresTelemetria(TracerProvider? trazas, MeterProvider? metricas) : IDisposable
{
    public void Dispose()
    {
        metricas?.Dispose();
        trazas?.Dispose();
    }
}
