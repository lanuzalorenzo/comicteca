using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDelListadoTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void La_pagina_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var idSerie = Guid.NewGuid();
        var idTomo = Guid.NewGuid();
        var idFicha = Guid.NewGuid();
        var servidor = new Aplicacion.PaginaDeSeriesDto(
            [
                new Aplicacion.SerieDto(
                    idSerie,
                    "Óxido",
                    "Cómic Nova",
                    [1],
                    [new Aplicacion.TomoDto(
                        idTomo,
                        1,
                        "Rústica",
                        idFicha,
                        "Título de catálogo",
                        "Cómic Nova",
                        "9780306406157")]),
            ],
            1,
            24,
            1,
            1,
            1,
            ["Cómic Nova"]);

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.PaginaDeSeriesDto);

        Assert.NotNull(cliente);
        Assert.Equal(1, cliente.Pagina);
        Assert.Equal(24, cliente.TamanoPagina);
        Assert.Equal(1, cliente.Total);
        Assert.Equal(1, cliente.TotalSeries);
        Assert.Equal(1, cliente.TotalTomos);
        Assert.Equal(["Cómic Nova"], cliente.Editoriales);
        var serie = Assert.Single(cliente.Series);
        Assert.Equal(idSerie, serie.Id);
        Assert.Equal("Óxido", serie.Titulo);
        Assert.Equal([1], serie.Numeros);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(idTomo, tomo.Id);
        Assert.Equal(1, tomo.Numero);
        Assert.Equal("Rústica", tomo.Edicion);
        Assert.Equal(idFicha, tomo.FichaBibliotecaId);
        Assert.Equal("Título de catálogo", tomo.Titulo);
        Assert.Equal("Cómic Nova", tomo.Editorial);
        Assert.Equal("9780306406157", tomo.CodigoEan);
    }
}
