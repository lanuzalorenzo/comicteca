using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comicteca.Api;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class EscrituraApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Crear_serie_devuelve_created_y_aparece_en_el_listado()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo = "Serie Nueva", editorial = "Editorial Z" });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);

        var creada = await respuesta.Content.ReadFromJsonAsync<RespuestaCreada>();
        Assert.NotNull(creada);
        Assert.Equal($"/api/series/{creada.Id}", respuesta.Headers.Location?.OriginalString);

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{creada.Id}");
        Assert.Equal("Serie Nueva", serie?.Titulo);

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        Assert.Contains(pagina!.Series, serie => serie.Titulo == "Serie Nueva");
    }

    [Fact]
    public async Task Crear_serie_duplicada_devuelve_conflict()
    {
        var cliente = factory.Cliente();
        var peticion = new { titulo = "Serie Duplicada", editorial = "Editorial Z" };

        await cliente.PostAsJsonAsync("/api/series", peticion);
        var respuesta = await cliente.PostAsJsonAsync("/api/series", peticion);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("", "Editorial Z")]
    [InlineData("   ", "Editorial Z")]
    [InlineData("Serie Válida", "")]
    [InlineData("Serie Válida", "   ")]
    public async Task Crear_serie_incompleta_devuelve_bad_request(string titulo, string editorial)
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync("/api/series", new { titulo, editorial });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Crear_serie_con_titulo_demasiado_largo_devuelve_bad_request()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo = new string('a', 201), editorial = "Editorial Z" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Crear_serie_con_editorial_demasiado_larga_devuelve_bad_request()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo = "Serie Válida", editorial = new string('a', 121) });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Agregar_tomo_sin_ficha_valida_devuelve_bad_request(string? fichaId)
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, $"Serie Sin Ficha {fichaId ?? "nula"}");
        var fichaBibliotecaId = fichaId is null ? (Guid?)null : Guid.Parse(fichaId);

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Borrar_serie_la_quita_del_listado()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Temporal");

        var respuesta = await cliente.DeleteAsync($"/api/series/{id}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        Assert.DoesNotContain(pagina!.Series, serie => serie.Id == id);
    }

    [Fact]
    public async Task Borrar_serie_inexistente_devuelve_not_found()
    {
        var cliente = factory.Cliente();

        var respuesta = await cliente.DeleteAsync($"/api/series/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Agregar_tomo_lo_incluye_en_la_serie()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Con Tomo");
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            3,
            "Cartoné",
            "9780306406157",
            "Obra de Catálogo",
            "Editorial de Catálogo");

        var fichaAntes = await factory.LeerFichaBibliotecaAsync(fichaId);

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId = fichaId });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(fichaAntes, await factory.LeerFichaBibliotecaAsync(fichaId));
        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var serie = Assert.Single(pagina!.Series, otra => otra.Id == id);
        Assert.Equal([3], serie.Numeros);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(3, tomo.Numero);
        Assert.Equal("Cartoné", tomo.Edicion);
        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Equal("Obra de Catálogo", tomo.Titulo);
        Assert.Equal("Editorial de Catálogo", tomo.Editorial);
        Assert.Equal("9780306406157", tomo.CodigoEan);
    }

    [Fact]
    public async Task Agregar_tomo_con_ficha_ya_vinculada_devuelve_conflict_con_mensaje_claro()
    {
        var cliente = factory.Cliente();
        var primeraSerie = await CrearAsync(cliente, "Serie Con Ficha Primera");
        var segundaSerie = await CrearAsync(cliente, "Serie Con Ficha Segunda");
        var fichaId = await factory.CrearFichaBibliotecaAsync(4, "Normal");

        var primera = await cliente.PostAsJsonAsync(
            $"/api/series/{primeraSerie}/tomos",
            new { fichaBibliotecaId = fichaId });
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        var segunda = await cliente.PostAsJsonAsync(
            $"/api/series/{segundaSerie}/tomos",
            new { fichaBibliotecaId = fichaId });

        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);
        var conflicto = await segunda.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(conflicto);
        Assert.Contains("ficha de Biblioteca", conflicto.Mensaje, StringComparison.Ordinal);
        Assert.Contains("vinculada", conflicto.Mensaje, StringComparison.Ordinal);

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var sinTomo = Assert.Single(pagina!.Series, serie => serie.Id == segundaSerie);
        Assert.Empty(sinTomo.Tomos);
    }

    [Fact]
    public async Task Agregar_tomo_a_serie_inexistente_devuelve_not_found()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, null);

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{Guid.NewGuid()}/tomos",
            new { fichaBibliotecaId = fichaId });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Agregar_tomo_con_ficha_inexistente_devuelve_not_found()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Con Ficha Inexistente");

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Agregar_tomo_con_codigo_duplicado_devuelve_conflict_con_mensaje_claro()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Con Código Duplicado");
        const string ean = "9783161484100";
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, "Rústica", ean);
        await factory.CrearTomoHeredadoConCodigoAsync(id, ean);

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId = fichaId });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var conflicto = await respuesta.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(conflicto);
        Assert.Contains("código EAN", conflicto.Mensaje, StringComparison.Ordinal);
        Assert.Contains("vinculado", conflicto.Mensaje, StringComparison.Ordinal);

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var serie = Assert.Single(pagina!.Series, otra => otra.Id == id);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Null(tomo.FichaBibliotecaId);
        Assert.Equal(ean, tomo.CodigoEan);
    }

    [Fact]
    public async Task Borrar_tomo_solo_quita_la_posesion_y_conserva_la_ficha()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Para Conservar Ficha");
        const string ean = "9780804429573";
        var fichaId = await factory.CrearFichaBibliotecaAsync(2, "Deluxe", ean);

        var creado = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId = fichaId });
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var tomoId = (await creado.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var respuesta = await cliente.DeleteAsync($"/api/series/{id}/tomos/{tomoId}");
        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{id}");
        Assert.NotNull(serie);
        Assert.Empty(serie.Tomos);

        var ficha = await cliente.GetFromJsonAsync<FichaBibliotecaDto>($"/api/biblioteca/fichas/{fichaId}");
        Assert.NotNull(ficha);
        Assert.Equal(fichaId, ficha.Id);
        Assert.Equal(2, ficha.Numero);
        Assert.Equal("Deluxe", ficha.Edicion);
        Assert.Equal(ean, ficha.CodigoEan);
    }

    [Fact]
    public async Task Borrar_tomo_lo_quita_de_la_serie()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Para Borrar Tomo");
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, null);

        var creado = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new { fichaBibliotecaId = fichaId });
        var tomoId = (await creado.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var respuesta = await cliente.DeleteAsync($"/api/series/{id}/tomos/{tomoId}");

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var serie = Assert.Single(pagina!.Series, otra => otra.Id == id);
        Assert.Empty(serie.Numeros);
    }

    [Fact]
    public async Task Borrar_tomo_inexistente_devuelve_not_found()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Sin Ese Tomo");

        var respuesta = await cliente.DeleteAsync($"/api/series/{id}/tomos/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // Prueba negativa de API3: el cuerpo solo aporta los campos declarados en
    // el contrato y el identificador lo genera el servidor, no el cliente.
    [Fact]
    public async Task Crear_serie_ignora_los_campos_fuera_del_contrato_y_el_id_del_cuerpo()
    {
        var cliente = factory.Cliente();
        var idAjeno = Guid.NewGuid();
        var titulo = "Serie Con Contrato Ajeno";

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/series",
            new
            {
                id = idAjeno,
                titulo,
                editorial = "Editorial Z",
                propietario = "otra-cuenta",
            });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creada = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(idAjeno, creada.GetProperty("id").GetGuid());

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>("/api/series");
        var serie = Assert.Single(pagina!.Series, otra => otra.Titulo == titulo);
        Assert.NotEqual(idAjeno, serie.Id);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("serieId")]
    [InlineData("numero")]
    [InlineData("edicion")]
    [InlineData("titulo")]
    [InlineData("editorial")]
    [InlineData("codigo")]
    [InlineData("codigoEan")]
    public async Task Agregar_tomo_con_campos_fuera_del_contrato_devuelve_bad_request(string campo)
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, $"Serie Con Campo {campo}");
        var fichaId = await factory.CrearFichaBibliotecaAsync(2, "Rústica");

        var cuerpo = new Dictionary<string, object?>
        {
            ["fichaBibliotecaId"] = fichaId,
            [campo] = campo is "numero" ? 9 : "valor ajeno",
        };

        var respuesta = await cliente.PostAsJsonAsync($"/api/series/{id}/tomos", cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var errores = documento.RootElement.GetProperty("errors").GetProperty("campos");
        Assert.Equal(JsonValueKind.Array, errores.ValueKind);
        Assert.Contains(campo, errores[0].GetString(), StringComparison.Ordinal);

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{id}");
        Assert.NotNull(serie);
        Assert.Empty(serie.Tomos);
    }

    [Fact]
    public async Task Agregar_tomo_rechaza_en_conjunto_los_campos_de_catalogo_y_codigo()
    {
        var cliente = factory.Cliente();
        var id = await CrearAsync(cliente, "Serie Con Catálogo Ajeno");
        var fichaId = await factory.CrearFichaBibliotecaAsync(2, "Rústica");

        var respuesta = await cliente.PostAsJsonAsync(
            $"/api/series/{id}/tomos",
            new
            {
                fichaBibliotecaId = fichaId,
                numero = 9,
                edicion = "Edición ajena",
                titulo = "Título libre",
                editorial = "Editorial libre",
                codigoEan = "9780306406157",
            });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var mensaje = documento.RootElement.GetProperty("errors").GetProperty("campos")[0].GetString();
        foreach (var campo in new[] { "numero", "edicion", "titulo", "editorial", "codigoEan" })
        {
            Assert.Contains(campo, mensaje, StringComparison.Ordinal);
        }

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{id}");
        Assert.NotNull(serie);
        Assert.Empty(serie.Tomos);
    }

    private static async Task<Guid> CrearAsync(HttpClient cliente, string titulo)
    {
        var respuesta = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo, editorial = "Editorial Z" });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        return cuerpo.GetProperty("id").GetGuid();
    }
}
