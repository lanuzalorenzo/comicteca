using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Comicteca.Client;

/// <summary>Rutas de la API, compartidas por la web y el cliente Android.</summary>
public static class ApiRutas
{
    public const string Series = "api/series";
    public const string Cuarentena = "api/cuarentena";
    public const string Biblioteca = "api/biblioteca/fichas";
    public const string BibliotecaImportacion = "api/biblioteca/importacion";
    public const string Salud = "health";

    public static string Serie(Guid id) => $"{Series}/{id}";

    public static string BibliotecaFicha(Guid id) => $"{Biblioteca}/{id}";

    public static string BibliotecaFichaColeccion(Guid id) => $"{BibliotecaFicha(id)}/coleccion";

    public static string BibliotecaFichas(
        int pagina = 1,
        string? codigo = null,
        string? titulo = null,
        string? coleccion = null,
        string? editorial = null,
        int? numero = null,
        int porPagina = Comicteca.Client.Listado.PorPagina)
    {
        var partes = new List<string>
        {
            $"pagina={Math.Max(1, pagina)}",
            $"porPagina={Math.Clamp(porPagina, 1, Comicteca.Client.Listado.PorPaginaMaximo)}",
        };

        if (!string.IsNullOrWhiteSpace(codigo))
        {
            partes.Add($"codigo={Uri.EscapeDataString(codigo.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(titulo))
        {
            partes.Add($"titulo={Uri.EscapeDataString(titulo.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(coleccion))
        {
            partes.Add($"coleccion={Uri.EscapeDataString(coleccion.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(editorial))
        {
            partes.Add($"editorial={Uri.EscapeDataString(editorial.Trim())}");
        }

        if (numero is not null)
        {
            partes.Add($"numero={numero.Value}");
        }

        return $"{Biblioteca}?{string.Join('&', partes)}";
    }

    public static string BibliotecaFichas(ConsultaDeFichasBiblioteca consulta, int porPagina = Comicteca.Client.Listado.PorPagina) =>
        BibliotecaFichas(
            consulta.Pagina,
            consulta.Codigo,
            consulta.Titulo,
            consulta.Coleccion,
            consulta.Editorial,
            consulta.Numero,
            porPagina);

    public static string Tomos(Guid serieId) => $"{Serie(serieId)}/tomos";

    public static string Tomo(Guid serieId, Guid tomoId) => $"{Tomos(serieId)}/{tomoId}";

    public static string TomoPorCodigo(string codigo) =>
        $"api/tomos/por-codigo/{Uri.EscapeDataString(codigo)}";

    public static string Listado(
        int pagina,
        string? texto = null,
        string? editorial = null,
        int porPagina = Comicteca.Client.Listado.PorPagina)
    {
        var partes = new List<string>
        {
            $"pagina={Math.Max(1, pagina)}",
            $"porPagina={Math.Clamp(porPagina, 1, Comicteca.Client.Listado.PorPaginaMaximo)}",
        };

        if (!string.IsNullOrWhiteSpace(texto))
        {
            partes.Add($"texto={Uri.EscapeDataString(texto.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(editorial))
        {
            partes.Add($"editorial={Uri.EscapeDataString(editorial.Trim())}");
        }

        return $"{Series}?{string.Join('&', partes)}";
    }
}

/// <summary>Formato de la colección, compartido por las dos interfaces.</summary>
public static class Formato
{
    public static string Texto(SerieDto serie)
    {
        if (serie.Total == 0)
        {
            return "Sin tomos";
        }

        var numeros = serie.Numeros
            .Where(numero => numero.HasValue)
            .Select(numero => numero!.Value)
            .ToList();

        if (numeros.Count == 0)
        {
            return serie.Total == 1 ? "1 tomo" : $"{serie.Total} tomos sin numerar";
        }

        if (numeros.Count != serie.Total)
        {
            return $"{serie.Total} tomos";
        }

        if (numeros.Count == 1)
        {
            return "1 tomo";
        }

        var contiguos = numeros.Count == numeros[^1] - numeros[0] + 1;
        return contiguos
            ? $"{numeros.Count} tomos · {numeros[0]}–{numeros[^1]}"
            : $"{numeros.Count} tomos: {string.Join(", ", numeros)}";
    }

    public static string EtiquetaTomo(TomoDto tomo)
    {
        var etiqueta = tomo.Numero is null ? "Tomo único" : $"Tomo {tomo.Numero}";
        return string.IsNullOrWhiteSpace(tomo.Edicion) ? etiqueta : $"{etiqueta} · {tomo.Edicion}";
    }

    /// <summary>ProblemDetails ya leído: mensaje general y errores por campo, fila y motivo.</summary>
    public sealed record ProblemaApi(string? Mensaje, ErrorImportacionBibliotecaDto[] Errores);

    /// <summary>Lee ProblemDetails sin exponer el cuerpo ni registrarlo.</summary>
    public static async Task<string> LeerErrorAsync(
        HttpResponseMessage respuesta,
        CancellationToken ct = default)
    {
        var problema = await LeerProblemaAsync(respuesta, ct);
        return problema.Mensaje ?? $"Error {(int)respuesta.StatusCode}.";
    }

    /// <summary>
    /// Lee ProblemDetails y separa cada error de validación en campo, fila y motivo.
    /// Un mensaje con el formato <c>Fila N: motivo</c> se descompone; si no lo trae,
    /// queda con fila 0.
    /// </summary>
    public static async Task<ProblemaApi> LeerProblemaAsync(
        HttpResponseMessage respuesta,
        CancellationToken ct = default)
    {
        try
        {
            using var documento = JsonDocument.Parse(
                await respuesta.Content.ReadAsStringAsync(ct));
            var raiz = documento.RootElement;

            if (raiz.ValueKind == JsonValueKind.Object &&
                raiz.TryGetProperty("errors", out var errores) &&
                errores.ValueKind == JsonValueKind.Object)
            {
                var mensajes = new List<string>();
                var estructurados = new List<ErrorImportacionBibliotecaDto>();
                foreach (var propiedad in errores.EnumerateObject())
                {
                    if (propiedad.Value.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var campo = CampoLegible(propiedad.Name);
                    foreach (var elemento in propiedad.Value.EnumerateArray())
                    {
                        if (elemento.ValueKind != JsonValueKind.String)
                        {
                            continue;
                        }

                        var mensaje = elemento.GetString();
                        if (string.IsNullOrWhiteSpace(mensaje))
                        {
                            continue;
                        }

                        mensajes.Add(mensaje);
                        estructurados.Add(ParsearError(campo, mensaje));
                    }
                }

                var texto = string.Join(" ", mensajes);
                if (texto.Length > 0)
                {
                    return new ProblemaApi(texto, estructurados.ToArray());
                }
            }

            foreach (var propiedad in (string[])["mensaje", "detail", "title"])
            {
                if (raiz.ValueKind == JsonValueKind.Object &&
                    raiz.TryGetProperty(propiedad, out var valor) &&
                    valor.ValueKind == JsonValueKind.String)
                {
                    var texto = valor.GetString();
                    if (!string.IsNullOrWhiteSpace(texto))
                    {
                        return new ProblemaApi(texto, []);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // El cuerpo no era JSON: se usa el código de estado.
        }

        return new ProblemaApi(null, []);
    }

    private static ErrorImportacionBibliotecaDto ParsearError(string campo, string mensaje)
    {
        var texto = mensaje.Trim();
        if (texto.StartsWith("Fila ", StringComparison.Ordinal))
        {
            var resto = texto[5..];
            var dosPuntos = resto.IndexOf(':');
            if (dosPuntos > 0 &&
                int.TryParse(
                    resto[..dosPuntos].Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var fila) &&
                fila > 0)
            {
                return new ErrorImportacionBibliotecaDto(
                    fila,
                    campo,
                    resto[(dosPuntos + 1)..].Trim());
            }
        }

        return new ErrorImportacionBibliotecaDto(0, campo, texto);
    }

    private static string CampoLegible(string campo) =>
        string.IsNullOrEmpty(campo) ? campo : char.ToUpperInvariant(campo[0]) + campo[1..];

    /// <summary>Página del listado con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<PaginaDeSeriesDto> PaginaDeSeries => ContextoJson.Default.PaginaDeSeriesDto;

    /// <summary>Una serie con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<SerieDto> SerieUnica => ContextoJson.Default.SerieDto;

    /// <summary>Listado de cuarentena con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<FilaCuarentenaDto[]> Cuarentena => ContextoJson.Default.FilaCuarentenaDtoArray;

    /// <summary>Página de fichas de Biblioteca con la serialización compartida.</summary>
    public static JsonTypeInfo<PaginaDeFichasBibliotecaDto> PaginaBiblioteca =>
        ContextoJson.Default.PaginaDeFichasBibliotecaDto;

    /// <summary>Una ficha de Biblioteca con la serialización compartida.</summary>
    public static JsonTypeInfo<FichaBibliotecaDto> FichaBiblioteca =>
        ContextoJson.Default.FichaBibliotecaDto;

    /// <summary>Resultado de la importación de Biblioteca.</summary>
    public static JsonTypeInfo<ResultadoImportacionBibliotecaDto> ImportacionBiblioteca =>
        ContextoJson.Default.ResultadoImportacionBibliotecaDto;

    /// <summary>Resultado del alta desde una ficha de Biblioteca.</summary>
    public static JsonTypeInfo<ResultadoAltaBibliotecaDto> AltaBiblioteca =>
        ContextoJson.Default.ResultadoAltaBibliotecaDto;
}
