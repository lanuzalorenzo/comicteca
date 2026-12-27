using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Comicteca.Application;
using Comicteca.Domain;

namespace Comicteca.Infrastructure;

/// <summary>
/// Error controlado de una fuente externa. Su mensaje es apto para mostrarse:
/// nunca incluye URL con credenciales, tokens ni el cuerpo recibido.
/// </summary>
internal sealed class ErrorFuenteExterna(string message) : Exception(message);

/// <summary>Adaptador de un catálogo JSON genérico (API o feed público).</summary>
public sealed class ApiJsonAdaptadorFuente : AdaptadorJsonFuente
{
    public override FormatoFuenteExterna Formato => FormatoFuenteExterna.ApiJson;

    internal override string MensajeLista => "La API externa no devuelve una lista de elementos.";

    internal override bool AceptaListaRaiz => false;
}

/// <summary>Adaptador de un feed JSON genérico de novedades o catálogo.</summary>
public sealed class FeedJsonAdaptadorFuente : AdaptadorJsonFuente
{
    public override FormatoFuenteExterna Formato => FormatoFuenteExterna.FeedJson;

    internal override string MensajeLista => "El feed externo no devuelve una lista de elementos.";
}

public abstract class AdaptadorJsonFuente : IAdaptadorFuente
{
    public abstract FormatoFuenteExterna Formato { get; }

    internal abstract string MensajeLista { get; }

    internal virtual bool AceptaListaRaiz => true;

    public async Task<IReadOnlyList<PropuestaFuente>> LeerAsync(
        FuenteExternaConfig fuente,
        IDescargadorFuente descargador,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        ArgumentNullException.ThrowIfNull(descargador);

        var url = UrlDeFuente(fuente);
        var descarga = await descargador.DescargarAsync(url, fuente, cancellationToken);
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(
                descarga.Contenido,
                new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException)
        {
            throw new ErrorFuenteExterna("La fuente externa no devolvió JSON válido.");
        }

        using (documento)
        {
            var raiz = documento.RootElement;
            if (!string.IsNullOrWhiteSpace(fuente.RutaElementos))
            {
                if (!LecturaJsonFuente.TryResolver(raiz, fuente.RutaElementos, out var destino))
                {
                    throw new ErrorFuenteExterna(MensajeLista);
                }

                raiz = destino;
            }
            else if (!AceptaListaRaiz || raiz.ValueKind != JsonValueKind.Array)
            {
                throw new ErrorFuenteExterna(MensajeLista);
            }

            if (raiz.ValueKind != JsonValueKind.Array)
            {
                throw new ErrorFuenteExterna(MensajeLista);
            }

            var maximo = MaximoElementos(fuente.MaximoElementos);
            var propuestas = new List<PropuestaFuente>();
            var procesados = 0;
            foreach (var elemento in raiz.EnumerateArray())
            {
                if (elemento.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (procesados >= maximo)
                {
                    break;
                }

                procesados++;

                var urlElemento = LecturaJsonFuente.Texto(elemento, fuente.Campo("url", "url"));
                var urlResuelta = ResolverUrl(descarga.UrlFinal, urlElemento);
                propuestas.Add(new PropuestaFuente(
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("identificador", "identificador")),
                    urlResuelta,
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("coleccion", "coleccion")),
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("titulo", "titulo")),
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("editorial", "editorial")),
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("numero", "numero")),
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("edicion", "edicion")),
                    LecturaJsonFuente.Texto(elemento, fuente.Campo("codigo", "codigo"))));
            }

            return propuestas;
        }
    }

    internal static Uri UrlDeFuente(FuenteExternaConfig fuente)
    {
        if (string.IsNullOrWhiteSpace(fuente.Url) ||
            !Uri.TryCreate(fuente.Url.Trim(), UriKind.Absolute, out var url) ||
            (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            throw new ErrorFuenteExterna("La URL de la fuente externa no es válida.");
        }

        return url;
    }

    internal static int MaximoElementos(int maximo) => Math.Clamp(maximo, 1, 1000);

    internal static string? ResolverUrl(Uri baseUrl, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        if (!Uri.TryCreate(baseUrl, limpio, out var resuelta) ||
            (resuelta.Scheme != Uri.UriSchemeHttp && resuelta.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        return resuelta.ToString();
    }
}

/// <summary>
/// Lee un sitemap de páginas de producto y extrae los metadatos bibliográficos
/// del JSON-LD de tipo Product de cada página. El patrón de URL opcional filtra
/// qué páginas del sitemap se consultan.
/// </summary>
public sealed class SitemapProductoAdaptadorFuente : IAdaptadorFuente
{
    public FormatoFuenteExterna Formato => FormatoFuenteExterna.SitemapProducto;

    public async Task<IReadOnlyList<PropuestaFuente>> LeerAsync(
        FuenteExternaConfig fuente,
        IDescargadorFuente descargador,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        ArgumentNullException.ThrowIfNull(descargador);

        var urlSitemap = AdaptadorJsonFuente.UrlDeFuente(fuente);
        var descarga = await descargador.DescargarAsync(urlSitemap, fuente, cancellationToken);
        XDocument documento;
        try
        {
            documento = XDocument.Parse(descarga.Contenido, LoadOptions.None);
        }
        catch (XmlException)
        {
            throw new ErrorFuenteExterna("La fuente externa no devolvió un sitemap válido.");
        }

        Regex? filtro = null;
        if (!string.IsNullOrWhiteSpace(fuente.PatronUrl))
        {
            try
            {
                filtro = new Regex(
                    fuente.PatronUrl.Trim(),
                    RegexOptions.CultureInvariant,
                    TimeSpan.FromSeconds(2));
            }
            catch (ArgumentException)
            {
                throw new ErrorFuenteExterna("El patrón de URL de la fuente externa no es válido.");
            }
        }

        var maximo = AdaptadorJsonFuente.MaximoElementos(fuente.MaximoElementos);
        var ubicaciones = documento.Descendants()
            .Where(elemento => string.Equals(elemento.Name.LocalName, "loc", StringComparison.OrdinalIgnoreCase))
            .Select(elemento => elemento.Value.Trim())
            .Where(valor => valor.Length > 0)
            .Where(valor => filtro is null || filtro.IsMatch(valor))
            .Take(maximo)
            .ToList();

        var propuestas = new List<PropuestaFuente>();
        foreach (var ubicacion in ubicaciones)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(ubicacion, UriKind.Absolute, out var paginaUrl) ||
                (paginaUrl.Scheme != Uri.UriSchemeHttp && paginaUrl.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var pagina = await descargador.DescargarAsync(paginaUrl, fuente, cancellationToken);
            var producto = ExtraerProducto(pagina.Contenido);
            if (producto is null)
            {
                continue;
            }

            {
                var raiz = producto.Value;
                var urlProducto = LecturaJsonFuente.Texto(
                    raiz,
                    fuente.Campo("url", "url"));
                var urlFinal = AdaptadorJsonFuente.ResolverUrl(pagina.UrlFinal, urlProducto)
                    ?? pagina.UrlFinal.ToString();
                var identificador = LecturaJsonFuente.Texto(
                    raiz,
                    fuente.Campo("identificador", "sku"));
                if (string.IsNullOrWhiteSpace(identificador))
                {
                    identificador = urlFinal;
                }

                propuestas.Add(new PropuestaFuente(
                    identificador,
                    urlFinal,
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("coleccion", "isPartOf.name|isPartOf")),
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("titulo", "name")),
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("editorial", "brand.name|brand")),
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("numero", "volumeNumber")),
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("edicion", "bookEdition")),
                    LecturaJsonFuente.Texto(raiz, fuente.Campo("codigo", "gtin13|isbn"))));
            }
        }

        return propuestas;
    }

    private static JsonElement? ExtraerProducto(string html)
    {
        MatchCollection scripts;
        try
        {
            scripts = Regex.Matches(
                html,
                "<script[^>]*type\\s*=\\s*[\"']application/ld\\+json[\"'][^>]*>(.*?)</script>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2));
        }
        catch (RegexMatchTimeoutException)
        {
            throw new ErrorFuenteExterna("La página de producto tardó demasiado en analizarse.");
        }

        foreach (Match script in scripts)
        {
            JsonDocument documento;
            try
            {
                documento = JsonDocument.Parse(script.Groups[1].Value);
            }
            catch (JsonException)
            {
                continue;
            }

            using (documento)
            {
                var producto = BuscarProducto(documento.RootElement);
                if (producto is not null)
                {
                    return producto.Value.Clone();
                }
            }
        }

        return null;
    }

    private static JsonElement? BuscarProducto(JsonElement elemento)
    {
        if (elemento.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in elemento.EnumerateArray())
            {
                var encontrado = BuscarProducto(item);
                if (encontrado is not null)
                {
                    return encontrado;
                }
            }

            return null;
        }

        if (elemento.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (EsProducto(elemento))
        {
            return elemento;
        }

        foreach (var propiedad in elemento.EnumerateObject())
        {
            if (propiedad.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                var encontrado = BuscarProducto(propiedad.Value);
                if (encontrado is not null)
                {
                    return encontrado;
                }
            }
        }

        return null;
    }

    private static bool EsProducto(JsonElement elemento)
    {
        if (!elemento.TryGetProperty("@type", out var tipo))
        {
            return false;
        }

        if (tipo.ValueKind == JsonValueKind.String)
        {
            return string.Equals(tipo.GetString(), "Product", StringComparison.OrdinalIgnoreCase);
        }

        return tipo.ValueKind == JsonValueKind.Array &&
            tipo.EnumerateArray().Any(valor =>
                valor.ValueKind == JsonValueKind.String &&
                string.Equals(valor.GetString(), "Product", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Lee un calendario o listado HTML con una expresión regular configurable que
/// contiene grupos nombrados (titulo, editorial, coleccion, numero, edicion,
/// codigo, identificador, url). No incluye selectores de ninguna web concreta.
/// </summary>
public sealed class CalendarioHtmlAdaptadorFuente : IAdaptadorFuente
{
    private static readonly Regex Etiquetas = new(
        "<[^>]+>",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex Espacios = new(
        "\\s+",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    public FormatoFuenteExterna Formato => FormatoFuenteExterna.CalendarioHtml;

    public async Task<IReadOnlyList<PropuestaFuente>> LeerAsync(
        FuenteExternaConfig fuente,
        IDescargadorFuente descargador,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        ArgumentNullException.ThrowIfNull(descargador);

        if (string.IsNullOrWhiteSpace(fuente.Patron))
        {
            throw new ErrorFuenteExterna("La fuente HTML no tiene un patrón configurado.");
        }

        Regex patron;
        try
        {
            patron = new Regex(
                fuente.Patron,
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2));
        }
        catch (ArgumentException)
        {
            throw new ErrorFuenteExterna("El patrón de la fuente HTML no es válido.");
        }

        var url = AdaptadorJsonFuente.UrlDeFuente(fuente);
        var descarga = await descargador.DescargarAsync(url, fuente, cancellationToken);
        MatchCollection coincidencias;
        try
        {
            coincidencias = patron.Matches(descarga.Contenido);
        }
        catch (RegexMatchTimeoutException)
        {
            throw new ErrorFuenteExterna("El patrón de la fuente HTML tardó demasiado.");
        }

        var gruposDisponibles = patron.GetGroupNames().ToHashSet(StringComparer.Ordinal);
        var maximo = AdaptadorJsonFuente.MaximoElementos(fuente.MaximoElementos);
        var propuestas = new List<PropuestaFuente>();
        foreach (Match coincidencia in coincidencias)
        {
            if (propuestas.Count >= maximo)
            {
                break;
            }

            string? Grupo(string nombre) =>
                gruposDisponibles.Contains(nombre) && coincidencia.Groups[nombre].Success
                    ? LimpiarHtml(coincidencia.Groups[nombre].Value)
                    : null;

            var urlLeida = Grupo("url");
            var urlResuelta = AdaptadorJsonFuente.ResolverUrl(descarga.UrlFinal, urlLeida);
            var identificador = Grupo("identificador");
            if (string.IsNullOrWhiteSpace(identificador))
            {
                identificador = urlResuelta;
            }

            propuestas.Add(new PropuestaFuente(
                identificador,
                urlResuelta,
                Grupo("coleccion"),
                Grupo("titulo"),
                Grupo("editorial"),
                Grupo("numero"),
                Grupo("edicion"),
                Grupo("codigo")));
        }

        return propuestas;
    }

    private static string? LimpiarHtml(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        try
        {
            var sinEtiquetas = Etiquetas.Replace(valor, " ");
            var decodificado = WebUtility.HtmlDecode(sinEtiquetas);
            var limpio = Espacios.Replace(decodificado, " ").Trim();
            return limpio.Length == 0 ? null : limpio;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}

/// <summary>Lectura de campos de un objeto JSON por ruta con puntos y alternativas con «|».</summary>
internal static class LecturaJsonFuente
{
    public static string? Texto(JsonElement elemento, string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return null;
        }

        foreach (var alternativa in ruta.Split(
                     '|',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryResolver(elemento, alternativa, out var valor))
            {
                continue;
            }

            var texto = ATexto(valor);
            if (!string.IsNullOrWhiteSpace(texto))
            {
                return texto;
            }
        }

        return null;
    }

    public static bool TryResolver(JsonElement raiz, string ruta, out JsonElement destino)
    {
        var actual = raiz;
        foreach (var segmento in ruta.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryPropiedad(actual, segmento, out actual))
            {
                destino = default;
                return false;
            }
        }

        destino = actual;
        return true;
    }

    private static bool TryPropiedad(JsonElement elemento, string nombre, out JsonElement valor)
    {
        var actual = elemento;
        if (actual.ValueKind == JsonValueKind.Array)
        {
            if (actual.GetArrayLength() == 0)
            {
                valor = default;
                return false;
            }

            actual = actual[0];
        }

        if (actual.ValueKind != JsonValueKind.Object)
        {
            valor = default;
            return false;
        }

        if (actual.TryGetProperty(nombre, out valor))
        {
            return true;
        }

        foreach (var propiedad in actual.EnumerateObject())
        {
            if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                valor = propiedad.Value;
                return true;
            }
        }

        valor = default;
        return false;
    }

    private static string? ATexto(JsonElement valor)
    {
        if (valor.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in valor.EnumerateArray())
            {
                var texto = ATexto(item);
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    return texto;
                }
            }

            return null;
        }

        return valor.ValueKind switch
        {
            JsonValueKind.String => valor.GetString(),
            JsonValueKind.Number => valor.GetRawText(),
            JsonValueKind.True => bool.TrueString,
            JsonValueKind.False => bool.FalseString,
            _ => null,
        };
    }
}
