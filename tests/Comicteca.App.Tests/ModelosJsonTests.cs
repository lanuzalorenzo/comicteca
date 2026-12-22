using Comicteca.Client;

namespace Comicteca.App.Tests;

public sealed class ModelosJsonTests
{
    [Fact]
    public void La_peticion_usa_camel_case_y_omite_los_nulos()
    {
        var sinFicha = JsonSerializer.Serialize(
            new PeticionTomo(null),
            ContextoJson.Default.PeticionTomo);
        Assert.Equal("{}", sinFicha);

        var fichaId = Guid.NewGuid();
        var conFicha = JsonSerializer.Serialize(
            new PeticionTomo(fichaId),
            ContextoJson.Default.PeticionTomo);

        Assert.Contains($"\"fichaBibliotecaId\":\"{fichaId}\"", conFicha, StringComparison.Ordinal);
        Assert.Equal(
            fichaId,
            JsonSerializer.Deserialize(conFicha, ContextoJson.Default.PeticionTomo)!.FichaBibliotecaId);
    }

    [Fact]
    public void La_pagina_se_deserializa_con_los_tipos_del_contrato()
    {
        const string json = """
            {
              "series": [
                {
                  "id": "11111111-1111-1111-1111-111111111111",
                  "titulo": "Serie",
                  "editorial": "Editorial",
                  "numeros": [1, null],
                  "tomos": [
                    {
                      "id": "22222222-2222-2222-2222-222222222222",
                      "numero": 1,
                      "edicion": "Normal",
                      "fichaBibliotecaId": "33333333-3333-3333-3333-333333333333",
                      "titulo": "Título de catálogo",
                      "editorial": "Editorial de catálogo",
                      "codigoEan": "9780306406157"
                    }
                  ]
                }
              ],
              "pagina": 1,
              "tamanoPagina": 24,
              "total": 1,
              "totalSeries": 1,
              "totalTomos": 2,
              "editoriales": ["Editorial"]
            }
            """;

        var pagina = JsonSerializer.Deserialize(json, ContextoJson.Default.PaginaDeSeriesDto);

        var serie = Assert.Single(pagina!.Series);
        Assert.Equal("Serie", serie.Titulo);
        Assert.Equal(2, serie.Total);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(1, tomo.Numero);
        Assert.Equal("Normal", tomo.Edicion);
        Assert.Equal(Guid.Parse("33333333-3333-3333-3333-333333333333"), tomo.FichaBibliotecaId);
        Assert.Equal("Título de catálogo", tomo.Titulo);
        Assert.Equal("Editorial de catálogo", tomo.Editorial);
        Assert.Equal("9780306406157", tomo.CodigoEan);
        Assert.Equal(1, pagina.Total);
        Assert.Equal(2, pagina.TotalTomos);
        Assert.Equal(["Editorial"], pagina.Editoriales);
    }

    [Fact]
    public void El_resumen_es_el_mismo_que_el_de_la_web()
    {
        Assert.Equal("Sin tomos", Formato.Texto(Serie([])));
        Assert.Equal("1 tomo", Formato.Texto(Serie([null])));
        Assert.Equal("2 tomos sin numerar", Formato.Texto(Serie([null, null])));
        Assert.Equal("1 tomo", Formato.Texto(Serie([4])));
        Assert.Equal("3 tomos · 1–3", Formato.Texto(Serie([1, 2, 3])));
        Assert.Equal("3 tomos: 1, 3, 5", Formato.Texto(Serie([1, 3, 5])));
        Assert.Equal("3 tomos", Formato.Texto(Serie([1, null, 3])));
    }

    [Fact]
    public void La_etiqueta_del_tomo_incluye_numero_y_edicion()
    {
        var unico = new TomoVista(new TomoDto(Guid.NewGuid(), null, null), "Serie");
        var conEdicion = new TomoVista(new TomoDto(Guid.NewGuid(), 7, "Deluxe"), "Serie");

        Assert.Equal("Tomo único", unico.Etiqueta);
        Assert.Equal("Tomo 7 · Deluxe", conEdicion.Etiqueta);
        Assert.Equal("Borrar Tomo 7 · Deluxe de Serie", conEdicion.DescripcionBorrado);
    }

    [Fact]
    public void El_listado_comparte_las_etiquetas_de_pagina_y_editorial()
    {
        var series = Enumerable.Range(1, 30)
            .Select(indice => new SerieDto(
                Guid.NewGuid(),
                $"Serie {indice:D2}",
                indice <= 15 ? "Norma" : "Glénat",
                [],
                []))
            .ToList();

        Assert.Equal(2, Listado.TotalPaginas(30));
        Assert.Equal("1–24 de 30", Listado.Mostrando(30, 1));
        Assert.Equal("Todas las editoriales", Listado.TodasLasEditoriales);
        Assert.Equal(["Glénat", "Norma"], Listado.Editoriales(series.Select(serie => serie.Editorial)));
    }

    private static SerieDto Serie(int?[] numeros) =>
        new(Guid.NewGuid(), "Serie", "Editorial", numeros, []);
}
