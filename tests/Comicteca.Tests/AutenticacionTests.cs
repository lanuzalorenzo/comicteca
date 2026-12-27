using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
    public async Task La_clave_local_lee_la_coleccion()
    {
        var respuesta = await factory.Cliente().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_clave_local_escribe()
    {
        var ficha = await factory.CrearFichaBibliotecaAsync(numero: 1);
        var respuesta = await factory.Cliente()
            .PutAsJsonAsync($"/api/cuenta/fichas/{ficha}/estado", new { tengo = true, leido = true });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var asociacion = await factory.LeerAsociacionAsync(ficha, ApiFactory.CuentaLocal);
        Assert.NotNull(asociacion);
        Assert.True(asociacion.Tengo);
        Assert.True(asociacion.Leido);
    }

    [Fact]
    public async Task Una_clave_distinta_devuelve_401()
    {
        var respuesta = await factory.ConToken("otra-clave-local").GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Una_clave_distinta_no_puede_escribir()
    {
        var respuesta = await factory.ConToken("otra-clave-local")
            .PutAsJsonAsync($"/api/cuenta/fichas/{Guid.NewGuid()}/estado", new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_esquema_distinto_devuelve_401()
    {
        var cliente = factory.Anonimo();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", ApiFactory.Token);

        var respuesta = await cliente.GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task El_esquema_bearer_no_distingue_mayusculas()
    {
        var cliente = factory.Anonimo();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("bearer", ApiFactory.Token);

        var respuesta = await cliente.GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_clave_no_distingue_espacios_alrededor()
    {
        var respuesta = await factory.ConToken($" {ApiFactory.Token} ").GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_clave_distingue_mayusculas()
    {
        var respuesta = await factory.ConToken(ApiFactory.Token.ToUpperInvariant()).GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_salud_es_anonima()
    {
        var respuesta = await factory.Anonimo().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public void No_arranca_sin_clave_de_acceso()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>()));

        Assert.Contains(Autenticacion.ClaveConfiguracion, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_arranca_con_la_clave_en_blanco()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            AutenticacionCon(new Dictionary<string, string?>
            {
                [Autenticacion.ClaveConfiguracion] = "   "
            }));

        Assert.Contains(Autenticacion.ClaveConfiguracion, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Arranca_con_una_clave_local()
    {
        var servicios = AutenticacionCon(new Dictionary<string, string?>
        {
            [Autenticacion.ClaveConfiguracion] = "  clave-local  "
        });

        var clave = servicios.BuildServiceProvider().GetRequiredService<ClaveDeAccesoLocal>();
        Assert.True(clave.Coincide("clave-local"));
        Assert.False(clave.Coincide("otra"));
    }

    [Fact]
    public void La_clave_comparada_admite_nulos_y_vacios()
    {
        var clave = new ClaveDeAccesoLocal("clave-local");

        Assert.False(clave.Coincide(null));
        Assert.False(clave.Coincide(string.Empty));
        Assert.False(clave.Coincide("CLAVE-LOCAL"));
        Assert.True(clave.Coincide("clave-local"));
    }

    private static ServiceCollection AutenticacionCon(IDictionary<string, string?> valores)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarAutenticacionLocal(configuracion);
        return servicios;
    }
}
