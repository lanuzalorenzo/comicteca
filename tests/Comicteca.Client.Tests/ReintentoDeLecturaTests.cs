using System.Net;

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

    private static HttpClient Cliente(HttpMessageHandler interior)
    {
        var reintento = new ReintentoDeLectura(espera: TimeSpan.Zero) { InnerHandler = interior };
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
