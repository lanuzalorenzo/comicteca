using System.Net;
using System.Net.Http.Json;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class SeriesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Devuelve_las_series_agrupadas()
    {
        var cliente = factory.Cliente();

        var series = await cliente.GetFromJsonAsync<List<SerieDto>>("/api/series");

        Assert.NotNull(series);
        Assert.Equal(2, series.Count);

        var serieA = Assert.Single(series, serie => serie.Titulo == "Serie A");
        Assert.Equal([1, 2], serieA.Numeros);
        Assert.Equal([1, 2], serieA.Tomos.Select(tomo => tomo.Numero));
        Assert.All(serieA.Tomos, tomo => Assert.NotEqual(Guid.Empty, tomo.Id));
        Assert.All(serieA.Tomos, tomo => Assert.Equal("Rústica", tomo.Edicion));

        var serieB = Assert.Single(series, serie => serie.Titulo == "Serie B");
        Assert.Equal([(int?)null], serieB.Numeros);
        Assert.Null(Assert.Single(serieB.Tomos).Numero);
    }

    [Fact]
    public async Task Lee_una_serie_por_identificador()
    {
        var cliente = factory.Cliente();
        var series = await cliente.GetFromJsonAsync<List<SerieDto>>("/api/series");
        var esperada = Assert.Single(series!, serie => serie.Titulo == "Serie A");

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{esperada.Id}");

        Assert.NotNull(serie);
        Assert.Equal("Serie A", serie.Titulo);
        Assert.Equal([1, 2], serie.Numeros);
        Assert.Equal(2, serie.Tomos.Count);
    }

    [Fact]
    public async Task Un_identificador_desconocido_devuelve_404()
    {
        var respuesta = await factory.Cliente().GetAsync($"/api/series/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Health_responde_ok()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }
}
