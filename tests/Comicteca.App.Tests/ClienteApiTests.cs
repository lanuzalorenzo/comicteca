using System.Net;
using System.Text.Json;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ClienteApiTests
{
    private static string JsonPaginaVacia() =>
        JsonSerializer.Serialize(PaginaDeSeriesDto.Vacia, ContextoJson.Default.PaginaDeSeriesDto);

    private static ClienteApi Api(ServidorFalso servidor, TimeSpan? timeout = null)
    {
        var http = new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(10),
        };

        return new ClienteApi(http);
    }

    [Fact]
    public async Task Lista_las_series_del_contrato()
    {
        var id = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            $$"""
            {
              "series": [{ "id": "{{id}}", "titulo": "Serie", "editorial": "Editorial", "numeros": [1], "tomos": [] }],
              "pagina": 1,
              "porPagina": 24,
              "total": 1,
              "totalSeries": 1,
              "totalTomos": 0,
              "editoriales": ["Editorial"]
            }
            """);

        var pagina = await Api(servidor).ListarAsync();

        Assert.Equal("Serie", Assert.Single(pagina.Series).Titulo);
        Assert.Equal(1, pagina.Total);
        Assert.Equal(["Editorial"], pagina.Editoriales);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/series", peticion.Ruta);
        Assert.Contains("pagina=1", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("porPagina=24", peticion.Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_listado_envia_pagina_y_filtros_en_la_consulta()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPaginaVacia());

        await Api(servidor).ListarAsync(2, "  bleach ", "Glénat");

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Contains("pagina=2", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("texto=bleach", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("editorial=Gl%C3%A9nat", peticion.Consulta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Lee_una_serie_por_identificador()
    {
        var id = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            $$"""
            { "id": "{{id}}", "titulo": "Serie", "editorial": "Editorial", "numeros": [1], "tomos": [] }
            """);

        var serie = await Api(servidor).ObtenerSerieAsync(id);

        Assert.Equal(id, serie?.Id);
        Assert.Equal($"/api/series/{id}", Assert.Single(servidor.Peticiones).Ruta);
    }

    [Fact]
    public async Task Una_serie_que_ya_no_existe_devuelve_null()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}");

        var serie = await Api(servidor).ObtenerSerieAsync(Guid.NewGuid());

        Assert.Null(serie);
    }

    [Fact]
    public async Task Un_401_es_sesion_caducada()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");

        await Assert.ThrowsAsync<SesionCaducadaException>(() => Api(servidor).ListarAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, 403, "No tienes permiso")]
    [InlineData(HttpStatusCode.Conflict, 409, "Ya existe")]
    [InlineData(HttpStatusCode.TooManyRequests, 429, "Demasiadas peticiones")]
    [InlineData(HttpStatusCode.InternalServerError, 500, "La API ha fallado")]
    public async Task Los_errores_devuelven_estado_y_mensaje(
        HttpStatusCode estado,
        int esperado,
        string fragmento)
    {
        var json = estado == HttpStatusCode.Conflict
            ? """{ "mensaje": "Ya existe una serie con ese título y editorial." }"""
            : "{}";
        var servidor = ServidorFalso.ConRespuesta(estado, json);

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarAsync());

        Assert.Equal(esperado, excepcion.Estado);
        Assert.Contains(fragmento, excepcion.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProblemDetails_con_errors_se_convierte_en_un_mensaje()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "errors": { "Titulo": ["El título es obligatorio."] } }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarAsync());

        Assert.Equal("El título es obligatorio.", excepcion.Message);
    }

    [Fact]
    public async Task Un_cuerpo_que_no_es_json_usa_el_codigo()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.BadGateway, "texto plano");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarAsync());

        Assert.Equal(502, excepcion.Estado);
        Assert.Contains("502", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Crear_serie_devuelve_el_id_y_envia_el_cuerpo()
    {
        var id = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.Created,
            JsonSerializer.Serialize(new RespuestaCreada(id), ContextoJson.Default.RespuestaCreada));

        var creada = await Api(servidor).CrearSerieAsync("Serie", "Editorial");

        Assert.Equal(id, creada);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("POST", peticion.Metodo);
        Assert.Contains("\"titulo\":\"Serie\"", peticion.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alta_y_baja_de_tomo_usan_la_ruta_de_la_serie()
    {
        var serieId = Guid.NewGuid();
        var tomoId = Guid.NewGuid();
        var servidor = new ServidorFalso((peticion, _) => peticion.Method == HttpMethod.Post
            ? Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.Created,
                JsonSerializer.Serialize(new RespuestaCreada(tomoId), ContextoJson.Default.RespuestaCreada)))
            : Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NoContent)));

        var api = Api(servidor);
        var fichaId = Guid.NewGuid();
        var creado = await api.AgregarTomoAsync(serieId, fichaId);
        await api.BorrarTomoAsync(serieId, tomoId);
        await api.BorrarSerieAsync(serieId);

        Assert.Equal(tomoId, creado);
        Assert.Equal($"/api/series/{serieId}/tomos", servidor.Peticiones[0].Ruta);
        Assert.Contains(
            $"\"fichaBibliotecaId\":\"{fichaId}\"",
            servidor.Peticiones[0].Cuerpo,
            StringComparison.Ordinal);
        Assert.Equal($"/api/series/{serieId}/tomos/{tomoId}", servidor.Peticiones[1].Ruta);
        Assert.Equal($"/api/series/{serieId}", servidor.Peticiones[2].Ruta);
    }

    [Fact]
    public async Task Un_timeout_se_traduce_en_408()
    {
        var servidor = new ServidorFalso(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia());
        });

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(
            () => Api(servidor, TimeSpan.FromMilliseconds(50)).ListarAsync());

        Assert.Equal(408, excepcion.Estado);
    }

    [Fact]
    public async Task La_cancelacion_del_llamante_no_se_convierte_en_error_de_API()
    {
        var servidor = new ServidorFalso(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia());
        });
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Api(servidor).ListarAsync(ct: cancelacion.Token));
    }

    [Fact]
    public async Task Un_fallo_de_red_se_traduce_en_estado_cero()
    {
        var servidor = new ServidorFalso((_, _) => throw new HttpRequestException("sin red"));

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarAsync());

        Assert.Equal(0, excepcion.Estado);
        Assert.Contains("No se pudo conectar", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_lista_vacia_no_es_un_error()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPaginaVacia());

        var pagina = await Api(servidor).ListarAsync();

        Assert.Empty(pagina.Series);
        Assert.Equal(0, pagina.Total);
    }

    [Fact]
    public async Task Una_baja_sin_cuerpo_termina_bien()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NoContent);
        var api = Api(servidor);

        await api.BorrarSerieAsync(Guid.NewGuid());
        await api.BorrarTomoAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.All(servidor.Peticiones, peticion => Assert.Equal("DELETE", peticion.Metodo));
    }

    [Fact]
    public async Task Los_errores_de_validacion_arrays_se_unen()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "errors": { "Titulo": ["El título es obligatorio.", "Máximo 200."] } }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarAsync());

        Assert.Equal("El título es obligatorio. Máximo 200.", excepcion.Message);
    }

    [Fact]
    public async Task La_respuesta_de_error_se_libera_si_se_cancela_su_lectura()
    {
        var contenido = new ContenidoCancelable();
        var respuesta = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = contenido,
        };
        var servidor = new ServidorFalso((_, _) => Task.FromResult(respuesta));
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Api(servidor).ListarAsync(ct: cancelacion.Token));

        Assert.True(contenido.Liberado);
    }

    private sealed class ContenidoCancelable : HttpContent
    {
        public bool Liberado { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.FromException(new InvalidOperationException("No debe leerse sin cancelación."));

        protected override Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            Liberado = true;
            base.Dispose(disposing);
        }
    }
}
