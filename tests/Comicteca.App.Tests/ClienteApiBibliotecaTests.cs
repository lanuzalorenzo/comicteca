using System.Net;
using System.Text.Json;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ClienteApiBibliotecaTests
{
    private static readonly Guid FichaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObraId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ColeccionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static ClienteApi Api(ServidorFalso servidor) =>
        new(new HttpClient(servidor) { BaseAddress = new Uri("https://api.example.test/") });

    private static string JsonFicha() => $$"""
        {
          "id": "{{FichaId}}",
          "obraId": "{{ObraId}}",
          "titulo": "Bleach",
          "coleccionId": "{{ColeccionId}}",
          "coleccion": "Bleach",
          "editorial": "Glénat",
          "numero": 1,
          "edicion": "Normal",
          "codigoEan": "9780306406157"
        }
        """;

    private static string JsonPagina() => $$"""
        {
          "fichas": [{{JsonFicha()}}],
          "pagina": 2,
          "porPagina": 24,
          "total": 1
        }
        """;

    [Fact]
    public async Task Lista_fichas_con_filtros_y_pagina_en_la_consulta()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPagina());

        var pagina = await Api(servidor).ListarBibliotecaAsync(
            new ConsultaDeFichasBiblioteca(
                Codigo: "9780306406157",
                Titulo: "Bleach",
                Coleccion: "Bleach",
                Editorial: "Glénat",
                Numero: 1,
                Pagina: 2));

        var ficha = Assert.Single(pagina.Fichas);
        Assert.Equal(FichaId, ficha.Id);
        Assert.Equal("Bleach", ficha.Titulo);
        Assert.Equal(2, pagina.Pagina);
        Assert.Equal(24, pagina.PorPagina);
        Assert.Equal(1, pagina.Total);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/biblioteca/fichas", peticion.Ruta);
        Assert.Contains("pagina=2", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("porPagina=24", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("codigo=9780306406157", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("titulo=Bleach", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("coleccion=Bleach", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("editorial=Gl%C3%A9nat", peticion.Consulta, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("numero=1", peticion.Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_404_al_listar_por_codigo_se_propaga_como_error_de_api()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.NotFound,
            """{ "mensaje": "Código inexistente." }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).ListarBibliotecaAsync(new ConsultaDeFichasBiblioteca(Codigo: "9780306406157")));

        Assert.Equal(404, excepcion.Estado);
        Assert.Equal("Código inexistente.", excepcion.Message);
    }

    [Fact]
    public async Task Lee_una_ficha_por_identificador()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonFicha());

        var ficha = await Api(servidor).ObtenerFichaBibliotecaAsync(FichaId);

        Assert.NotNull(ficha);
        Assert.Equal(FichaId, ficha!.Id);
        Assert.Equal("9780306406157", ficha.CodigoEan);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}", peticion.Ruta);
    }

    [Fact]
    public async Task Una_ficha_inexistente_devuelve_null()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}");

        var ficha = await Api(servidor).ObtenerFichaBibliotecaAsync(FichaId);

        Assert.Null(ficha);
    }

    [Fact]
    public async Task Crea_una_ficha_con_post()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.Created, JsonFicha());

        var ficha = await Api(servidor).CrearFichaBibliotecaAsync(
            new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 1, "Normal", "9780306406157"));

        Assert.Equal(FichaId, ficha.Id);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("POST", peticion.Metodo);
        Assert.Equal("/api/biblioteca/fichas", peticion.Ruta);
        using var cuerpo = JsonDocument.Parse(peticion.Cuerpo!);
        var raiz = cuerpo.RootElement;
        Assert.Equal("Bleach", raiz.GetProperty("coleccion").GetString());
        Assert.Equal("Bleach", raiz.GetProperty("titulo").GetString());
        Assert.Equal("Glénat", raiz.GetProperty("editorial").GetString());
        Assert.Equal(1, raiz.GetProperty("numero").GetInt32());
        Assert.Equal("Normal", raiz.GetProperty("edicion").GetString());
        Assert.Equal("9780306406157", raiz.GetProperty("codigoEan").GetString());
    }

    [Fact]
    public async Task Un_409_al_crear_expone_el_mensaje_del_servidor()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.Conflict,
            """{ "mensaje": "Ya existe una ficha con ese código." }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).CrearFichaBibliotecaAsync(
                new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 1, null, "9780306406157")));

        Assert.Equal(409, excepcion.Estado);
        Assert.Equal("Ya existe una ficha con ese código.", excepcion.Message);
    }

    [Fact]
    public async Task Un_400_de_problem_details_expone_los_errores_de_campo()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """
            {
              "title": "Validation failed",
              "errors": { "Titulo": ["El título es obligatorio."] }
            }
            """);

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).CrearFichaBibliotecaAsync(
                new PeticionFichaBiblioteca("Bleach", "", "Glénat", 1, null, null)));

        Assert.Equal(400, excepcion.Estado);
        Assert.Equal("El título es obligatorio.", excepcion.Message);
    }

    [Fact]
    public async Task Actualiza_una_ficha_con_put()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonFicha());

        var ficha = await Api(servidor).ActualizarFichaBibliotecaAsync(
            FichaId,
            new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 2, "Deluxe", null));

        Assert.Equal(FichaId, ficha.Id);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("PUT", peticion.Metodo);
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}", peticion.Ruta);
        Assert.Contains("\"numero\":2", peticion.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("\"edicion\":\"Deluxe\"", peticion.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_404_al_actualizar_es_error_de_api()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).ActualizarFichaBibliotecaAsync(
                FichaId,
                new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 1, null, null)));

        Assert.Equal(404, excepcion.Estado);
    }

    [Fact]
    public async Task Borra_una_ficha_con_delete()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NoContent);

        await Api(servidor).BorrarFichaBibliotecaAsync(FichaId);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("DELETE", peticion.Metodo);
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}", peticion.Ruta);
    }

    [Fact]
    public async Task Un_409_al_borrar_expone_el_conflicto()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.Conflict,
            """{ "mensaje": "La ficha está vinculada a un tomo heredado y no se puede borrar." }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).BorrarFichaBibliotecaAsync(FichaId));

        Assert.Equal(409, excepcion.Estado);
        Assert.Equal("La ficha está vinculada a un tomo heredado y no se puede borrar.", excepcion.Message);
    }

    [Fact]
    public async Task Importa_un_csv_crudo_como_text_csv()
    {
        const string csv = "Coleccion;Titulo;Editorial;Numero\nBleach;Bleach;Glénat;1\n";
        var servidor = new ServidorFalso((peticion, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = peticion,
                Content = new StringContent(
                    """{ "importada": true, "creadas": 1, "corregidas": 0, "errores": [] }""",
                    System.Text.Encoding.UTF8,
                    "application/json"),
            }));

        var resultado = await Api(servidor).ImportarBibliotecaAsync(csv);

        Assert.True(resultado.Importada);
        Assert.Equal(1, resultado.Creadas);
        Assert.Equal(0, resultado.Corregidas);
        Assert.Empty(resultado.Errores);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("POST", peticion.Metodo);
        Assert.Equal("/api/biblioteca/importacion", peticion.Ruta);
        Assert.Equal(csv, peticion.Cuerpo);
    }

    [Fact]
    public async Task Importar_envia_el_tipo_de_contenido_text_csv()
    {
        string? tipo = null;
        var servidor = new ServidorFalso(async (peticion, _) =>
        {
            tipo = peticion.Content?.Headers.ContentType?.MediaType;
            await Task.CompletedTask;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = peticion,
                Content = new StringContent(
                    """{ "importada": false, "creadas": 0, "corregidas": 0, "errores": [{ "fila": 2, "campo": "CodigoEan", "motivo": "Dígito de control inválido." }] }""",
                    System.Text.Encoding.UTF8,
                    "application/json"),
            };
        });

        var resultado = await Api(servidor).ImportarBibliotecaAsync("Coleccion;Titulo\nBleach;Bleach\n");

        Assert.Equal("text/csv", tipo);
        Assert.False(resultado.Importada);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
    }

    [Fact]
    public async Task Un_400_al_importar_es_error_de_api()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "mensaje": "El CSV no tiene cabecera válida." }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).ImportarBibliotecaAsync("basura"));

        Assert.Equal(400, excepcion.Estado);
        Assert.Equal("El CSV no tiene cabecera válida.", excepcion.Message);
    }

    [Fact]
    public async Task Importar_biblioteca_con_400_devuelve_errores_estructurados()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """
            {
              "errors": {
                "titulo": ["Fila 2: El título es obligatorio."],
                "codigoEan": ["Fila 3: Dígito de control inválido."]
              }
            }
            """);

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).ImportarBibliotecaAsync("basura"));

        Assert.Equal(400, excepcion.Estado);
        Assert.Equal(2, excepcion.Errores.Count);
        Assert.Contains(
            excepcion.Errores,
            error => error.Fila == 2
                && error.Campo == "Titulo"
                && error.Motivo == "El título es obligatorio.");
        Assert.Contains(
            excepcion.Errores,
            error => error.Fila == 3
                && error.Campo == "CodigoEan"
                && error.Motivo == "Dígito de control inválido.");
    }

    [Fact]
    public async Task Un_401_en_biblioteca_es_sesion_caducada()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");

        await Assert.ThrowsAsync<SesionCaducadaException>(() =>
            Api(servidor).ListarBibliotecaAsync(new ConsultaDeFichasBiblioteca()));
    }
}
