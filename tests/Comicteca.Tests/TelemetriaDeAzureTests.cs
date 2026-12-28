using Comicteca.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.Tests;

public sealed class TelemetriaDeAzureTests
{
    private static IConfiguration Configuracion(IDictionary<string, string?> valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    [Fact]
    public void Sin_cadena_no_registra_exportador()
    {
        var servicios = new ServiceCollection();

        var registrado = TelemetriaDeAzure.Agregar(servicios, Configuracion(new Dictionary<string, string?>()), "ComictecaApi");

        Assert.False(registrado);
        Assert.Empty(servicios);
    }

    [Fact]
    public void La_variable_de_entorno_tiene_prioridad_sobre_la_configuracion()
    {
        var configuracion = Configuracion(new Dictionary<string, string?>
        {
            [TelemetriaDeAzure.VariableDeEntorno] = "InstrumentationKey=11111111-1111-1111-1111-111111111111",
            [TelemetriaDeAzure.ClaveDeConfiguracion] = "InstrumentationKey=22222222-2222-2222-2222-222222222222",
        });

        Assert.Equal(
            "InstrumentationKey=11111111-1111-1111-1111-111111111111",
            TelemetriaDeAzure.Cadena(configuracion));
    }

    [Fact]
    public void Usa_la_configuracion_cuando_no_hay_variable_de_entorno()
    {
        var configuracion = Configuracion(new Dictionary<string, string?>
        {
            [TelemetriaDeAzure.ClaveDeConfiguracion] = "InstrumentationKey=22222222-2222-2222-2222-222222222222",
        });

        Assert.Equal(
            "InstrumentationKey=22222222-2222-2222-2222-222222222222",
            TelemetriaDeAzure.Cadena(configuracion));
    }

    [Fact]
    public void Una_variable_de_entorno_en_blanco_cae_a_la_configuracion()
    {
        var configuracion = Configuracion(new Dictionary<string, string?>
        {
            [TelemetriaDeAzure.VariableDeEntorno] = "   ",
            [TelemetriaDeAzure.ClaveDeConfiguracion] = "InstrumentationKey=22222222-2222-2222-2222-222222222222",
        });

        Assert.Equal(
            "InstrumentationKey=22222222-2222-2222-2222-222222222222",
            TelemetriaDeAzure.Cadena(configuracion));
    }

    [Fact]
    public void Con_cadena_valida_registra_open_telemetry()
    {
        var servicios = new ServiceCollection();
        var configuracion = Configuracion(new Dictionary<string, string?>
        {
            [TelemetriaDeAzure.VariableDeEntorno] =
                "InstrumentationKey=11111111-1111-1111-1111-111111111111;IngestionEndpoint=https://example.invalid/",
        });

        var registrado = TelemetriaDeAzure.Agregar(servicios, configuracion, "ComictecaApi");

        Assert.True(registrado);
        Assert.Contains(
            servicios,
            descriptor => descriptor.ServiceType.FullName?.Contains("OpenTelemetry", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("sin-clave")]
    [InlineData("InstrumentationKey=no-es-guid")]
    [InlineData("InstrumentationKey=11111111-1111-1111-1111-111111111111;IngestionEndpoint=no-es-url")]
    public void Una_cadena_invalida_falla_sin_exponer_su_contenido(string cadena)
    {
        var servicios = new ServiceCollection();
        var configuracion = Configuracion(new Dictionary<string, string?>
        {
            [TelemetriaDeAzure.VariableDeEntorno] = $"InstrumentationKey=secreto-super-privado;{cadena}",
        });

        var error = Assert.Throws<InvalidOperationException>(
            () => TelemetriaDeAzure.Agregar(servicios, configuracion, "ComictecaApi"));

        Assert.DoesNotContain("secreto-super-privado", error.ToString(), StringComparison.Ordinal);
    }
}
