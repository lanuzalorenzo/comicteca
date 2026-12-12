using Comicteca.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Comicteca.Tests;

public class TelemetriaDeAzureTests
{
    [Fact]
    public void SinCadenaNoRegistraElExportador()
    {
        var servicios = new ServiceCollection();

        var registrado = TelemetriaDeAzure.Agregar(servicios, Configuracion(), "ComictecaApi");

        Assert.False(registrado);
        Assert.DoesNotContain(servicios, descriptor => descriptor.ServiceType == typeof(TracerProvider));
    }

    [Fact]
    public void ConCadenaRegistraTrazasYMetricas()
    {
        var servicios = new ServiceCollection();
        var configuracion = Configuracion(
            ("ApplicationInsights:ConnectionString", "InstrumentationKey=00000000-0000-0000-0000-000000000000"));

        var registrado = TelemetriaDeAzure.Agregar(servicios, configuracion, "ComictecaApi");

        Assert.True(registrado);
        Assert.Contains(servicios, descriptor => descriptor.ServiceType == typeof(TracerProvider));
        Assert.Contains(servicios, descriptor => descriptor.ServiceType == typeof(MeterProvider));
    }

    [Fact]
    public void LaVariableDeEntornoGanaALaClaveAnidada()
    {
        var configuracion = Configuracion(
            (TelemetriaDeAzure.VariableDeEntorno, "InstrumentationKey=entorno"),
            (TelemetriaDeAzure.ClaveDeConfiguracion, "InstrumentationKey=anidada"));

        Assert.Equal("InstrumentationKey=entorno", TelemetriaDeAzure.Cadena(configuracion));
    }

    private static IConfiguration Configuracion(params (string Clave, string Valor)[] valores) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(valores.ToDictionary(valor => valor.Clave, valor => (string?)valor.Valor))
            .Build();
}
