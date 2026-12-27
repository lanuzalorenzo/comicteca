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

    private static readonly DateTime FechaFuentes = new(2026, 12, 26, 10, 30, 0, DateTimeKind.Utc);

    private static FuenteExternaDto Fuente(
        string alias = "fuente-uno",
        bool activa = true,
        string estado = "correcta") =>
        new(
            alias,
            "api-json",
            activa,
            true,
            estado,
            FechaFuentes,
            FechaFuentes,
            null);

    private static EjecucionSincronizacionDto Ejecucion(
        Guid? id = null,
        string alias = "fuente-uno",
        int leidos = 5) =>
        new(
            id ?? Guid.NewGuid(),
            alias,
            FechaFuentes,
            FechaFuentes.AddSeconds(2),
            "correcta",
            leidos,
            2,
            1,
            0,
            0,
            0,
            null);

    private static ConflictoSincronizacionDto Conflicto(
        Guid? id = null,
        string estado = "pendiente") =>
        new(
            id ?? Guid.NewGuid(),
            "fuente-uno",
            "ext-1",
            "https://origen.example.test/producto/ext-1",
            "posibleDuplicado",
            estado,
            FichaId,
            [ObraId],
            "Coleccion Uno",
            "Obra Uno",
            "Editorial Uno",
            1,
            "Cartone",
            "9780306406157",
            FechaFuentes,
            null,
            null);

    private static MapeoExternoDto Mapeo(Guid? id = null) =>
        new(
            id ?? Guid.NewGuid(),
            FichaId,
            "fuente-uno",
            "ext-1",
            "https://origen.example.test/producto/ext-1",
            FechaFuentes,
            "abc123",
            false);

    [Fact]
    public async Task Listar_fuentes_lee_el_contrato_y_propaga_el_401()
    {
        var fuente = Fuente();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(new[] { fuente }, ContextoJson.Default.FuenteExternaDtoArray));

        var fuentes = await Api(servidor).ListarFuentesAsync();

        var leida = Assert.Single(fuentes);
        Assert.Equal(fuente, leida);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/fuentes", peticion.Ruta);

        var noAutorizado = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");
        await Assert.ThrowsAsync<SesionCaducadaException>(() => Api(noAutorizado).ListarFuentesAsync());
    }

    [Fact]
    public async Task Sincronizar_fuentes_envia_el_alias_y_lee_las_ejecuciones()
    {
        var ejecucion = Ejecucion();
        var resultado = new ResultadoSincronizacionDto([ejecucion]);
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(resultado, ContextoJson.Default.ResultadoSincronizacionDto));

        var leido = await Api(servidor).SincronizarFuentesAsync("fuente-uno");

        var unica = Assert.Single(leido.Ejecuciones);
        Assert.Equal(ejecucion.Id, unica.Id);
        Assert.Equal(5, unica.Leidos);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("POST", peticion.Metodo);
        Assert.Equal("/api/fuentes/sincronizar", peticion.Ruta);
        Assert.Equal("""{"alias":"fuente-uno"}""", peticion.Cuerpo);
    }

    [Fact]
    public async Task Sincronizar_sin_alias_envia_objeto_vacio_y_lee_cero_ejecuciones()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            """{ "ejecuciones": [] }""");

        var resultado = await Api(servidor).SincronizarFuentesAsync();

        Assert.Empty(resultado.Ejecuciones);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("{}", peticion.Cuerpo);
    }

    [Fact]
    public async Task Listar_ejecuciones_y_conflictos_construye_la_consulta()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/fuentes/ejecuciones")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(
                        new[] { Ejecucion(alias: "fuente-uno") },
                        ContextoJson.Default.EjecucionSincronizacionDtoArray)));
            }

            if (ruta == "/api/fuentes/conflictos")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(
                        new[] { Conflicto() },
                        ContextoJson.Default.ConflictoSincronizacionDtoArray)));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });

        var ejecuciones = await Api(servidor).ListarEjecucionesFuentesAsync("fuente uno", 5);
        var conflictos = await Api(servidor).ListarConflictosFuentesAsync("pendiente");

        Assert.Equal("fuente-uno", Assert.Single(ejecuciones).AliasFuente);
        Assert.Equal("ext-1", Assert.Single(conflictos).IdentificadorExterno);
        Assert.Equal(2, servidor.Peticiones.Count);
        Assert.Equal("/api/fuentes/ejecuciones", servidor.Peticiones[0].Ruta);
        Assert.Contains("alias=fuente%20uno", servidor.Peticiones[0].Consulta, StringComparison.Ordinal);
        Assert.Contains("limite=5", servidor.Peticiones[0].Consulta, StringComparison.Ordinal);
        Assert.Equal("/api/fuentes/conflictos", servidor.Peticiones[1].Ruta);
        Assert.Contains("estado=pendiente", servidor.Peticiones[1].Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resolver_conflicto_envia_accion_y_ficha_y_expone_el_409()
    {
        var conflictoId = Guid.NewGuid();
        var resuelto = Conflicto(conflictoId, "aplicado");
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(resuelto, ContextoJson.Default.ConflictoSincronizacionDto));

        var leido = await Api(servidor).ResolverConflictoFuenteAsync(conflictoId, "vincular", FichaId);

        Assert.Equal("aplicado", leido.Estado);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("POST", peticion.Metodo);
        Assert.Equal($"/api/fuentes/conflictos/{conflictoId}/resolver", peticion.Ruta);
        Assert.Equal($"{{\"accion\":\"vincular\",\"fichaId\":\"{FichaId}\"}}", peticion.Cuerpo);

        var choque = ServidorFalso.ConRespuesta(
            HttpStatusCode.Conflict,
            """{ "mensaje": "El conflicto ya está resuelto." }""");
        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(choque).ResolverConflictoFuenteAsync(conflictoId, "descartar"));
        Assert.Equal(409, excepcion.Estado);
        Assert.Equal("El conflicto ya está resuelto.", excepcion.Message);
    }

    [Fact]
    public async Task Retirar_mapeo_y_obtener_procedencia_incluyen_el_404_como_null()
    {
        var mapeo = Mapeo();
        var procedencia = new ProcedenciaFichaDto(FichaId, true, [mapeo], ["Titulo"]);
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (peticion.Method == HttpMethod.Delete && ruta == $"/api/fuentes/mapeos/{mapeo.Id}")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NoContent));
            }

            if (ruta == $"/api/biblioteca/fichas/{FichaId}/procedencia")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(procedencia, ContextoJson.Default.ProcedenciaFichaDto)));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });

        await Api(servidor).RetirarMapeoFuenteAsync(mapeo.Id);
        var leida = await Api(servidor).ObtenerProcedenciaAsync(FichaId);
        var inexistente = await Api(servidor).ObtenerProcedenciaAsync(ObraId);

        Assert.NotNull(leida);
        Assert.True(leida!.TieneCodigoEan);
        Assert.Equal(["Titulo"], leida.CamposCorregidos);
        Assert.Equal(mapeo.Id, Assert.Single(leida.Mapeos).Id);
        Assert.Null(inexistente);
        Assert.Equal(3, servidor.Peticiones.Count);
        Assert.Equal("DELETE", servidor.Peticiones[0].Metodo);
        Assert.Equal($"/api/fuentes/mapeos/{mapeo.Id}", servidor.Peticiones[0].Ruta);
        Assert.Equal("GET", servidor.Peticiones[1].Metodo);
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}/procedencia", servidor.Peticiones[1].Ruta);

        var noAutorizado = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");
        await Assert.ThrowsAsync<SesionCaducadaException>(() => Api(noAutorizado).RetirarMapeoFuenteAsync(mapeo.Id));
    }
}
