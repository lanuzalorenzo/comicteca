using System.Text;
using Comicteca.App.Core;
using Microsoft.Extensions.Configuration;

namespace Comicteca.App.Tests;

public sealed class ConfiguracionTests
{
    private static MemoryStream Json(string contenido) => new(Encoding.UTF8.GetBytes(contenido));

    private const string Completa = """
        {
          "Api": { "BaseUrl": "https://api.example.test" }
        }
        """;

    [Fact]
    public void Cargar_sin_valores_nombra_la_direccion_de_la_api()
    {
        var cargada = ConfiguracionApp.Cargar(Json("{}"));

        Assert.Equal([ConfiguracionApp.ClaveApiBase], cargada.Faltan);
        Assert.Equal([ConfiguracionApp.ClaveApiBase], ConfiguracionApp.ClavesObligatorias);
    }

    [Fact]
    public void Cargar_con_valores_no_deja_claves_pendientes()
    {
        var cargada = ConfiguracionApp.Cargar(Json(Completa));

        Assert.Empty(cargada.Faltan);
        Assert.Equal("https://api.example.test", cargada.Configuracion[ConfiguracionApp.ClaveApiBase]);
    }

    [Fact]
    public void El_archivo_local_sobrescribe_al_versionado()
    {
        var local = Json("""{ "Api": { "BaseUrl": "http://10.0.2.2:5094" } }""");

        var cargada = ConfiguracionApp.Cargar(Json(Completa), local);
        var configuracion = ConfiguracionApp.Desde(cargada.Configuracion);

        Assert.Equal("http://10.0.2.2:5094", configuracion.ApiBaseUrl);
        Assert.Equal("http://10.0.2.2:5094/", configuracion.ApiBaseUrlConBarra);
    }

    [Fact]
    public void Desde_lee_api_y_otlp()
    {
        var json = """
            {
              "Api": { "BaseUrl": "http://192.168.1.50:5077" },
              "Telemetria": { "OtlpEndpoint": "http://colector.local:4317" }
            }
            """;

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion);

        Assert.Equal("http://192.168.1.50:5077", configuracion.ApiBaseUrl);
        Assert.Equal("http://colector.local:4317", configuracion.OtlpEndpoint);
    }

    [Theory]
    [InlineData("no-es-una-url")]
    [InlineData("ftp://api.example.test")]
    [InlineData("http://")]
    public void Desde_rechaza_direcciones_invalidas(string baseApi)
    {
        var json = Completa.Replace("https://api.example.test", baseApi, StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveApiBase, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://localhost:5094")]
    [InlineData("http://127.0.0.1:5094")]
    [InlineData("http://10.0.2.2:5094")]
    [InlineData("http://192.168.1.50:5077")]
    [InlineData("https://api.example.test")]
    public void Desde_admite_http_en_la_red_de_casa_y_https(string baseApi)
    {
        var json = Completa.Replace("https://api.example.test", baseApi, StringComparison.Ordinal);

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion);

        Assert.Equal(baseApi, configuracion.ApiBaseUrl);
    }

    [Fact]
    public void Desde_rechaza_un_endpoint_otlp_invalido()
    {
        var json = Completa.Replace(
            "\"Api\": { \"BaseUrl\": \"https://api.example.test\" }",
            "\"Api\": { \"BaseUrl\": \"https://api.example.test\" }, \"Telemetria\": { \"OtlpEndpoint\": \"no-es-una-url\" }",
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }

    [Fact]
    public void Desde_admite_un_endpoint_otlp_valido()
    {
        var json = Completa.Replace(
            "\"Api\": { \"BaseUrl\": \"https://api.example.test\" }",
            "\"Api\": { \"BaseUrl\": \"https://api.example.test\" }, \"Telemetria\": { \"OtlpEndpoint\": \"http://colector.local:4317\" }",
            StringComparison.Ordinal);

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion);

        Assert.Equal("http://colector.local:4317", configuracion.OtlpEndpoint);
    }

    [Fact]
    public void ClavesQueFaltan_ignora_los_espacios()
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ConfiguracionApp.ClaveApiBase] = "   ",
            })
            .Build();

        Assert.Equal([ConfiguracionApp.ClaveApiBase], ConfiguracionApp.ClavesQueFaltan(configuracion));
    }
}
