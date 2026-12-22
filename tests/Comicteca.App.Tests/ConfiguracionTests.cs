using System.Text;
using Comicteca.App.Core;
using Microsoft.Extensions.Configuration;

namespace Comicteca.App.Tests;

public sealed class ConfiguracionTests
{
    private static MemoryStream Json(string contenido) => new(Encoding.UTF8.GetBytes(contenido));

    private const string Completa = """
        {
          "Autenticacion": {
            "Authority": "https://login.example.test/tenant/v2.0",
            "ClientId": "00000000-0000-0000-0000-000000000001",
            "ApiScope": "api://comicteca-api/acceso"
          },
          "Api": { "BaseUrl": "https://api.example.test" }
        }
        """;

    [Fact]
    public void Cargar_sin_valores_nombra_las_cuatro_claves()
    {
        var cargada = ConfiguracionApp.Cargar(Json("{}"));

        Assert.Equal(ConfiguracionApp.ClavesObligatorias, cargada.Faltan);
    }

    [Fact]
    public void Cargar_con_valores_no_deja_claves_pendientes()
    {
        var cargada = ConfiguracionApp.Cargar(Json(Completa));

        Assert.Empty(cargada.Faltan);
        Assert.Equal("api://comicteca-api/acceso", cargada.Configuracion[ConfiguracionApp.ClaveApiScope]);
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
    public void Desde_deriva_la_redireccion_del_client_id()
    {
        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(Completa)).Configuracion);

        Assert.Equal("msal00000000-0000-0000-0000-000000000001://auth", configuracion.Redireccion);
        Assert.Null(configuracion.OtlpEndpoint);
        Assert.True(configuracion.ValidarAuthority);
    }

    [Fact]
    public void Desde_permite_desactivar_la_validacion_solo_en_authority_local()
    {
        var json = Completa
            .Replace("https://login.example.test/tenant/v2.0", "https://127.0.0.1:5195/comicteca/v2.0", StringComparison.Ordinal)
            .Replace(
                "\"ApiScope\": \"api://comicteca-api/acceso\"",
                "\"ApiScope\": \"api://comicteca-api/acceso\", \"ValidarAuthority\": false",
                StringComparison.Ordinal);

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion);

        Assert.False(configuracion.ValidarAuthority);
    }

    [Fact]
    public void Desde_rechaza_desactivar_la_validacion_fuera_de_loopback()
    {
        var json = Completa.Replace(
            "\"ApiScope\": \"api://comicteca-api/acceso\"",
            "\"ApiScope\": \"api://comicteca-api/acceso\", \"ValidarAuthority\": false",
            StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveValidarAuthority, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Desde_rechaza_un_valor_no_booleano_de_validar_authority()
    {
        var json = Completa.Replace(
            "\"ApiScope\": \"api://comicteca-api/acceso\"",
            "\"ApiScope\": \"api://comicteca-api/acceso\", \"ValidarAuthority\": \"no\"",
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }

    [Fact]
    public void Desde_exige_authority_https()
    {
        var json = Completa.Replace(
            "https://login.example.test/tenant/v2.0",
            "http://login.example.test/tenant/v2.0",
            StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveAuthority, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Desde_exige_un_client_id_con_forma_de_guid()
    {
        var json = Completa.Replace(
            "00000000-0000-0000-0000-000000000001",
            "no-es-un-guid",
            StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveClientId, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://api.example.test")]
    [InlineData("no-es-una-url")]
    [InlineData("ftp://api.example.test")]
    public void Desde_rechaza_bases_inseguras(string baseApi)
    {
        var json = Completa.Replace("https://api.example.test", baseApi, StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }

    [Theory]
    [InlineData("http://localhost:5094")]
    [InlineData("http://127.0.0.1:5094")]
    [InlineData("http://10.0.2.2:5094")]
    public void Desde_admite_http_solo_en_desarrollo_local(string baseApi)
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
                [ConfiguracionApp.ClaveAuthority] = "   ",
                [ConfiguracionApp.ClaveClientId] = "00000000-0000-0000-0000-000000000001",
                [ConfiguracionApp.ClaveApiScope] = "api://comicteca-api/acceso",
                [ConfiguracionApp.ClaveApiBase] = "https://api.example.test",
            })
            .Build();

        Assert.Equal([ConfiguracionApp.ClaveAuthority], ConfiguracionApp.ClavesQueFaltan(configuracion));
    }
}
