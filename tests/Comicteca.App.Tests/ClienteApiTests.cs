using System.Net;
using System.Text.Json;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ClienteApiTests
{
    private static string JsonPaginaVacia() =>
        JsonSerializer.Serialize(PaginaDeMiColeccionDto.Vacia, ContextoJson.Default.PaginaDeMiColeccionDto);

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
    public async Task Lista_mi_coleccion_del_contrato()
    {
        var id = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            $$"""
            {
              "grupos": [{ "obraId": "{{id}}", "titulo": "Bleach", "editorial": "Glénat", "tengo": 1, "leido": 0, "total": 2 }],
              "pagina": 1,
              "porPagina": 24,
              "total": 1,
              "totalTengo": 1,
              "totalLeido": 0,
              "editoriales": ["Glénat"]
            }
            """);

        var pagina = await Api(servidor).ListarMiColeccionAsync();

        var grupo = Assert.Single(pagina.Grupos);
        Assert.Equal("Bleach", grupo.Titulo);
        Assert.Equal(1, grupo.Tengo);
        Assert.Equal(0, grupo.Leido);
        Assert.Equal(1, pagina.Total);
        Assert.Equal(["Glénat"], pagina.Editoriales);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/mi-coleccion", peticion.Ruta);
        Assert.Contains("pagina=1", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("porPagina=24", peticion.Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mi_coleccion_envia_pagina_y_filtros_en_la_consulta()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPaginaVacia());

        await Api(servidor).ListarMiColeccionAsync(2, "  bleach ", "Glénat");

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Contains("pagina=2", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("texto=bleach", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("editorial=Gl%C3%A9nat", peticion.Consulta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Lee_la_obra_con_su_editorial()
    {
        var obraId = Guid.NewGuid();
        var fichaId = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            $$"""
            {
              "obraId": "{{obraId}}",
              "titulo": "Bleach",
              "coleccionId": "{{Guid.NewGuid()}}",
              "coleccion": "Bleach",
              "editorial": "Glénat",
              "fichas": [
                {
                  "id": "{{fichaId}}",
                  "obraId": "{{obraId}}",
                  "titulo": "Bleach",
                  "coleccionId": "{{Guid.NewGuid()}}",
                  "coleccion": "Bleach",
                  "editorial": "Glénat",
                  "numero": 1,
                  "edicion": "Normal",
                  "codigoEan": "9780306406157",
                  "tengo": true,
                  "leido": false
                }
              ]
            }
            """);

        var obra = await Api(servidor).ObtenerObraMiColeccionAsync(obraId, " Glénat ");

        Assert.NotNull(obra);
        Assert.Equal("Bleach", obra!.Titulo);
        Assert.True(Assert.Single(obra.Fichas).Tengo);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal($"/api/mi-coleccion/{obraId}", peticion.Ruta);
        Assert.Contains("editorial=Gl%C3%A9nat", peticion.Consulta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Una_obra_que_ya_no_existe_devuelve_null()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}");

        var obra = await Api(servidor).ObtenerObraMiColeccionAsync(Guid.NewGuid(), "Glénat");

        Assert.Null(obra);
    }

    [Fact]
    public async Task Guarda_los_estados_de_la_ficha_con_put()
    {
        var fichaId = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            """{ "tengo": false, "leido": true }""");

        var estado = await Api(servidor).GuardarEstadoCuentaAsync(fichaId, false, true);

        Assert.False(estado.Tengo);
        Assert.True(estado.Leido);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("PUT", peticion.Metodo);
        Assert.Equal($"/api/cuenta/fichas/{fichaId}/estado", peticion.Ruta);
        Assert.Equal("""{"tengo":false,"leido":true}""", peticion.Cuerpo);
    }

    [Fact]
    public async Task Busca_la_ficha_en_el_catalogo_por_codigo()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            """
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
              "tengo": false,
              "leido": true
            }
            """);

        var ficha = await Api(servidor).BuscarFichaPorCodigoAsync("9780306406157");

        Assert.NotNull(ficha);
        Assert.Equal("Bleach", ficha!.Titulo);
        Assert.False(ficha.Tengo);
        Assert.True(ficha.Leido);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/catalogo/por-codigo/9780306406157", peticion.Ruta);
    }

    [Fact]
    public async Task Un_404_por_codigo_devuelve_null()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}");

        var ficha = await Api(servidor).BuscarFichaPorCodigoAsync("9780306406157");

        Assert.Null(ficha);
    }

    [Fact]
    public async Task Un_400_por_codigo_se_propaga_como_error_de_api()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "mensaje": "Código EAN inválido." }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() =>
            Api(servidor).BuscarFichaPorCodigoAsync("123"));

        Assert.Equal(400, excepcion.Estado);
    }

    [Fact]
    public async Task Un_401_es_sesion_caducada()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");

        await Assert.ThrowsAsync<SesionCaducadaException>(() => Api(servidor).ListarMiColeccionAsync());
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
            ? """{ "mensaje": "Ya existe una ficha con ese código." }"""
            : "{}";
        var servidor = ServidorFalso.ConRespuesta(estado, json);

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarMiColeccionAsync());

        Assert.Equal(esperado, excepcion.Estado);
        Assert.Contains(fragmento, excepcion.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProblemDetails_con_errors_se_convierte_en_un_mensaje()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "errors": { "Editorial": ["La editorial es obligatoria."] } }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarMiColeccionAsync());

        Assert.Equal("La editorial es obligatoria.", excepcion.Message);
    }

    [Fact]
    public async Task Un_cuerpo_que_no_es_json_usa_el_codigo()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.BadGateway, "texto plano");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarMiColeccionAsync());

        Assert.Equal(502, excepcion.Estado);
        Assert.Contains("502", excepcion.Message, StringComparison.Ordinal);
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
            () => Api(servidor, TimeSpan.FromMilliseconds(50)).ListarMiColeccionAsync());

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
            () => Api(servidor).ListarMiColeccionAsync(ct: cancelacion.Token));
    }

    [Fact]
    public async Task Un_fallo_de_red_se_traduce_en_estado_cero()
    {
        var servidor = new ServidorFalso((_, _) => throw new HttpRequestException("sin red"));

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarMiColeccionAsync());

        Assert.Equal(0, excepcion.Estado);
        Assert.Contains("No se pudo conectar", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_lista_vacia_no_es_un_error()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPaginaVacia());

        var pagina = await Api(servidor).ListarMiColeccionAsync();

        Assert.Empty(pagina.Grupos);
        Assert.Equal(0, pagina.Total);
    }

    [Fact]
    public async Task Los_errores_de_validacion_arrays_se_unen()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.BadRequest,
            """{ "errors": { "Titulo": ["El título es obligatorio.", "Máximo 200."] } }""");

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(() => Api(servidor).ListarMiColeccionAsync());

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
            () => Api(servidor).ListarMiColeccionAsync(ct: cancelacion.Token));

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
