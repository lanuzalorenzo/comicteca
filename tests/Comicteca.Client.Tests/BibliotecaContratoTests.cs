namespace Comicteca.Client.Tests;

public sealed class BibliotecaContratoTests
{
    [Fact]
    public void Las_rutas_de_biblioteca_escapan_filtros_y_normalizan_pagina_y_tamano()
    {
        Assert.Equal("api/biblioteca/fichas", ApiRutas.Biblioteca);
        Assert.Equal("api/biblioteca/importacion", ApiRutas.BibliotecaImportacion);

        var id = Guid.NewGuid();
        Assert.Equal($"api/biblioteca/fichas/{id}", ApiRutas.BibliotecaFicha(id));
        Assert.Equal($"api/biblioteca/fichas/{id}/coleccion", ApiRutas.BibliotecaFichaColeccion(id));

        var ruta = ApiRutas.BibliotecaFichas(
            0,
            "978 0306406157",
            "  óxido & más ",
            "Colección",
            "Glénat",
            2,
            999);
        Assert.Equal(
            "api/biblioteca/fichas?pagina=1&porPagina=100&codigo=978%200306406157&titulo=%C3%B3xido%20%26%20m%C3%A1s&coleccion=Colecci%C3%B3n&editorial=Gl%C3%A9nat&numero=2",
            ruta);

        var consulta = new ConsultaDeFichasBiblioteca(Codigo: "9780306406157", Pagina: 2);
        Assert.Equal(
            "api/biblioteca/fichas?pagina=2&porPagina=24&codigo=9780306406157",
            ApiRutas.BibliotecaFichas(consulta));
    }

    [Fact]
    public void Validar_ficha_biblioteca_cubre_obligatorios_longitudes_y_numero()
    {
        Assert.Equal("La colección es obligatoria.", Validacion.ValidarFichaBiblioteca(null, "T", "E", null, null));
        Assert.Equal("El título es obligatorio.", Validacion.ValidarFichaBiblioteca("C", " ", "E", null, null));
        Assert.Equal("La editorial es obligatoria.", Validacion.ValidarFichaBiblioteca("C", "T", "", null, null));
        Assert.Equal(
            $"La colección no puede superar los {Validacion.ColeccionMaxima} caracteres.",
            Validacion.ValidarFichaBiblioteca(new string('c', Validacion.ColeccionMaxima + 1), "T", "E", null, null));
        Assert.Equal(
            $"La edición no puede superar los {Validacion.EdicionMaxima} caracteres.",
            Validacion.ValidarFichaBiblioteca("C", "T", "E", null, new string('e', Validacion.EdicionMaxima + 1)));
        Assert.Equal("El número debe ser un entero positivo o quedar vacío.", Validacion.ValidarFichaBiblioteca("C", "T", "E", 0, null));
        Assert.Null(Validacion.ValidarFichaBiblioteca("C", "T", "E", 2, "Rústica"));
    }

    [Fact]
    public void Los_mensajes_de_biblioteca_y_alta_son_estables()
    {
        var ficha = new FichaBibliotecaDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Obra",
            Guid.NewGuid(),
            "Colección",
            "Editorial",
            3,
            "Rústica",
            "9780306406157");

        Assert.Equal("Tomo 3 · Rústica", Biblioteca.Etiqueta(ficha));
        Assert.Equal("Editorial · Tomo 3 · Rústica · Colección", Biblioteca.Detalle(ficha));
        Assert.Equal("EAN/ISBN: 9780306406157", Biblioteca.Codigo(ficha));
        Assert.Contains("9780306406157", Biblioteca.FaltaEnBiblioteca("9780306406157"), StringComparison.Ordinal);
        Assert.Equal(
            "La ficha ya está vinculada a otro tomo de la colección.",
            AltaBiblioteca.MensajeErrorAlta(System.Net.HttpStatusCode.Conflict));
    }
}
