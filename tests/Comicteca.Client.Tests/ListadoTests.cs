namespace Comicteca.Client.Tests;

public sealed class ListadoTests
{
    private static string[] Editoriales() => ["Salvat", "Panini", "Planeta", "panini", " "];

    [Fact]
    public void Editoriales_salen_ordenadas_sin_repetir_y_sin_vacias()
    {
        Assert.Equal(["Panini", "Planeta", "Salvat"], Listado.Editoriales(Editoriales()));
    }

    [Fact]
    public void Las_opciones_de_editorial_llevan_la_entrada_de_todas()
    {
        Assert.Equal(
            ["Todas las editoriales", "Panini", "Planeta", "Salvat"],
            Listado.OpcionesDeEditorial(Editoriales()));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("Todas las editoriales", "")]
    [InlineData("  Panini ", "Panini")]
    public void La_editorial_para_la_consulta_quita_el_sentinel_y_recorta(string? editorial, string esperada)
    {
        Assert.Equal(esperada, Listado.EditorialParaConsulta(editorial));
    }

    [Fact]
    public void Total_de_paginas_con_elementos_por_pagina()
    {
        Assert.Equal(1, Listado.TotalPaginas(0));
        Assert.Equal(1, Listado.TotalPaginas(24));
        Assert.Equal(2, Listado.TotalPaginas(25));
        Assert.Equal(3, Listado.TotalPaginas(25, 10));
        Assert.Equal(2, Listado.TotalPaginas(25, 0));
    }

    [Fact]
    public void El_texto_de_mostrando_cuenta_el_rango()
    {
        Assert.Equal("0 series", Listado.Mostrando(0, 1));
        Assert.Equal("1–24 de 25", Listado.Mostrando(25, 1));
        Assert.Equal("25–25 de 25", Listado.Mostrando(25, 2));
        Assert.Equal("25–25 de 25", Listado.Mostrando(25, 99));
    }

    [Fact]
    public void La_ruta_de_mi_coleccion_lleva_pagina_por_pagina_y_filtros_escapados()
    {
        Assert.Equal(
            "api/mi-coleccion?pagina=2&porPagina=24&texto=bleach%20%26%20m%C3%A1s&editorial=Gl%C3%A9nat",
            ApiRutas.MiColeccion(2, "  bleach & más ", " Glénat "));
    }

    [Fact]
    public void La_ruta_de_mi_coleccion_normaliza_pagina_y_por_pagina_y_omite_filtros_vacios()
    {
        Assert.Equal(
            "api/mi-coleccion?pagina=1&porPagina=100",
            ApiRutas.MiColeccion(0, "   ", null, 999));
    }

    [Fact]
    public void Las_rutas_de_obra_cuenta_y_catalogo_por_codigo_escapan_valores()
    {
        var obra = Guid.NewGuid();
        Assert.Equal($"api/mi-coleccion/{obra}?editorial=Gl%C3%A9nat", ApiRutas.ObraMiColeccion(obra, " Glénat "));

        var ficha = Guid.NewGuid();
        Assert.Equal($"api/cuenta/fichas/{ficha}/estado", ApiRutas.CuentaFichaEstado(ficha));
        Assert.Equal("api/catalogo/por-codigo/978%200306406157", ApiRutas.CatalogoPorCodigo("978 0306406157"));
        Assert.Equal("api/catalogo", ApiRutas.Catalogo);
        Assert.Equal("api/cuenta", ApiRutas.Cuenta);
    }
}
