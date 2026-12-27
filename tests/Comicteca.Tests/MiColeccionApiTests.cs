using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class MiColeccionApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string EanManual = "9781234567897";
    private const string EanIsbn = "9780804429573";
    private static readonly string[] NombresDePagina = ["Alfa", "Beta", "Gamma"];

    [Fact]
    public async Task Sin_token_las_rutas_de_cuenta_y_catalogo_responden_unauthorized()
    {
        var anonimo = factory.Anonimo();

        var listado = await anonimo.GetAsync("/api/mi-coleccion");
        var obra = await anonimo.GetAsync($"/api/mi-coleccion/{Guid.NewGuid()}?editorial=X");
        var catalogo = await anonimo.GetAsync($"/api/catalogo/por-codigo/{EanManual}");
        var estado = await anonimo.PutAsJsonAsync(
            $"/api/cuenta/fichas/{Guid.NewGuid()}/estado",
            new { tengo = true, leido = false });

        Assert.Equal(HttpStatusCode.Unauthorized, listado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, obra.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, catalogo.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, estado.StatusCode);
    }

    [Fact]
    public async Task Mi_coleccion_agrupa_por_obra_y_editorial_y_refleja_los_estados_independientes()
    {
        var cliente = factory.Cliente();
        var identificador = Guid.NewGuid().ToString("N");
        var titulo = $"Obra Mi Coleccion {identificador}";
        var editorial = $"Editorial Mi Coleccion {identificador}";
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 1,
            edicion: "Rústica",
            titulo: titulo,
            editorial: editorial);

        var sinAsociacion = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString(identificador)}");
        Assert.NotNull(sinAsociacion);
        Assert.Equal(0, sinAsociacion.Total);
        Assert.Empty(sinAsociacion.Grupos);

        var alta = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false });
        Assert.Equal(HttpStatusCode.OK, alta.StatusCode);
        var estadoAlta = await alta.Content.ReadFromJsonAsync<EstadoCuentaDto>();
        Assert.Equal(new EstadoCuentaDto(true, false), estadoAlta);

        var conTengo = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString(identificador)}");
        Assert.NotNull(conTengo);
        Assert.Equal(1, conTengo.Total);
        var grupo = Assert.Single(conTengo.Grupos);
        Assert.Equal(titulo, grupo.Titulo);
        Assert.Equal(editorial, grupo.Editorial);
        Assert.Equal(1, grupo.Tengo);
        Assert.Equal(0, grupo.Leido);
        Assert.Equal(1, grupo.Total);
        Assert.Contains(editorial, conTengo.Editoriales);

        var soloLeido = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = true });
        Assert.Equal(HttpStatusCode.OK, soloLeido.StatusCode);
        Assert.Equal(
            new EstadoCuentaDto(false, true),
            await soloLeido.Content.ReadFromJsonAsync<EstadoCuentaDto>());

        var conLeido = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?editorial={Uri.EscapeDataString(editorial)}");
        Assert.NotNull(conLeido);
        var grupoLeido = Assert.Single(conLeido.Grupos);
        Assert.Equal(0, grupoLeido.Tengo);
        Assert.Equal(1, grupoLeido.Leido);

        var ambos = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = true });
        Assert.Equal(HttpStatusCode.OK, ambos.StatusCode);
        var conAmbos = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString(identificador)}");
        Assert.NotNull(conAmbos);
        var grupoAmbos = Assert.Single(conAmbos.Grupos);
        Assert.Equal(1, grupoAmbos.Tengo);
        Assert.Equal(1, grupoAmbos.Leido);

        var baja = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = false });
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        Assert.Equal(
            new EstadoCuentaDto(false, false),
            await baja.Content.ReadFromJsonAsync<EstadoCuentaDto>());
        Assert.Null(await factory.LeerAsociacionAsync(fichaId, ApiFactory.CuentaPermitida));

        var trasBaja = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString(identificador)}");
        Assert.NotNull(trasBaja);
        Assert.Equal(0, trasBaja.Total);
        Assert.Empty(trasBaja.Grupos);
    }

    [Fact]
    public async Task Mi_coleccion_pagina_y_filtra_por_texto_y_editorial()
    {
        var cliente = factory.Cliente();
        var identificador = Guid.NewGuid().ToString("N");
        var editorial = $"Editorial Paginada {identificador}";
        var basePagina = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>("/api/mi-coleccion?porPagina=1");
        Assert.NotNull(basePagina);
        var titulos = NombresDePagina
            .Select(nombre => $"Obra {nombre} {identificador}")
            .ToArray();

        foreach (var titulo in titulos)
        {
            var fichaId = await factory.CrearFichaBibliotecaAsync(
                numero: 1,
                titulo: titulo,
                editorial: editorial);
            var respuesta = await cliente.PutAsJsonAsync(
                $"/api/cuenta/fichas/{fichaId}/estado",
                new { tengo = true, leido = false });
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        }

        var primera = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?editorial={Uri.EscapeDataString(editorial)}&porPagina=2&pagina=1");
        Assert.NotNull(primera);
        Assert.Equal(3, primera.Total);
        Assert.Equal(2, primera.PorPagina);
        Assert.Equal(1, primera.Pagina);
        Assert.Equal(titulos[0], primera.Grupos[0].Titulo);
        Assert.Equal(titulos[1], primera.Grupos[1].Titulo);
        Assert.Contains(editorial, primera.Editoriales);
        Assert.Contains("Editorial X", primera.Editoriales);
        Assert.Equal(basePagina.TotalTengo + 3, primera.TotalTengo);
        Assert.Equal(basePagina.TotalLeido, primera.TotalLeido);

        var segunda = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?editorial={Uri.EscapeDataString(editorial)}&porPagina=2&pagina=2");
        Assert.NotNull(segunda);
        Assert.Equal(2, segunda.Pagina);
        Assert.Equal(titulos[2], Assert.Single(segunda.Grupos).Titulo);

        var fueraDeRango = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?editorial={Uri.EscapeDataString(editorial)}&porPagina=2&pagina=99");
        Assert.NotNull(fueraDeRango);
        Assert.Equal(2, fueraDeRango.Pagina);
        Assert.Single(fueraDeRango.Grupos);

        var porTexto = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString($"Beta {identificador}")}");
        Assert.NotNull(porTexto);
        Assert.Equal(1, porTexto.Total);
        Assert.Equal(titulos[1], Assert.Single(porTexto.Grupos).Titulo);
        Assert.Contains(editorial, porTexto.Editoriales);
        Assert.Contains("Editorial X", porTexto.Editoriales);

        var tope = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            "/api/mi-coleccion?porPagina=1000");
        Assert.NotNull(tope);
        Assert.Equal(100, tope.PorPagina);
    }

    [Fact]
    public async Task El_detalle_de_obra_muestra_todas_las_fichas_del_catalogo_con_sus_estados()
    {
        var cliente = factory.Cliente();
        var identificador = Guid.NewGuid().ToString("N");
        var titulo = $"Obra Detalle {identificador}";
        var editorial = $"Editorial Detalle {identificador}";
        var fichaUnoId = await factory.CrearFichaBibliotecaAsync(
            numero: 1,
            edicion: "Rústica",
            titulo: titulo,
            editorial: editorial);
        var fichaDosId = await factory.CrearFichaEnObraAsync(
            fichaUnoId,
            numero: 2,
            edicion: "Cartoné");

        var marcada = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaUnoId}/estado",
            new { tengo = false, leido = true });
        Assert.Equal(HttpStatusCode.OK, marcada.StatusCode);

        var baseFicha = await factory.LeerFichaBibliotecaAsync(fichaUnoId);
        var url = $"/api/mi-coleccion/{baseFicha.ObraId}?editorial={Uri.EscapeDataString(editorial)}";
        var obra = await cliente.GetFromJsonAsync<ObraMiColeccionDto>(url);
        Assert.NotNull(obra);
        Assert.Equal(baseFicha.ObraId, obra.ObraId);
        Assert.Equal(titulo, obra.Titulo);
        Assert.Equal(editorial, obra.Editorial);
        Assert.False(string.IsNullOrWhiteSpace(obra.Coleccion));
        Assert.Equal(2, obra.Fichas.Count);

        var fichaUno = obra.Fichas[0];
        Assert.Equal(fichaUnoId, fichaUno.Id);
        Assert.Equal(1, fichaUno.Numero);
        Assert.Equal("Rústica", fichaUno.Edicion);
        Assert.False(fichaUno.Tengo);
        Assert.True(fichaUno.Leido);

        var fichaDos = obra.Fichas[1];
        Assert.Equal(fichaDosId, fichaDos.Id);
        Assert.Equal(2, fichaDos.Numero);
        Assert.Equal("Cartoné", fichaDos.Edicion);
        Assert.False(fichaDos.Tengo);
        Assert.False(fichaDos.Leido);

        var sinEditorial = await cliente.GetAsync($"/api/mi-coleccion/{baseFicha.ObraId}");
        await AssertErrorAsync(sinEditorial, "editorial");

        var editorialVacia = await cliente.GetAsync($"/api/mi-coleccion/{baseFicha.ObraId}?editorial=%20");
        await AssertErrorAsync(editorialVacia, "editorial");

        var obraInexistente = await cliente.GetAsync(
            $"/api/mi-coleccion/{Guid.NewGuid()}?editorial={Uri.EscapeDataString(editorial)}");
        Assert.Equal(HttpStatusCode.NotFound, obraInexistente.StatusCode);

        var editorialInexistente = await cliente.GetAsync(
            $"/api/mi-coleccion/{baseFicha.ObraId}?editorial={Uri.EscapeDataString($"{editorial} otra")}");
        Assert.Equal(HttpStatusCode.NotFound, editorialInexistente.StatusCode);
    }

    [Fact]
    public async Task El_estado_rechaza_campos_ausentes_o_extra_y_ficha_inexistente()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1);

        var sinCampos = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { });
        await AssertErrorAsync(sinCampos, "tengo");
        var cuerpoSinCampos = await sinCampos.Content.ReadAsStringAsync();
        Assert.Contains("\"leido\"", cuerpoSinCampos, StringComparison.Ordinal);

        var sinLeido = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true });
        await AssertErrorAsync(sinLeido, "leido");

        var conExtra = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false, nota = "no" });
        await AssertErrorAsync(conExtra, "campos");
        Assert.Null(await factory.LeerAsociacionAsync(fichaId, ApiFactory.CuentaPermitida));

        var inexistente = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{Guid.NewGuid()}/estado",
            new { tengo = true, leido = false });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var bajaSinAsociacion = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = false });
        Assert.Equal(HttpStatusCode.OK, bajaSinAsociacion.StatusCode);
        Assert.Equal(
            new EstadoCuentaDto(false, false),
            await bajaSinAsociacion.Content.ReadFromJsonAsync<EstadoCuentaDto>());
        Assert.Equal(0, await factory.ContarAsociacionesAsync(fichaId));
    }

    [Fact]
    public async Task Catalogo_por_codigo_normaliza_isbn10_y_devuelve_los_estados_de_la_cuenta()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 3,
            edicion: "Cartoné",
            codigoEan: EanIsbn,
            titulo: $"Obra Catalogo Codigo {Guid.NewGuid():N}",
            editorial: $"Editorial Catalogo Codigo {Guid.NewGuid():N}");

        var inicial = await cliente.GetFromJsonAsync<FichaConEstadoDto>(
            "/api/catalogo/por-codigo/080442957x");
        Assert.NotNull(inicial);
        Assert.Equal(fichaId, inicial.Id);
        Assert.Equal(EanIsbn, inicial.CodigoEan);
        Assert.Equal(3, inicial.Numero);
        Assert.Equal("Cartoné", inicial.Edicion);
        Assert.False(inicial.Tengo);
        Assert.False(inicial.Leido);

        var conGuiones = await cliente.GetFromJsonAsync<FichaConEstadoDto>(
            "/api/catalogo/por-codigo/978-0-8044-2957-3");
        Assert.NotNull(conGuiones);
        Assert.Equal(fichaId, conGuiones.Id);

        var marcada = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = true });
        Assert.Equal(HttpStatusCode.OK, marcada.StatusCode);

        var conEstado = await cliente.GetFromJsonAsync<FichaConEstadoDto>(
            $"/api/catalogo/por-codigo/{EanIsbn}");
        Assert.NotNull(conEstado);
        Assert.False(conEstado.Tengo);
        Assert.True(conEstado.Leido);

        var invalido = await cliente.GetAsync("/api/catalogo/por-codigo/9780306406158");
        await AssertErrorAsync(invalido, "codigo");

        var inexistente = await cliente.GetAsync("/api/catalogo/por-codigo/9789876543217");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task Mi_coleccion_ignora_las_asociaciones_de_otra_cuenta()
    {
        var cliente = factory.Cliente();
        var identificador = Guid.NewGuid().ToString("N");
        var titulo = $"Obra Otra Cuenta {identificador}";
        var editorial = $"Editorial Otra Cuenta {identificador}";
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 1,
            codigoEan: EanManual,
            titulo: titulo,
            editorial: editorial);
        await factory.CrearAsociacionAsync(fichaId, "otra-cuenta", tengo: true, leido: false);

        var listado = await cliente.GetFromJsonAsync<PaginaDeMiColeccionDto>(
            $"/api/mi-coleccion?texto={Uri.EscapeDataString(identificador)}");
        Assert.NotNull(listado);
        Assert.Equal(0, listado.Total);
        Assert.Empty(listado.Grupos);

        var baseFicha = await factory.LeerFichaBibliotecaAsync(fichaId);
        var obra = await cliente.GetFromJsonAsync<ObraMiColeccionDto>(
            $"/api/mi-coleccion/{baseFicha.ObraId}?editorial={Uri.EscapeDataString(editorial)}");
        Assert.NotNull(obra);
        var ficha = Assert.Single(obra.Fichas);
        Assert.False(ficha.Tengo);
        Assert.False(ficha.Leido);

        var catalogo = await cliente.GetFromJsonAsync<FichaConEstadoDto>(
            $"/api/catalogo/por-codigo/{EanManual}");
        Assert.NotNull(catalogo);
        Assert.False(catalogo.Tengo);
        Assert.False(catalogo.Leido);

        var alta = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false });
        Assert.Equal(HttpStatusCode.OK, alta.StatusCode);
        Assert.Equal(2, await factory.ContarAsociacionesAsync(fichaId));

        var baja = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = false });
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        Assert.Null(await factory.LeerAsociacionAsync(fichaId, ApiFactory.CuentaPermitida));
        var otra = await factory.LeerAsociacionAsync(fichaId, "otra-cuenta");
        Assert.NotNull(otra);
        Assert.True(otra.Tengo);
        Assert.False(otra.Leido);
    }

    [Fact]
    public async Task Las_rutas_antiguas_de_coleccion_y_alta_libre_quedan_retiradas()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1);
        var antes = await factory.LeerFichaBibliotecaAsync(fichaId);
        var serieId = Guid.NewGuid();
        var tomoId = Guid.NewGuid();

        var peticiones = new[]
        {
            new HttpRequestMessage(HttpMethod.Get, "/api/series"),
            new HttpRequestMessage(HttpMethod.Get, $"/api/series/{serieId}"),
            new HttpRequestMessage(HttpMethod.Get, "/api/tomos/por-codigo/9780306406157"),
            new HttpRequestMessage(HttpMethod.Post, "/api/series")
            {
                Content = JsonContent.Create(new { titulo = "Serie retirada", editorial = "Editorial retirada" }),
            },
            new HttpRequestMessage(HttpMethod.Post, $"/api/series/{serieId}/tomos")
            {
                Content = JsonContent.Create(new { numero = 1, edicion = "Rústica" }),
            },
            new HttpRequestMessage(HttpMethod.Delete, $"/api/series/{serieId}"),
            new HttpRequestMessage(HttpMethod.Delete, $"/api/series/{serieId}/tomos/{tomoId}"),
            new HttpRequestMessage(HttpMethod.Post, $"/api/biblioteca/fichas/{fichaId}/coleccion"),
        };

        foreach (var peticion in peticiones)
        {
            var respuesta = await cliente.SendAsync(peticion);
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        }

        Assert.Null(await factory.LeerAsociacionAsync(fichaId, ApiFactory.CuentaPermitida));
        Assert.Equal(antes, await factory.LeerFichaBibliotecaAsync(fichaId));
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
