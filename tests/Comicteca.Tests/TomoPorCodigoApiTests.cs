using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class TomoPorCodigoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string EanExistente = "9780306406157";

    [Fact]
    public async Task Devuelve_tomo_y_serie_por_codigo_normalizado()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(2, "Rústica", EanExistente);
        var (serieId, tomoId) = await CrearSerieConTomoAsync(cliente, "Serie Código", fichaId);

        var respuesta = await cliente.GetAsync("/api/tomos/por-codigo/978-0-306-40615-7");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<TomoPorCodigoDto>();
        Assert.NotNull(resultado);
        Assert.Equal(tomoId, resultado.Tomo.Id);
        Assert.Equal(EanExistente, resultado.Tomo.Codigo);
        Assert.Equal(2, resultado.Tomo.Numero);
        Assert.Equal("Rústica", resultado.Tomo.Edicion);
        Assert.Equal(serieId, resultado.Serie.Id);
        Assert.Equal("Serie Código", resultado.Serie.Titulo);
        Assert.Equal("Editorial Z", resultado.Serie.Editorial);
    }

    [Fact]
    public async Task Acepta_isbn10_con_x_minuscula_en_la_misma_busqueda()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, "Cartoné", "9780804429573");
        await CrearSerieConTomoAsync(cliente, "Serie Código ISBN", fichaId);

        var respuesta = await cliente.GetAsync("/api/tomos/por-codigo/080442957x");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<TomoPorCodigoDto>();
        Assert.NotNull(resultado);
        Assert.Equal("9780804429573", resultado.Tomo.Codigo);
        Assert.Equal("Serie Código ISBN", resultado.Serie.Titulo);
    }

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("978-0306406158")]
    [InlineData("0306406153")]
    [InlineData("12345")]
    [InlineData("no-es-un-codigo")]
    public async Task Codigo_invalido_devuelve_bad_request_con_motivo(string codigo)
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.GetAsync(
            $"/api/tomos/por-codigo/{Uri.EscapeDataString(codigo)}");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await respuesta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var errores = documento.RootElement.GetProperty("errors").GetProperty("codigo");
        Assert.Equal(JsonValueKind.Array, errores.ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(errores[0].GetString()));
    }

    [Fact]
    public async Task Codigo_valido_inexistente_devuelve_not_found()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.GetAsync("/api/tomos/por-codigo/9783161484100");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_busqueda_por_codigo_exige_autenticacion()
    {
        var respuesta = await factory.Anonimo().GetAsync("/api/tomos/por-codigo/9780306406157");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    private static async Task<(Guid SerieId, Guid TomoId)> CrearSerieConTomoAsync(
        HttpClient cliente,
        string titulo,
        Guid fichaId)
    {
        var respuestaSerie = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo, editorial = "Editorial Z" });
        Assert.Equal(HttpStatusCode.Created, respuestaSerie.StatusCode);
        var serieId = (await respuestaSerie.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var respuestaTomo = await cliente.PostAsJsonAsync(
            $"/api/series/{serieId}/tomos",
            new { fichaBibliotecaId = fichaId });
        Assert.Equal(HttpStatusCode.Created, respuestaTomo.StatusCode);
        var tomoId = (await respuestaTomo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (serieId, tomoId);
    }
}
