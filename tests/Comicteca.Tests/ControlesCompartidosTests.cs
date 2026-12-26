using System.Net;
using System.Net.Http.Json;
using Comicteca.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Comicteca.Tests;

public sealed class ControlesCompartidosTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string OrigenPermitido = "http://permitido.test";

    [Fact]
    public async Task El_origen_permitido_recibe_la_cabecera_cors()
    {
        var cliente = factory.Cliente();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/mi-coleccion");
        peticion.Headers.Add("Origin", OrigenPermitido);

        var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(OrigenPermitido, respuesta.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task El_origen_desconocido_no_recibe_la_cabecera_cors()
    {
        var cliente = factory.Cliente();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/mi-coleccion");
        peticion.Headers.Add("Origin", "http://desconocido.test");

        var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.False(respuesta.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Las_cabeceras_de_seguridad_van_en_una_respuesta_normal()
    {
        var respuesta = await factory.Cliente().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", respuesta.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", respuesta.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=()", respuesta.Headers.GetValues("Permissions-Policy").Single());

        var csp = respuesta.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'none'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
    }

    [Fact]
    public async Task Las_cabeceras_de_seguridad_van_en_un_error()
    {
        var respuesta = await factory.Cliente()
            .PutAsJsonAsync($"/api/cuenta/fichas/{Guid.NewGuid()}/estado", new { tengo = true });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", respuesta.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", respuesta.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("geolocation=()", respuesta.Headers.GetValues("Permissions-Policy").Single());
    }
}

public sealed class ProblemDetailsTests
{
    [Fact]
    public async Task Una_excepcion_no_controlada_devuelve_problem_details()
    {
        using var factory = new ApiFactoryConFallo();
        var respuesta = await factory.Cliente().GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);

        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Fallo de prueba", cuerpo);

        var problema = System.Text.Json.JsonSerializer.Deserialize<ProblemDetails>(cuerpo);
        Assert.NotNull(problema);
        Assert.Equal(500, problema.Status);
    }

    private sealed class ApiFactoryConFallo : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(servicios =>
            {
                servicios.RemoveAll<IMiColeccionReader>();
                servicios.AddScoped<IMiColeccionReader, LectorQueFalla>();
            });
        }
    }

    private sealed class LectorQueFalla : IMiColeccionReader
    {
        public Task<PaginaDeMiColeccionDto> ListarAsync(
            string cuentaId,
            ConsultaMiColeccion consulta,
            CancellationToken cancellationToken = default) =>
            Task.FromException<PaginaDeMiColeccionDto>(new InvalidOperationException("Fallo de prueba."));

        public Task<ObraMiColeccionDto?> ObtenerObraAsync(
            string cuentaId,
            Guid obraId,
            string editorial,
            CancellationToken cancellationToken = default) =>
            Task.FromException<ObraMiColeccionDto?>(new InvalidOperationException("Fallo de prueba."));

        public Task<FichaConEstadoDto?> BuscarPorCodigoAsync(
            string cuentaId,
            string codigo,
            CancellationToken cancellationToken = default) =>
            Task.FromException<FichaConEstadoDto?>(new InvalidOperationException("Fallo de prueba."));
    }
}

public sealed class LimitePeticionesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task La_peticion_121_se_rechaza_con_429()
    {
        var cliente = factory.Cliente();

        for (var intento = 1; intento <= 120; intento++)
        {
            var permitida = await cliente.GetAsync("/api/mi-coleccion");
            Assert.Equal(HttpStatusCode.OK, permitida.StatusCode);
        }

        var rechazada = await cliente.GetAsync("/api/mi-coleccion");

        Assert.Equal(HttpStatusCode.TooManyRequests, rechazada.StatusCode);

        // La sonda de salud no comparte el cupo del tráfico de la API.
        var salud = await cliente.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, salud.StatusCode);
    }
}

public sealed class CuotaPorIpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task X_Forwarded_For_no_abre_cuota_nueva()
    {
        var cliente = factory.Cliente();

        for (var intento = 1; intento <= 120; intento++)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/mi-coleccion");
            peticion.Headers.Add("X-Forwarded-For", $"203.0.113.{intento % 250}");

            var permitida = await cliente.SendAsync(peticion);
            Assert.Equal(HttpStatusCode.OK, permitida.StatusCode);
        }

        using var otra = new HttpRequestMessage(HttpMethod.Get, "/api/mi-coleccion");
        otra.Headers.Add("X-Forwarded-For", "198.51.100.7");

        var rechazada = await cliente.SendAsync(otra);

        Assert.Equal(HttpStatusCode.TooManyRequests, rechazada.StatusCode);
    }
}

public sealed class LimiteDeCuerpoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Un_cuerpo_mayor_de_16_KB_recibe_413()
    {
        var cliente = factory.Cliente();
        var peticion = new
        {
            tengo = true,
            leido = false,
            carga = new string('a', 20 * 1024),
        };

        var respuesta = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{Guid.NewGuid()}/estado",
            peticion);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Contains("16 KB", cuerpo);
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("frame-ancestors 'none'", respuesta.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Una_escritura_normal_sigue_pasando()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, "Rústica");

        var respuesta = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }
}
