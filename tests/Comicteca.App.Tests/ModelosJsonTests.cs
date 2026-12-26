using Comicteca.Client;

namespace Comicteca.App.Tests;

public sealed class ModelosJsonTests
{
    [Fact]
    public void La_peticion_de_estado_usa_camel_case_y_ambos_campos()
    {
        var json = JsonSerializer.Serialize(
            new PeticionEstadoCuenta(true, false),
            ContextoJson.Default.PeticionEstadoCuenta);

        Assert.Equal("""{"tengo":true,"leido":false}""", json);
        Assert.True(
            JsonSerializer.Deserialize(json, ContextoJson.Default.PeticionEstadoCuenta)!.Tengo);
    }

    [Fact]
    public void La_pagina_de_mi_coleccion_se_deserializa_con_los_tipos_del_contrato()
    {
        const string json = """
            {
              "grupos": [
                {
                  "obraId": "11111111-1111-1111-1111-111111111111",
                  "titulo": "Bleach",
                  "editorial": "Glénat",
                  "tengo": 2,
                  "leido": 1,
                  "total": 3
                }
              ],
              "pagina": 1,
              "porPagina": 24,
              "total": 1,
              "totalTengo": 2,
              "totalLeido": 1,
              "editoriales": ["Glénat"]
            }
            """;

        var pagina = JsonSerializer.Deserialize(json, ContextoJson.Default.PaginaDeMiColeccionDto);

        var grupo = Assert.Single(pagina!.Grupos);
        Assert.Equal("Bleach", grupo.Titulo);
        Assert.Equal("Glénat", grupo.Editorial);
        Assert.Equal(2, grupo.Tengo);
        Assert.Equal(1, grupo.Leido);
        Assert.Equal(3, grupo.Total);
        Assert.Equal(2, pagina.TotalTengo);
        Assert.Equal(1, pagina.TotalLeido);
        Assert.Equal(["Glénat"], pagina.Editoriales);
    }

    [Fact]
    public void La_ficha_con_estado_conserva_tengo_y_leido()
    {
        const string json = """
            {
              "id": "11111111-1111-1111-1111-111111111111",
              "obraId": "22222222-2222-2222-2222-222222222222",
              "titulo": "Bleach",
              "coleccionId": "33333333-3333-3333-3333-333333333333",
              "coleccion": "Bleach",
              "editorial": "Glénat",
              "numero": 1,
              "edicion": "Normal",
              "codigoEan": "9780306406157",
              "tengo": true,
              "leido": false
            }
            """;

        var ficha = JsonSerializer.Deserialize(json, ContextoJson.Default.FichaConEstadoDto)!;

        Assert.True(ficha.Tengo);
        Assert.False(ficha.Leido);
        Assert.Equal("Glénat · Tomo 1 · Normal · Bleach", MiColeccion.Detalle(ficha));
        Assert.Equal("Tomo 1 · Normal", MiColeccion.EtiquetaFicha(ficha));
        Assert.Equal("EAN/ISBN: 9780306406157", MiColeccion.Codigo(ficha));
    }

    [Fact]
    public void El_resumen_del_grupo_respeta_tengo_y_leido()
    {
        var baseDto = new GrupoMiColeccionDto(Guid.NewGuid(), "Bleach", "Glénat", 2, 0, 3);

        Assert.Equal("Tengo: 2 · de 3 en el catálogo", MiColeccion.ResumenGrupo(baseDto));
        Assert.Equal(
            "Tengo: 1 · Leído: 1 · de 2 en el catálogo",
            MiColeccion.ResumenGrupo(baseDto with { Tengo = 1, Leido = 1, Total = 2 }));
        Assert.Equal(
            "Leído: 1 · de 1 en el catálogo",
            MiColeccion.ResumenGrupo(baseDto with { Tengo = 0, Leido = 1, Total = 1 }));
        Assert.Equal(
            "Sin marcas · de 1 en el catálogo",
            MiColeccion.ResumenGrupo(baseDto with { Tengo = 0, Leido = 0, Total = 1 }));
    }

    [Fact]
    public void La_etiqueta_de_la_ficha_incluye_numero_y_edicion()
    {
        var ficha = new FichaConEstadoDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Serie",
            Guid.NewGuid(),
            "Serie",
            "Editorial",
            null,
            null,
            null,
            false,
            true);

        Assert.Equal("Tomo único", MiColeccion.EtiquetaFicha(ficha));
        Assert.Equal(MiColeccion.SinCodigo, MiColeccion.Codigo(ficha));
        Assert.Equal("Leído", MiColeccion.ResumenEstados(ficha));
        Assert.Equal(
            "Tomo 7 · Deluxe",
            MiColeccion.EtiquetaFicha(ficha with { Numero = 7, Edicion = "Deluxe" }));
        Assert.Equal("Tengo", MiColeccion.ResumenEstados(ficha with { Tengo = true, Leido = false }));
        Assert.Equal("Tengo · Leído", MiColeccion.ResumenEstados(ficha with { Tengo = true, Leido = true }));
        Assert.Equal("Sin marcas", MiColeccion.ResumenEstados(ficha with { Tengo = false, Leido = false }));
    }

    [Fact]
    public void El_listado_comparte_las_etiquetas_de_pagina_y_editorial()
    {
        var grupos = Enumerable.Range(1, 30)
            .Select(indice => new GrupoMiColeccionDto(
                Guid.NewGuid(),
                $"Obra {indice:D2}",
                indice <= 15 ? "Norma" : "Glénat",
                1,
                0,
                1))
            .ToList();

        Assert.Equal(2, Listado.TotalPaginas(30));
        Assert.Equal("1–24 de 30", Listado.Mostrando(30, 1));
        Assert.Equal("Todas las editoriales", Listado.TodasLasEditoriales);
        Assert.Equal(["Glénat", "Norma"], Listado.Editoriales(grupos.Select(grupo => grupo.Editorial)));
    }

    [Fact]
    public void Los_mensajes_de_error_de_cuenta_son_los_del_contrato()
    {
        Assert.Equal("Ese código no está en el catálogo.", MiColeccion.MensajeErrorCodigo(System.Net.HttpStatusCode.NotFound));
        Assert.Equal("La ficha ya no existe en el catálogo.", MiColeccion.MensajeErrorEstado(System.Net.HttpStatusCode.NotFound));
        Assert.Equal(MiColeccion.ErrorEstado, MiColeccion.MensajeErrorEstado(System.Net.HttpStatusCode.InternalServerError));
        Assert.Equal(Biblioteca.Titulo, "Catálogo");
    }
}
