using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Comicteca.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Comicteca.Tests;

public sealed class AutenticacionEntraIdTests(ApiFactoryEntra factory) : IClassFixture<ApiFactoryEntra>
{
    [Fact]
    public async Task Sin_token_la_lectura_devuelve_401()
    {
        var respuesta = await factory.Anonimo().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_cuenta_permitida_lee_la_coleccion()
    {
        var respuesta = await factory.ClienteEntra().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_del_cliente_android_lee_la_coleccion()
    {
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, cliente: ApiFactory.ClienteAndroid);
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_cuenta_permitida_escribe()
    {
        var ficha = await factory.CrearFichaBibliotecaAsync(numero: 1);
        var respuesta = await factory.ClienteEntra()
            .PutAsJsonAsync($"/api/cuenta/fichas/{ficha}/estado", new { tengo = true, leido = true });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var asociacion = await factory.LeerAsociacionAsync(ficha, ApiFactory.CuentaPermitida);
        Assert.NotNull(asociacion);
        Assert.True(asociacion.Tengo);
        Assert.True(asociacion.Leido);
    }

    [Fact]
    public async Task Un_token_de_otra_cuenta_devuelve_403()
    {
        var token = factory.CrearToken(ApiFactory.OtraCuenta);
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otra_cuenta_no_puede_escribir()
    {
        var token = factory.CrearToken(ApiFactory.OtraCuenta);
        var respuesta = await factory.ConToken(token)
            .PutAsJsonAsync($"/api/cuenta/fichas/{Guid.NewGuid()}/estado", new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otro_cliente_devuelve_403()
    {
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, cliente: ApiFactory.OtroCliente);
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_sin_azp_devuelve_403()
    {
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, cliente: null);
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_firmado_con_otra_clave_devuelve_401()
    {
        using var otraClave = RSA.Create(2048);
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, firmante: otraClave);
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otro_emisor_devuelve_401()
    {
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, emisor: "https://otro.test/tenant/v2.0");
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otra_audiencia_devuelve_401()
    {
        var token = factory.CrearToken(ApiFactory.CuentaPermitida, audiencia: "api://otra");
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_caducado_devuelve_401()
    {
        var token = factory.CrearToken(
            ApiFactory.CuentaPermitida,
            desde: DateTime.UtcNow.AddHours(-1),
            caduca: DateTime.UtcNow.AddMinutes(-10));
        var respuesta = await factory.ConToken(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_clave_local_no_sirve_en_modo_entra()
    {
        var respuesta = await factory.ConToken(ApiFactory.Token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_salud_sigue_siendo_anonima()
    {
        var respuesta = await factory.Anonimo().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task El_cliente_anonimo_no_puede_usar_el_esquema_basico()
    {
        var cliente = factory.Anonimo();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", ApiFactory.Token);

        var respuesta = await cliente.GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("Authority")]
    [InlineData("Audience")]
    [InlineData("CuentaPermitida")]
    public void No_arranca_sin_configuracion_entra(string campo)
    {
        var valores = new Dictionary<string, string?>
        {
            [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            ["Autenticacion:Authority"] = campo == "Authority" ? " " : ApiFactory.Authority,
            ["Autenticacion:Audience"] = campo == "Audience" ? " " : ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = campo == "CuentaPermitida" ? " " : ApiFactory.CuentaPermitida,
        };

        var error = Assert.Throws<InvalidOperationException>(() => AutenticacionCon(valores));

        Assert.Contains("Faltan", error.Message, StringComparison.Ordinal);
        Assert.Contains("no hay forma de desactivar", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_en_modo_entra_sin_ninguna_configuracion()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            }));

        Assert.Contains("Faltan", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void La_lista_de_clientes_permitidos_es_opcional()
    {
        AutenticacionCon(new Dictionary<string, string?>
        {
            [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
        });
    }

    [Fact]
    public void Rechaza_la_clave_antigua_de_cliente()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientePermitido"] = ApiFactory.ClienteWeb,
            }));

        Assert.Contains("ClientesPermitidos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_una_lista_de_clientes_escalar()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientesPermitidos"] = ApiFactory.ClienteWeb,
            }));

        Assert.Contains("lista", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_entradas_en_blanco_en_la_lista_de_clientes()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientesPermitidos:0"] = " ",
            }));

        Assert.Contains("ClientesPermitidos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_authority_que_no_es_https_absoluta()
    {
        foreach (var authority in new[] { "http://login.test/tenant/v2.0", "/tenant/v2.0" })
        {
            var error = Assert.Throws<InvalidOperationException>(() => AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
                ["Autenticacion:Authority"] = authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
            }));

            Assert.Contains("Authority", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Rechaza_cuenta_permitida_que_no_es_guid()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AutenticacionCon(new Dictionary<string, string?>
        {
            [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = "cuenta-entra",
        }));

        Assert.Contains("GUID", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_cliente_permitido_que_no_es_guid()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AutenticacionCon(new Dictionary<string, string?>
        {
            [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
            ["Autenticacion:ClientesPermitidos:0"] = "comicteca-web-e2e",
        }));

        Assert.Contains("GUID", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_lista_json_vacia_de_clientes_con_mensaje_propio()
    {
        const string json = """
            {
              "Autenticacion": {
                "Modo": "EntraId",
                "Authority": "https://login.test/tenant/v2.0",
                "Audience": "api://comicteca",
                "CuentaPermitida": "11111111-1111-1111-1111-111111111111",
                "ClientesPermitidos": []
              }
            }
            """;
        var configuracion = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AgregarAutenticacion(configuracion));

        Assert.Contains("presente pero vacía", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_lista_json_escalar_de_clientes()
    {
        const string json = """
            {
              "Autenticacion": {
                "Modo": "EntraId",
                "Authority": "https://login.test/tenant/v2.0",
                "Audience": "api://comicteca",
                "CuentaPermitida": "11111111-1111-1111-1111-111111111111",
                "ClientesPermitidos": "33333333-3333-3333-3333-333333333333"
              }
            }
            """;
        var configuracion = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AgregarAutenticacion(configuracion));

        Assert.Contains("lista", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void El_reto_jwt_no_expone_detalles_de_error()
    {
        var servicios = AutenticacionCon(new Dictionary<string, string?>
        {
            [Autenticacion.ClaveModo] = Autenticacion.ModoEntraId,
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
        });

        using var proveedor = servicios.BuildServiceProvider();
        var opciones = proveedor.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.False(opciones.IncludeErrorDetails);
        Assert.False(opciones.MapInboundClaims);
    }

    private static ServiceCollection AutenticacionCon(IDictionary<string, string?> valores)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarAutenticacion(configuracion);
        return servicios;
    }
}
