using System.Net;
using System.Net.Http.Json;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class SeriesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Devuelve_las_series_agrupadas_en_una_pagina()
    {
        var cliente = factory.Cliente();

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");

        Assert.NotNull(pagina);
        Assert.Equal(1, pagina.Pagina);
        Assert.Equal(24, pagina.PorPagina);
        Assert.Equal(2, pagina.Total);
        Assert.Equal(2, pagina.TotalSeries);
        Assert.Equal(3, pagina.TotalTomos);
        Assert.Equal(["Editorial X", "Editorial Y"], pagina.Editoriales);
        Assert.Equal(2, pagina.Series.Count);

        var serieA = Assert.Single(pagina.Series, serie => serie.Titulo == "Serie A");
        Assert.Equal([1, 2], serieA.Numeros);
        Assert.Equal([1, 2], serieA.Tomos.Select(tomo => tomo.Numero));
        Assert.All(serieA.Tomos, tomo => Assert.NotEqual(Guid.Empty, tomo.Id));
        Assert.All(serieA.Tomos, tomo => Assert.Equal("Rústica", tomo.Edicion));

        var serieB = Assert.Single(pagina.Series, serie => serie.Titulo == "Serie B");
        Assert.Equal([(int?)null], serieB.Numeros);
        Assert.Null(Assert.Single(serieB.Tomos).Numero);
    }

    [Fact]
    public async Task Pagina_y_por_pagina_se_normalizan_y_la_pagina_fuera_de_rango_se_ajusta()
    {
        var cliente = factory.Cliente();

        var normalizada = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?pagina=0&porPagina=999");
        Assert.NotNull(normalizada);
        Assert.Equal(1, normalizada.Pagina);
        Assert.Equal(100, normalizada.PorPagina);
        Assert.Equal(2, normalizada.Series.Count);

        var primera = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?pagina=1&porPagina=1");
        Assert.NotNull(primera);
        Assert.Equal("Serie A", Assert.Single(primera.Series).Titulo);
        Assert.Equal(2, primera.Total);
        Assert.Equal(2, primera.TotalSeries);
        Assert.Equal(3, primera.TotalTomos);

        var fuera = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?pagina=99&porPagina=1");
        Assert.NotNull(fuera);
        Assert.Equal(2, fuera.Pagina);
        Assert.Equal("Serie B", Assert.Single(fuera.Series).Titulo);
    }

    [Fact]
    public async Task Filtra_por_texto_y_editorial_sin_distinguir_mayusculas()
    {
        var cliente = factory.Cliente();

        var porTexto = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?texto=%20serie%20a%20");
        Assert.NotNull(porTexto);
        Assert.Equal("Serie A", Assert.Single(porTexto.Series).Titulo);
        Assert.Equal(1, porTexto.Total);
        Assert.Equal(2, porTexto.TotalSeries);
        Assert.Equal(3, porTexto.TotalTomos);
        Assert.Equal(["Editorial X", "Editorial Y"], porTexto.Editoriales);

        var porEditorial = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?editorial=EDITORIAL%20Y");
        Assert.NotNull(porEditorial);
        Assert.Equal("Serie B", Assert.Single(porEditorial.Series).Titulo);
        Assert.Equal(1, porEditorial.Total);

        var sinCoincidencias = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            "/api/series?texto=no-existe");
        Assert.NotNull(sinCoincidencias);
        Assert.Empty(sinCoincidencias.Series);
        Assert.Equal(0, sinCoincidencias.Total);
        Assert.Equal(2, sinCoincidencias.TotalSeries);
    }

    [Fact]
    public async Task Lee_una_serie_por_identificador()
    {
        var cliente = factory.Cliente();
        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var esperada = Assert.Single(pagina!.Series, serie => serie.Titulo == "Serie A");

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
