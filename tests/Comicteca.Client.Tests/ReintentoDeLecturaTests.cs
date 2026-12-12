using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;

namespace Comicteca.Client.Tests;

public sealed class ReintentoDeLecturaTests
{
    [Fact]
    public async Task Un_get_con_500_se_reintenta_una_vez()
    {
        var interior = new ContadorHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var cliente = Cliente(interior);

        using var respuesta = await cliente.GetAsync("api/series");

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(2, interior.Intentos);
    }

    [Fact]
    public async Task Un_get_que_falla_por_red_se_reintenta()
    {
        var interior = new ContadorHandler(intento =>
            intento == 1
                ? throw new HttpRequestException("sin red")
                : new HttpResponseMessage(HttpStatusCode.OK));
        using var cliente = Cliente(interior);

        using var respuesta = await cliente.GetAsync("api/series");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(2, interior.Intentos);
    }

    [Fact]
    public async Task Un_get_con_un_5xx_se_reintenta_y_termina_bien()
    {
        var interior = new ContadorHandler(intento =>
            intento == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK));
        using var cliente = Cliente(interior);

        using var respuesta = await cliente.GetAsync("api/series");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(2, interior.Intentos);
    }

    [Fact]
    public async Task Con_un_solo_intento_no_hay_reintento()
    {
        var interior = new ContadorHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var cliente = Cliente(interior, intentos: 1);

        using var respuesta = await cliente.GetAsync("api/series");

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(1, interior.Intentos);
    }

    [Fact]
    public async Task La_espera_fija_ignora_retry_after()
    {
        var interior = new ContadorHandler(intento =>
        {
            if (intento == 1)
            {
                var respuesta = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                respuesta.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5));
                return respuesta;
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cliente = Cliente(interior, espera: TimeSpan.FromMilliseconds(300));

        var reloj = Stopwatch.StartNew();
        using var respuesta = await cliente.GetAsync("api/series");
        reloj.Stop();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(2, interior.Intentos);
        Assert.True(
            reloj.Elapsed >= TimeSpan.FromMilliseconds(250),
            $"La espera fija de 300 ms no se cumplió: {reloj.Elapsed}.");
        Assert.True(
            reloj.Elapsed < TimeSpan.FromSeconds(3),
            $"El Retry-After de 5 s movió la espera: {reloj.Elapsed}.");
    }

    [Fact]
    public async Task Un_post_no_se_reintenta()
    {
        var interior = new ContadorHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var cliente = Cliente(interior);

        using var respuesta = await cliente.PostAsync("api/series", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(1, interior.Intentos);
    }

    [Fact]
    public async Task Un_404_no_se_reintenta()
    {
        var interior = new ContadorHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var cliente = Cliente(interior);

        using var respuesta = await cliente.GetAsync("api/series/x");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal(1, interior.Intentos);
    }

    private static HttpClient Cliente(
        HttpMessageHandler interior,
        int intentos = 2,
        TimeSpan? espera = null)
    {
        var reintento = new ReintentoDeLectura(intentos, espera ?? TimeSpan.Zero) { InnerHandler = interior };
        return new HttpClient(reintento) { BaseAddress = new Uri("https://api.test/") };
    }

    private sealed class ContadorHandler(Func<int, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int Intentos { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Intentos++;
            return Task.FromResult(responder(Intentos));
        }
    }
}
