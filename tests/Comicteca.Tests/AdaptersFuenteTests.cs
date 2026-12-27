using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas de adaptadores genéricos por formato y del descargador HTTP acotado,
/// con fixtures sintéticos y un manejador falso: sin red, sin fuentes reales.
/// </summary>
public sealed class AdaptersFuenteTests
{
    private const string UrlBase = "https://origen.example.test/api";

    private static FuenteExternaConfig Fuente(
        FormatoFuenteExterna formato,
        string url = UrlBase,
        string? rutaElementos = null,
        string? patron = null,
        string? patronUrl = null,
        int maximoElementos = 200,
        string? token = null,
        int maximoBytes = 2_000_000,
        IDictionary<string, string>? campos = null) =>
        new(
            "fuente-uno",
            ProcedenciaTextos.De(formato),
            formato,
            url,
            Token: token,
            MaximoBytes: maximoBytes,
            RutaElementos: rutaElementos,
            Patron: patron,
            PatronUrl: patronUrl,
            MaximoElementos: maximoElementos,
            Campos: campos is null
                ? null
                : new Dictionary<string, string>(campos, StringComparer.OrdinalIgnoreCase));

    private sealed class DescargadorFalso : IDescargadorFuente
    {
        private readonly Dictionary<string, DescargaFuente> _respuestas = new(StringComparer.Ordinal);

        public List<Uri> UrlPedidas { get; } = [];

        public DescargadorFalso Con(string url, string contenido, string tipo = "application/json")
        {
            var uri = new Uri(url);
            _respuestas[url] = new DescargaFuente(contenido, tipo, uri);
            return this;
        }

        public Task<DescargaFuente> DescargarAsync(
            Uri url,
            FuenteExternaConfig fuente,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            UrlPedidas.Add(url);
            return _respuestas.TryGetValue(url.ToString(), out var descarga)
                ? Task.FromResult(descarga)
                : throw new InvalidOperationException($"URL no preparada en la prueba: {url}");
        }
    }

    [Fact]
    public async Task ApiJson_lee_la_lista_con_ruta_campos_y_url_relativa()
    {
        const string url = "https://origen.example.test/api/catalogo";
        const string contenido = """
            {
              "datos": {
                "items": [
                  {
                    "id": 17,
                    "nombre": "Obra Sintética",
                    "enlace": "/producto/17",
                    "coleccion": "Colección",
                    "editorial": "Editorial",
                    "numero": 2,
                    "edicion": "Rústica",
                    "codigo": "978-0-306-40615-7"
                  }
                ]
              }
            }
            """;
        var descargador = new DescargadorFalso().Con(url, contenido);
        var fuente = Fuente(
            FormatoFuenteExterna.ApiJson,
            url,
            rutaElementos: "datos.items",
            campos: new Dictionary<string, string>
            {
                ["identificador"] = "id",
                ["titulo"] = "nombre",
                ["url"] = "enlace",
            });

        var propuestas = await new ApiJsonAdaptadorFuente().LeerAsync(fuente, descargador);

        var propuesta = Assert.Single(propuestas);
        Assert.Equal("17", propuesta.Identificador);
        Assert.Equal("https://origen.example.test/producto/17", propuesta.Url);
        Assert.Equal("Colección", propuesta.Coleccion);
        Assert.Equal("Obra Sintética", propuesta.Titulo);
        Assert.Equal("Editorial", propuesta.Editorial);
        Assert.Equal("2", propuesta.Numero);
        Assert.Equal("Rústica", propuesta.Edicion);
        Assert.Equal("978-0-306-40615-7", propuesta.Codigo);
        Assert.Equal(url, Assert.Single(descargador.UrlPedidas).ToString());
    }

    [Fact]
    public async Task FeedJson_acepta_lista_raiz_respeta_maximo_y_omite_elementos_no_objeto()
    {
        const string url = "https://origen.example.test/feed.json";
        const string contenido = """
            [
              "texto",
              { "identificador": "a", "titulo": "Uno" },
              { "identificador": "b", "titulo": "Dos" }
            ]
            """;
        var descargador = new DescargadorFalso().Con(url, contenido);
        var fuente = Fuente(FormatoFuenteExterna.FeedJson, url, maximoElementos: 2);

        var propuestas = await new FeedJsonAdaptadorFuente().LeerAsync(fuente, descargador);

        Assert.Equal(2, propuestas.Count);
        Assert.Equal(["a", "b"], propuestas.Select(propuesta => propuesta.Identificador));
    }

    [Theory]
    [InlineData("{ no es json")]
    [InlineData("{\"datos\": {}}")]
    [InlineData("[1, 2]")]
    public async Task Adaptadores_json_rechazan_respuestas_invalidas_sin_exponer_el_cuerpo(string contenido)
    {
        const string url = "https://origen.example.test/feed.json";
        var descargador = new DescargadorFalso().Con(url, contenido);
        var fuente = Fuente(FormatoFuenteExterna.ApiJson, url);

        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => new ApiJsonAdaptadorFuente().LeerAsync(fuente, descargador));

        Assert.DoesNotContain("no es json", excepcion.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(url, excepcion.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Adaptador_json_rechaza_url_de_fuente_invalida()
    {
        var descargador = new DescargadorFalso();
        var fuente = Fuente(FormatoFuenteExterna.ApiJson, "ftp://origen.example.test/api");

        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => new ApiJsonAdaptadorFuente().LeerAsync(fuente, descargador));

        Assert.Contains("URL", excepcion.Message, StringComparison.Ordinal);
        Assert.Empty(descargador.UrlPedidas);
    }

    [Fact]
    public async Task SitemapProducto_extrae_json_ld_filtra_por_patron_y_omite_paginas_sin_producto()
    {
        const string sitemap = "https://origen.example.test/sitemap.xml";
        const string paginaUno = "https://origen.example.test/producto/1";
        const string paginaDos = "https://origen.example.test/producto/2";
        const string paginaOtro = "https://origen.example.test/otra/3";
        const string xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
              <url><loc>{paginaUno}</loc></url>
              <url><loc>{paginaDos}</loc></url>
              <url><loc>{paginaOtro}</loc></url>
            </urlset>
            """;
        const string htmlUno = """
            <html><head>
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@type": "Product",
              "sku": "sku-1",
              "name": "Obra Uno",
              "brand": { "@type": "Brand", "name": "Editorial Uno" },
              "isPartOf": { "name": "Colección Uno" },
              "volumeNumber": "3",
              "bookEdition": "Cartoné",
              "gtin13": "9780306406157"
            }
            </script>
            </head></html>
            """;
        const string htmlDos = """
            <html><head>
            <script type="application/ld+json">{ "mensaje": "sin producto" }</script>
            </head></html>
            """;
        const string htmlOtro = """
            <html><head>
            <script type="application/ld+json">{ "@type": "Product", "name": "No debe leerse" }</script>
            </head></html>
            """;
        var descargador = new DescargadorFalso()
            .Con(sitemap, xml, "application/xml")
            .Con(paginaUno, htmlUno, "text/html")
            .Con(paginaDos, htmlDos, "text/html")
            .Con(paginaOtro, htmlOtro, "text/html");
        var fuente = Fuente(
            FormatoFuenteExterna.SitemapProducto,
            sitemap,
            patronUrl: "/producto/");

        var propuestas = await new SitemapProductoAdaptadorFuente().LeerAsync(fuente, descargador);

        var propuesta = Assert.Single(propuestas);
        Assert.Equal("sku-1", propuesta.Identificador);
        Assert.Equal(paginaUno, propuesta.Url);
        Assert.Equal("Obra Uno", propuesta.Titulo);
        Assert.Equal("Editorial Uno", propuesta.Editorial);
        Assert.Equal("Colección Uno", propuesta.Coleccion);
        Assert.Equal("3", propuesta.Numero);
        Assert.Equal("Cartoné", propuesta.Edicion);
        Assert.Equal("9780306406157", propuesta.Codigo);
        Assert.DoesNotContain(paginaOtro, descargador.UrlPedidas.Select(url => url.ToString()));
    }

    [Fact]
    public async Task SitemapProducto_usa_la_url_como_identificador_si_falta_sku()
    {
        const string sitemap = "https://origen.example.test/sitemap.xml";
        const string pagina = "https://origen.example.test/producto/9";
        var descargador = new DescargadorFalso()
            .Con(sitemap, $"<urlset><url><loc>{pagina}</loc></url></urlset>", "application/xml")
            .Con(
                pagina,
                """<script type="application/ld+json">{ "@type": ["Product"], "name": "Sin SKU" }</script>""",
                "text/html");
        var fuente = Fuente(FormatoFuenteExterna.SitemapProducto, sitemap);

        var propuestas = await new SitemapProductoAdaptadorFuente().LeerAsync(fuente, descargador);

        var propuesta = Assert.Single(propuestas);
        Assert.Equal(pagina, propuesta.Identificador);
        Assert.Equal(pagina, propuesta.Url);
        Assert.Equal("Sin SKU", propuesta.Titulo);
    }

    [Fact]
    public async Task SitemapProducto_rechaza_patron_invalido_y_sitemap_no_xml()
    {
        const string sitemap = "https://origen.example.test/sitemap.xml";
        var descargador = new DescargadorFalso().Con(sitemap, "no es xml", "application/xml");
        var fuente = Fuente(FormatoFuenteExterna.SitemapProducto, sitemap);
        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => new SitemapProductoAdaptadorFuente().LeerAsync(fuente, descargador));
        Assert.Contains("sitemap", excepcion.Message, StringComparison.OrdinalIgnoreCase);

        var conPatron = new DescargadorFalso().Con(sitemap, "<urlset></urlset>", "application/xml");
        var fuenteMala = Fuente(FormatoFuenteExterna.SitemapProducto, sitemap, patronUrl: "[");
        var excepcionPatron = await Assert.ThrowsAnyAsync<Exception>(
            () => new SitemapProductoAdaptadorFuente().LeerAsync(fuenteMala, conPatron));
        Assert.Contains("patrón", excepcionPatron.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CalendarioHtml_aplica_el_patron_configurado_y_limpia_etiquetas()
    {
        const string url = "https://origen.example.test/calendario";
        const string html = """
            <article class="novedad">
              <a href="/producto/5"><span>Obra &amp; Más</span></a>
              <p>Editorial Nueva · Colección Alfa · nº 4 · Tomo 2: Edición Especial</p>
            </article>
            <article class="novedad">
              <a href="/producto/6">Otra Obra</a>
              <p>Editorial Dos · Colección Beta · nº 7 · Tomo 1</p>
            </article>
            """;
        const string patron = """
            <article class="novedad">\s*
              <a href="(?<url>[^"]+)"><span>(?<titulo>.*?)</span></a>\s*
              <p>(?<editorial>[^·]+) · (?<coleccion>[^·]+) · nº (?<numero>\d+) · (?<edicion>.*?)</p>
            \s*</article>
            """;
        var descargador = new DescargadorFalso().Con(url, html, "text/html");
        var fuente = Fuente(FormatoFuenteExterna.CalendarioHtml, url, patron: patron, maximoElementos: 1);

        var propuestas = await new CalendarioHtmlAdaptadorFuente().LeerAsync(fuente, descargador);

        var propuesta = Assert.Single(propuestas);
        Assert.Equal("Obra & Más", propuesta.Titulo);
        Assert.Equal("https://origen.example.test/producto/5", propuesta.Identificador);
        Assert.Equal("https://origen.example.test/producto/5", propuesta.Url);
        Assert.Equal("Editorial Nueva", propuesta.Editorial);
        Assert.Equal("Colección Alfa", propuesta.Coleccion);
        Assert.Equal("4", propuesta.Numero);
        Assert.Equal("Tomo 2: Edición Especial", propuesta.Edicion);
    }

    [Fact]
    public async Task CalendarioHtml_y_api_exigen_patron_y_tipo_valido()
    {
        var descargador = new DescargadorFalso();
        var sinPatron = Fuente(FormatoFuenteExterna.CalendarioHtml);
        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => new CalendarioHtmlAdaptadorFuente().LeerAsync(sinPatron, descargador));
        Assert.Contains("patrón", excepcion.Message, StringComparison.OrdinalIgnoreCase);

        var cuerpoInvalido = new DescargadorFalso().Con(
            "https://origen.example.test/calendario",
            "texto",
            "text/plain");
        var fuente = Fuente(FormatoFuenteExterna.CalendarioHtml, patron: "(?<titulo>.+)");
        _ = await Assert.ThrowsAnyAsync<Exception>(
            () => new CalendarioHtmlAdaptadorFuente().LeerAsync(fuente, cuerpoInvalido));
    }

    private sealed record PeticionHttp(
        string Ruta,
        string Host,
        string Metodo,
        string UserAgent,
        AuthenticationHeaderValue? Authorization);

    private sealed class ManejadorFalso : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public ManejadorFalso(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) =>
            _responder = responder;

        public List<PeticionHttp> Peticiones { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Peticiones.Add(new PeticionHttp(
                request.RequestUri?.AbsolutePath ?? "/",
                request.RequestUri?.Host ?? string.Empty,
                request.Method.Method,
                request.Headers.UserAgent.ToString(),
                request.Headers.Authorization));
            return _responder(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Respuesta(
        HttpStatusCode estado,
        string? contenido = null,
        string tipo = "application/json")
    {
        var respuesta = new HttpResponseMessage(estado);
        if (contenido is not null)
        {
            respuesta.Content = new StringContent(contenido, Encoding.UTF8, tipo);
        }

        return respuesta;
    }

    private static HttpDescargadorFuente Descargador(ManejadorFalso manejador) =>
        new(new HttpClient(manejador));

    [Fact]
    public async Task HttpDescargador_consulta_robots_respeta_allow_y_disallow_y_limita_el_cuerpo()
    {
        const string robots = """
            User-agent: *
            Disallow: /privado
            Allow: /privado/publico
            """;
        var manejador = new ManejadorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri!.AbsolutePath;
            if (ruta == "/robots.txt")
            {
                return Task.FromResult(Respuesta(HttpStatusCode.OK, robots, "text/plain"));
            }

            if (ruta == "/privado/secreto")
            {
                return Task.FromResult(Respuesta(HttpStatusCode.OK, "{}"));
            }

            return Task.FromResult(Respuesta(HttpStatusCode.OK, "{\"ok\":true}"));
        });
        using var descargador = Descargador(manejador);
        var fuente = Fuente(FormatoFuenteExterna.ApiJson, maximoBytes: 64);

        var permitida = await descargador.DescargarAsync(
            new Uri("https://origen.example.test/api/lista"),
            fuente);
        Assert.Equal("{\"ok\":true}", permitida.Contenido);
        Assert.Equal("application/json", permitida.TipoContenido);
        Assert.Equal("https://origen.example.test/api/lista", permitida.UrlFinal.ToString());

        var bloqueada = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(
                new Uri("https://origen.example.test/privado/secreto"),
                fuente));
        Assert.Contains("robots.txt", bloqueada.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(manejador.Peticiones, peticion => peticion.Ruta == "/privado/secreto");

        var sobrepaso = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(
                new Uri("https://origen.example.test/api/lista"),
                fuente with { MaximoBytes = 4 }));
        Assert.Contains("tamaño máximo", sobrepaso.Message, StringComparison.OrdinalIgnoreCase);

        Assert.All(
            manejador.Peticiones,
            peticion => Assert.Equal("Comicteca/1.0 (catalogo personal)", peticion.UserAgent));
    }

    [Fact]
    public async Task HttpDescargador_bloquea_todo_si_robots_responde_401_o_403()
    {
        var manejador = new ManejadorFalso((peticion, _) =>
            Task.FromResult(peticion.RequestUri!.AbsolutePath == "/robots.txt"
                ? Respuesta(HttpStatusCode.Forbidden)
                : Respuesta(HttpStatusCode.OK, "{}")));
        using var descargador = Descargador(manejador);
        var fuente = Fuente(FormatoFuenteExterna.ApiJson);

        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri(UrlBase), fuente));

        Assert.Contains("robots.txt", excepcion.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(manejador.Peticiones);
    }

    [Fact]
    public async Task HttpDescargador_envia_el_token_solo_al_mismo_host_de_la_fuente()
    {
        var manejador = new ManejadorFalso((peticion, _) =>
            Task.FromResult(Respuesta(HttpStatusCode.OK, "{}")));
        using var descargador = Descargador(manejador);
        var fuente = Fuente(
            FormatoFuenteExterna.ApiJson,
            "https://origen.example.test/api",
            token: " token-de-prueba ");

        await descargador.DescargarAsync(new Uri("https://origen.example.test/api/otra"), fuente);
        await descargador.DescargarAsync(new Uri("https://cdn.example.test/api/otra"), fuente);

        var conToken = Assert.Single(manejador.Peticiones, peticion =>
            peticion.Ruta == "/api/otra" && peticion.Host == "origen.example.test");
        var sinToken = Assert.Single(manejador.Peticiones, peticion =>
            peticion.Ruta == "/api/otra" && peticion.Host == "cdn.example.test");
        Assert.Equal("Bearer", conToken.Authorization?.Scheme);
        Assert.Equal("token-de-prueba", conToken.Authorization?.Parameter);
        Assert.Null(sinToken.Authorization);
    }

    [Fact]
    public async Task HttpDescargador_rechaza_redirecciones_y_sanea_los_errores_sin_url_ni_token()
    {
        const string token = "secreto-que-no-debe-salir";
        var manejador = new ManejadorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri!.AbsolutePath;
            if (ruta == "/robots.txt")
            {
                return Task.FromResult(Respuesta(HttpStatusCode.NotFound));
            }

            if (ruta == "/api/redirige")
            {
                var redireccion = Respuesta(HttpStatusCode.Found);
                redireccion.Headers.Location = new Uri("https://otro.example.test/destino");
                return Task.FromResult(redireccion);
            }

            if (ruta == "/api/error")
            {
                return Task.FromResult(Respuesta(HttpStatusCode.InternalServerError, "cuerpo privado"));
            }

            throw new HttpRequestException("fallo con https://origen.example.test y token");
        });
        using var descargador = Descargador(manejador);
        var fuente = Fuente(FormatoFuenteExterna.ApiJson, token: token);

        var redireccion = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri("https://origen.example.test/api/redirige"), fuente));
        Assert.Contains("redirección", redireccion.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(token, redireccion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("origen.example.test", redireccion.Message, StringComparison.Ordinal);

        var error = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri("https://origen.example.test/api/error"), fuente));
        Assert.Contains("500", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("cuerpo privado", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(token, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("origen.example.test", error.Message, StringComparison.Ordinal);

        var red = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri("https://origen.example.test/api/red"), fuente));
        Assert.Contains("conectar", red.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(token, red.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("origen.example.test", red.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HttpDescargador_rechaza_por_longitud_y_respeta_la_cancelacion()
    {
        var manejador = new ManejadorFalso((peticion, _) =>
        {
            if (peticion.RequestUri!.AbsolutePath == "/robots.txt")
            {
                return Task.FromResult(Respuesta(HttpStatusCode.NotFound));
            }

            var respuesta = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes("0123456789")),
            };
            respuesta.Content.Headers.ContentLength = 10;
            return Task.FromResult(respuesta);
        });
        using var descargador = Descargador(manejador);
        var fuente = Fuente(FormatoFuenteExterna.ApiJson, maximoBytes: 5);

        var excepcion = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri(UrlBase), fuente));
        Assert.Contains("tamaño máximo", excepcion.Message, StringComparison.OrdinalIgnoreCase);

        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => descargador.DescargarAsync(new Uri(UrlBase), fuente, cancelacion.Token));

        var invalida = await Assert.ThrowsAnyAsync<Exception>(
            () => descargador.DescargarAsync(new Uri("ftp://origen.example.test/api"), fuente));
        Assert.Contains("URL", invalida.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void El_proyecto_no_expone_adaptadores_de_fuentes_concretas()
    {
        var adaptadores = typeof(ApiJsonAdaptadorFuente).Assembly
            .GetExportedTypes()
            .Where(tipo => typeof(IAdaptadorFuente).IsAssignableFrom(tipo) && !tipo.IsAbstract)
            .Select(tipo => tipo.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            [
                "ApiJsonAdaptadorFuente",
                "CalendarioHtmlAdaptadorFuente",
                "FeedJsonAdaptadorFuente",
                "SitemapProductoAdaptadorFuente",
            ],
            adaptadores);
    }
}
