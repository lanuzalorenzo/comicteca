using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.Tests;

public sealed class BibliotecaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string EanIsbn = "9780804429573";
    private const string EanExistente = "9780306406157";
    private const string EanCombinado = "9780131103627";

    [Fact]
    public async Task Ficha_por_identificador_devuelve_200_y_404_si_no_existe()
    {
        var cliente = factory.Cliente();
        var esperada = await CrearFichaAsync(
            titulo: "Obra Ficha Biblioteca",
            coleccion: "Colección Ficha Biblioteca",
            editorial: "Editorial Ficha",
            numero: 3,
            edicion: "Rústica",
            codigoEan: EanExistente);

        var respuesta = await cliente.GetAsync($"/api/biblioteca/fichas/{esperada.Id}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var ficha = await respuesta.Content.ReadFromJsonAsync<FichaBibliotecaDto>();
        Assert.Equal(esperada, ficha);

        var inexistente = await cliente.GetAsync($"/api/biblioteca/fichas/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task Busca_por_codigo_normalizado_y_acepta_isbn10_con_x_minuscula()
    {
        var cliente = factory.Cliente();
        var esperada = await CrearFichaAsync(
            titulo: "Obra Código Biblioteca",
            coleccion: "Colección Código Biblioteca",
            editorial: "Editorial Código",
            numero: 4,
            edicion: "Cartoné",
            codigoEan: EanIsbn);

        foreach (var codigo in new[] { "978-0-8044-2957-3", "080442957x" })
        {
            var pagina = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
                $"/api/biblioteca/fichas?codigo={Uri.EscapeDataString(codigo)}");

            Assert.NotNull(pagina);
            Assert.Equal(1, pagina.Total);
            Assert.Equal(esperada, Assert.Single(pagina.Fichas));
        }
    }

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("978-0306406158")]
    [InlineData("0306406153")]
    [InlineData("12345")]
    [InlineData("no-es-un-codigo")]
    [InlineData("")]
    public async Task Codigo_invalido_devuelve_400_con_motivo(string codigo)
    {
        var respuesta = await factory.Cliente().GetAsync(
            $"/api/biblioteca/fichas?codigo={Uri.EscapeDataString(codigo)}");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        await AssertErrorAsync(respuesta, "codigo");
    }

    [Fact]
    public async Task Codigo_valido_inexistente_devuelve_404()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.GetAsync("/api/biblioteca/fichas?codigo=9783161484100");
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);

        var combinada = await cliente.GetAsync(
            "/api/biblioteca/fichas?codigo=9783161484100&titulo=No%20existe");
        Assert.Equal(HttpStatusCode.NotFound, combinada.StatusCode);
    }

    [Fact]
    public async Task Codigo_existente_con_filtro_combinado_sin_resultados_devuelve_200_vacio()
    {
        var cliente = factory.Cliente();
        _ = await CrearFichaAsync(
            titulo: "Obra Código Combinado",
            coleccion: "Colección Código Combinado",
            editorial: "Editorial Código Combinado",
            numero: 5,
            edicion: "Rústica",
            codigoEan: EanCombinado);

        var respuesta = await cliente.GetAsync(
            $"/api/biblioteca/fichas?codigo={EanCombinado}&titulo={Uri.EscapeDataString("No coincide")}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var pagina = await respuesta.Content.ReadFromJsonAsync<PaginaDeFichasBibliotecaDto>();
        Assert.NotNull(pagina);
        Assert.Equal(0, pagina.Total);
        Assert.Empty(pagina.Fichas);
    }

    [Fact]
    public async Task Busca_por_titulo_coleccion_editorial_y_numero_sin_distinguir_mayusculas()
    {
        var cliente = factory.Cliente();
        var primera = await CrearFichaAsync(
            titulo: "Óxido de Biblioteca",
            coleccion: "Colección Búsqueda Única",
            editorial: "Editorial Alba",
            numero: 731,
            edicion: "Rústica");
        var segunda = await CrearFichaAsync(
            titulo: "Segunda Obra de Biblioteca",
            coleccion: "Colección Búsqueda Única",
            editorial: "Editorial Bruma",
            numero: 732,
            edicion: "Cartoné");

        var porTitulo = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            "/api/biblioteca/fichas?titulo=%C3%93XIDO");
        Assert.NotNull(porTitulo);
        Assert.Equal(primera, Assert.Single(porTitulo.Fichas));

        var porColeccion = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString("colección búsqueda única")}");
        Assert.NotNull(porColeccion);
        Assert.Equal(2, porColeccion.Total);
        Assert.Equal(
            new[] { primera.Id, segunda.Id }.Order().ToArray(),
            porColeccion.Fichas.Select(ficha => ficha.Id).Order().ToArray());

        var porEditorial = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            "/api/biblioteca/fichas?editorial=alba");
        Assert.NotNull(porEditorial);
        Assert.Equal(primera, Assert.Single(porEditorial.Fichas));

        var porNumero = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            "/api/biblioteca/fichas?numero=732");
        Assert.NotNull(porNumero);
        Assert.Equal(segunda, Assert.Single(porNumero.Fichas));

        var combinada = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString("Colección Búsqueda Única")}&editorial=bruma");
        Assert.NotNull(combinada);
        Assert.Equal(segunda, Assert.Single(combinada.Fichas));
    }

    [Fact]
    public async Task Paginacion_y_por_pagina_se_normalizan_y_ajustan_como_el_listado()
    {
        var cliente = factory.Cliente();
        var coleccion = $"Colección Paginación {Guid.NewGuid():N}";
        var fichas = new List<FichaBibliotecaDto>();
        foreach (var (titulo, numero) in new[]
                 {
                     ("Página A", 801),
                     ("Página B", 802),
                     ("Página C", 803),
                 })
        {
            fichas.Add(await CrearFichaAsync(
                titulo: titulo,
                coleccion: coleccion,
                editorial: "Editorial Página",
                numero: numero));
        }

        var normalizada = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString(coleccion)}&pagina=0&porPagina=999");
        Assert.NotNull(normalizada);
        Assert.Equal(1, normalizada.Pagina);
        Assert.Equal(100, normalizada.PorPagina);
        Assert.Equal(3, normalizada.Total);
        Assert.Equal(3, normalizada.Fichas.Count);

        var porPaginaPorDefecto = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString(coleccion)}&porPagina=0");
        Assert.NotNull(porPaginaPorDefecto);
        Assert.Equal(24, porPaginaPorDefecto.PorPagina);

        var primera = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString(coleccion)}&pagina=1&porPagina=2");
        Assert.NotNull(primera);
        Assert.Equal(1, primera.Pagina);
        Assert.Equal(2, primera.PorPagina);
        Assert.Equal(3, primera.Total);
        Assert.Equal([fichas[0].Id, fichas[1].Id], primera.Fichas.Select(ficha => ficha.Id));

        var fueraDeRango = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?coleccion={Uri.EscapeDataString(coleccion)}&pagina=99&porPagina=2");
        Assert.NotNull(fueraDeRango);
        Assert.Equal(2, fueraDeRango.Pagina);
        Assert.Equal(fichas[2].Id, Assert.Single(fueraDeRango.Fichas).Id);
    }

    [Fact]
    public async Task Parametros_invalidos_devuelven_400_con_motivo()
    {
        var cliente = factory.Cliente();

        await AssertErrorAsync(
            await cliente.GetAsync("/api/biblioteca/fichas?numero=0"),
            "numero");
        await AssertErrorAsync(
            await cliente.GetAsync("/api/biblioteca/fichas?numero=-3"),
            "numero");
        await AssertErrorAsync(
            await cliente.GetAsync($"/api/biblioteca/fichas?titulo={new string('a', ObraBiblioteca.TituloMaximo + 1)}"),
            "titulo");
        await AssertErrorAsync(
            await cliente.GetAsync($"/api/biblioteca/fichas?coleccion={new string('c', ColeccionBiblioteca.NombreMaximo + 1)}"),
            "coleccion");
        await AssertErrorAsync(
            await cliente.GetAsync($"/api/biblioteca/fichas?editorial={new string('e', FichaBiblioteca.EditorialMaxima + 1)}"),
            "editorial");
    }

    [Fact]
    public async Task La_lectura_de_la_biblioteca_exige_autenticacion()
    {
        var anonimo = factory.Anonimo();

        var listado = await anonimo.GetAsync("/api/biblioteca/fichas");
        var ficha = await anonimo.GetAsync($"/api/biblioteca/fichas/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, listado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ficha.StatusCode);
    }

    private async Task<FichaBibliotecaDto> CrearFichaAsync(
        string titulo,
        string coleccion,
        string editorial,
        int? numero = null,
        string? edicion = null,
        string? codigoEan = null)
    {
        _ = factory.Services;
        using var ambito = factory.Services.CreateScope();
        var db = ambito.ServiceProvider.GetRequiredService<ComictecaDbContext>();
        var biblioteca = new Biblioteca();
        var coleccionEntidad = biblioteca.AgregarColeccion(Guid.NewGuid(), coleccion);
        var obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccionEntidad.Id, titulo);
        var ficha = biblioteca.AgregarFicha(
            Guid.NewGuid(),
            obra.Id,
            editorial,
            numero,
            edicion,
            codigoEan is null ? null : new CodigoEan(codigoEan));

        db.ColeccionesBiblioteca.Add(coleccionEntidad);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();

        return new FichaBibliotecaDto(
            ficha.Id,
            obra.Id,
            obra.Titulo,
            coleccionEntidad.Id,
            coleccionEntidad.Nombre,
            ficha.Editorial,
            ficha.Numero,
            ficha.Edicion,
            ficha.CodigoEan?.Valor);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage respuesta, string campo)
    {
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await respuesta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var errores = documento.RootElement.GetProperty("errors").GetProperty(campo);
        Assert.Equal(JsonValueKind.Array, errores.ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(errores[0].GetString()));
    }
}
