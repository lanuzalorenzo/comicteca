namespace Comicteca.Client.Tests;

public sealed class ListadoTests
{
    private static List<SerieDto> Series() =>
    [
        new(Guid.NewGuid(), "Astérix", "Salvat", [1], []),
        new(Guid.NewGuid(), "Daredevil", "Panini", [1], []),
        new(Guid.NewGuid(), "Daredevil", "Planeta", [1], []),
    ];

    [Fact]
    public void Editoriales_salen_ordenadas_y_sin_repetir()
    {
        Assert.Equal(["Panini", "Planeta", "Salvat"], Listado.Editoriales(Series()));
    }

    [Fact]
    public void Filtra_por_editorial_sin_distinguir_mayusculas()
    {
        var filtradas = Listado.Filtrar(Series(), null, "panini");

        Assert.Equal("Daredevil", Assert.Single(filtradas).Titulo);
    }

    [Fact]
    public void Filtra_por_texto_en_titulo_y_editorial()
    {
        Assert.Equal(2, Listado.Filtrar(Series(), "dare", null).Count);
        Assert.Single(Listado.Filtrar(Series(), "planeta", null));
    }

    [Fact]
    public void Pagina_de_24_y_total_de_paginas()
    {
        var series = Enumerable.Range(1, 25)
            .Select(numero => new SerieDto(Guid.NewGuid(), $"Serie {numero}", "Editorial", [1], []))
            .ToList();

        Assert.Equal(24, Listado.Pagina(series, 1).Count);
        Assert.Single(Listado.Pagina(series, 2));
        Assert.Equal(2, Listado.TotalPaginas(25));
        Assert.Equal(1, Listado.TotalPaginas(0));
    }

    [Fact]
    public void El_texto_de_mostrando_cuenta_el_rango()
    {
        Assert.Equal("0 series", Listado.Mostrando(0, 1));
        Assert.Equal("1–24 de 25", Listado.Mostrando(25, 1));
        Assert.Equal("25–25 de 25", Listado.Mostrando(25, 2));
    }
}
