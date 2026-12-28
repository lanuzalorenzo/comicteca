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

    private const string EntraCompleta = """
        {
          "Api": { "BaseUrl": "https://api.example.test" },
          "Autenticacion": {
            "Modo": "EntraId",
            "Authority": "https://login.example.test/tenant/v2.0",
            "ClientId": "11111111-1111-1111-1111-111111111111",
            "ApiScope": "api://comicteca/.default"
          }
        }
        """;

    [Fact]
    public void Sin_modo_la_configuracion_es_local()
    {
        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(Completa)).Configuracion);

        Assert.Equal(ConfiguracionApp.ModoLocal, configuracion.Modo);
        Assert.False(configuracion.EsEntraId);
        Assert.Empty(configuracion.Authority);
    }

    [Fact]
    public void Modo_entra_pide_sus_cuatro_claves()
    {
        var cargada = ConfiguracionApp.Cargar(Json("""{ "Autenticacion": { "Modo": "EntraId" } }"""));

        Assert.Equal(ConfiguracionApp.ClavesObligatoriasEntraId, cargada.Faltan);
        Assert.Equal(
            [
                ConfiguracionApp.ClaveAuthority,
                ConfiguracionApp.ClaveClientId,
                ConfiguracionApp.ClaveApiScope,
                ConfiguracionApp.ClaveApiBase,
            ],
            cargada.Faltan);
    }

    [Fact]
    public void Modo_entra_lee_la_configuracion_completa()
    {
        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(EntraCompleta)).Configuracion);

        Assert.True(configuracion.EsEntraId);
        Assert.Equal("https://login.example.test/tenant/v2.0", configuracion.Authority);
        Assert.Equal("11111111-1111-1111-1111-111111111111", configuracion.ClientId);
        Assert.Equal("api://comicteca/.default", configuracion.ApiScope);
        Assert.True(configuracion.ValidarAuthority);
        Assert.Equal("msal11111111-1111-1111-1111-111111111111://auth", configuracion.Redireccion);
    }

    [Theory]
    [InlineData("Local")]
    [InlineData(" local ")]
    [InlineData("LOCAL")]
    public void LeerModo_admite_local_sin_distinguir_mayusculas(string valor)
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ConfiguracionApp.ClaveModo] = valor,
            })
            .Build();

        Assert.Equal(ConfiguracionApp.ModoLocal, ConfiguracionApp.LeerModo(configuracion));
    }

    [Theory]
    [InlineData("EntraId")]
    [InlineData("entraid")]
    public void LeerModo_admite_entra_id_sin_distinguir_mayusculas(string valor)
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ConfiguracionApp.ClaveModo] = valor,
            })
            .Build();

        Assert.Equal(ConfiguracionApp.ModoEntraId, ConfiguracionApp.LeerModo(configuracion));
    }

    [Fact]
    public void Un_modo_desconocido_falla_al_leer()
    {
        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Cargar(Json("""{ "Autenticacion": { "Modo": "Windows" } }""")));

        Assert.Contains("Windows", excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://login.example.test/tenant/v2.0")]
    [InlineData("no-es-url")]
    public void Modo_entra_rechaza_authority_sin_https(string authority)
    {
        var json = EntraCompleta.Replace(
            "https://login.example.test/tenant/v2.0",
            authority,
            StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveAuthority, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-es-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void Modo_entra_rechaza_client_id_invalido(string clientId)
    {
        var json = EntraCompleta.Replace(
            "11111111-1111-1111-1111-111111111111",
            clientId,
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }

    [Theory]
    [InlineData("api://comicteca/.default otro")]
    [InlineData("api://comicteca/ .default")]
    public void Modo_entra_rechaza_scope_con_espacios(string scope)
    {
        var json = EntraCompleta.Replace(
            "api://comicteca/.default",
            scope,
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }

    [Theory]
    [InlineData("http://192.168.1.50:5077")]
    [InlineData("http://api.example.test")]
    public void Modo_entra_rechaza_http_fuera_del_loopback(string baseApi)
    {
        var json = EntraCompleta.Replace("https://api.example.test", baseApi, StringComparison.Ordinal);

        var excepcion = Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));

        Assert.Contains(ConfiguracionApp.ClaveApiBase, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://localhost:5094")]
    [InlineData("http://127.0.0.1:5094")]
    [InlineData("http://10.0.2.2:5094")]
    [InlineData("https://api.example.test")]
    public void Modo_entra_admite_https_y_loopback_para_la_api(string baseApi)
    {
        var json = EntraCompleta.Replace("https://api.example.test", baseApi, StringComparison.Ordinal);

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion);

        Assert.Equal(baseApi, configuracion.ApiBaseUrl);
    }

    [Fact]
    public void Validar_authority_solo_se_desactiva_en_loopback()
    {
        var local = EntraCompleta.Replace(
            "\"ApiScope\": \"api://comicteca/.default\"",
            "\"ApiScope\": \"api://comicteca/.default\", \"Authority\": \"https://localhost:5443/emisor/v2.0\", \"ValidarAuthority\": false",
            StringComparison.Ordinal);
        local = local.Replace(
            "\"Authority\": \"https://login.example.test/tenant/v2.0\",",
            string.Empty,
            StringComparison.Ordinal);

        var configuracion = ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(local)).Configuracion);
        Assert.False(configuracion.ValidarAuthority);

        var remota = EntraCompleta.Replace(
            "\"ApiScope\": \"api://comicteca/.default\"",
            "\"ApiScope\": \"api://comicteca/.default\", \"ValidarAuthority\": false",
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(remota)).Configuracion));
    }

    [Fact]
    public void Validar_authority_rechaza_valor_no_booleano()
    {
        var json = EntraCompleta.Replace(
            "\"ApiScope\": \"api://comicteca/.default\"",
            "\"ApiScope\": \"api://comicteca/.default\", \"ValidarAuthority\": \"quizá\"",
            StringComparison.Ordinal);

        Assert.Throws<ConfiguracionInvalidaException>(
            () => ConfiguracionApp.Desde(ConfiguracionApp.Cargar(Json(json)).Configuracion));
    }
}
