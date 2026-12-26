using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Comicteca.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.Tests;

public sealed class AutenticacionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Sin_token_la_lectura_devuelve_401()
    {
        var respuesta = await factory.Anonimo().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Sin_token_la_escritura_devuelve_401()
    {
        var respuesta = await factory.Anonimo()
            .PutAsJsonAsync($"/api/cuenta/fichas/{Guid.NewGuid()}/estado", new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_cuenta_permitida_lee_la_coleccion()
    {
        var respuesta = await factory.Cliente().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_del_cliente_android_lee_la_coleccion()
    {
        var token = factory.Token(ApiFactory.CuentaPermitida, cliente: ApiFactory.ClienteAndroid);

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otra_cuenta_devuelve_403()
    {
        var respuesta = await factory.ConToken(ApiFactory.OtraCuenta).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otra_cuenta_no_puede_escribir()
    {
        var respuesta = await factory.ConToken(ApiFactory.OtraCuenta)
            .PutAsJsonAsync($"/api/cuenta/fichas/{Guid.NewGuid()}/estado", new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_firmado_con_otra_clave_devuelve_401()
    {
        using var otraClave = RSA.Create(2048);
        var token = factory.Token(ApiFactory.CuentaPermitida, firmante: otraClave);

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otro_emisor_devuelve_401()
    {
        var token = factory.Token(ApiFactory.CuentaPermitida, emisor: "https://otro.test/tenant/v2.0");

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otra_audiencia_devuelve_401()
    {
        var token = factory.Token(ApiFactory.CuentaPermitida, audiencia: "api://otra");

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_sin_azp_devuelve_403()
    {
        var token = factory.Token(ApiFactory.CuentaPermitida, cliente: null);

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_de_otro_cliente_devuelve_403()
    {
        var token = factory.Token(ApiFactory.CuentaPermitida, cliente: ApiFactory.OtroCliente);

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_token_caducado_devuelve_401()
    {
        var token = factory.Token(
            ApiFactory.CuentaPermitida,
            desde: DateTime.UtcNow.AddHours(-1),
            caduca: DateTime.UtcNow.AddMinutes(-10));

        var respuesta = await factory.ConTokenPersonalizado(token).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_salud_sigue_siendo_anonima_y_no_devuelve_datos()
    {
        var respuesta = await factory.Anonimo().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Healthy", await respuesta.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("Authority")]
    [InlineData("Audience")]
    [InlineData("CuentaPermitida")]
    public void No_arranca_sin_configuracion(string campo)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                ["Autenticacion:Authority"] = campo == "Authority" ? " " : ApiFactory.Authority,
                ["Autenticacion:Audience"] = campo == "Audience" ? " " : ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = campo == "CuentaPermitida" ? " " : ApiFactory.CuentaPermitida
            }));

        Assert.Contains("Faltan", error.Message, StringComparison.Ordinal);
        Assert.Contains("no hay forma de desactivar", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_sin_ninguna_configuracion()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>()));

        Assert.Contains("Faltan", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void La_lista_de_clientes_permitidos_es_opcional()
    {
        // Sin ClientesPermitidos la API sigue cerrada por la cuenta: la
        // comprobación de azp se añade cuando el registro ya la tiene.
        AutenticacionCon(new Dictionary<string, string?>
        {
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida
        });
    }

    [Fact]
    public void La_lista_de_clientes_permitidos_acepta_web_y_android()
    {
        AutenticacionCon(new Dictionary<string, string?>
        {
            ["Autenticacion:Authority"] = ApiFactory.Authority,
            ["Autenticacion:Audience"] = ApiFactory.Audience,
            ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
            ["Autenticacion:ClientesPermitidos:0"] = ApiFactory.ClienteWeb,
            ["Autenticacion:ClientesPermitidos:1"] = ApiFactory.ClienteAndroid
        });
    }

    [Fact]
    public void No_arranca_con_la_clave_antigua_de_cliente()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientePermitido"] = ApiFactory.ClienteWeb
            }));

        Assert.Contains("ClientesPermitidos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_si_la_lista_de_clientes_es_un_valor_escalar()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientesPermitidos"] = ApiFactory.ClienteWeb
            }));

        Assert.Contains("lista", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_si_la_lista_de_clientes_esta_en_blanco()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientesPermitidos:0"] = " "
            }));

        Assert.Contains("ClientesPermitidos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_si_la_seccion_de_clientes_es_escalar_en_blanco()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                ["Autenticacion:Authority"] = ApiFactory.Authority,
                ["Autenticacion:Audience"] = ApiFactory.Audience,
                ["Autenticacion:CuentaPermitida"] = ApiFactory.CuentaPermitida,
                ["Autenticacion:ClientesPermitidos"] = " "
            }));

        Assert.Contains("ClientesPermitidos", error.Message, StringComparison.Ordinal);
    }

    private static void AutenticacionCon(IDictionary<string, string?> valores)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        new ServiceCollection().AgregarAutenticacionDeUnaCuenta(configuracion);
    }
}
