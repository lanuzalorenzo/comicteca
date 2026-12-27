using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Comicteca.Client;

/// <summary>Rutas de la API, compartidas por la web y el cliente Android.</summary>
public static class ApiRutas
{
    public const string MiColeccionBase = "api/mi-coleccion";
    public const string Catalogo = "api/catalogo";
    public const string Cuenta = "api/cuenta";
    public const string Cuarentena = "api/cuarentena";
    public const string Biblioteca = "api/biblioteca/fichas";
    public const string BibliotecaImportacion = "api/biblioteca/importacion";
    public const string Fuentes = "api/fuentes";
    public const string Salud = "health";

    public static string BibliotecaFicha(Guid id) => $"{Biblioteca}/{id}";

    public static string BibliotecaProcedencia(Guid id) => $"{Biblioteca}/{id}/procedencia";

    public static string FuentesSincronizar => $"{Fuentes}/sincronizar";

    public static string FuentesEjecuciones(string? alias = null, int? limite = null)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(alias))
        {
            partes.Add($"alias={Uri.EscapeDataString(alias.Trim())}");
        }

        if (limite is not null)
        {
            partes.Add($"limite={limite.Value}");
        }

        return partes.Count == 0
            ? $"{Fuentes}/ejecuciones"
            : $"{Fuentes}/ejecuciones?{string.Join('&', partes)}";
    }

    public static string FuentesConflictos(string? estado = null) =>
        string.IsNullOrWhiteSpace(estado)
            ? $"{Fuentes}/conflictos"
            : $"{Fuentes}/conflictos?estado={Uri.EscapeDataString(estado.Trim())}";

    public static string FuentesResolverConflicto(Guid id) => $"{Fuentes}/conflictos/{id}/resolver";

    public static string FuentesMapeo(Guid id) => $"{Fuentes}/mapeos/{id}";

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

    public static string CatalogoPorCodigo(string codigo) =>
        $"{Catalogo}/por-codigo/{Uri.EscapeDataString(codigo)}";

    public static string CuentaFichaEstado(Guid id) => $"{Cuenta}/fichas/{id}/estado";

    public static string ObraMiColeccion(Guid obraId, string editorial) =>
        $"{MiColeccionBase}/{obraId}?editorial={Uri.EscapeDataString(editorial.Trim())}";

    public static string MiColeccion(
        int pagina = 1,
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

        return $"{MiColeccionBase}?{string.Join('&', partes)}";
    }
}

/// <summary>Formato de «Mi colección» y del catálogo, compartido por las dos interfaces.</summary>
public static class Formato
{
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

    /// <summary>Página de «Mi colección» con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<PaginaDeMiColeccionDto> PaginaMiColeccion =>
        ContextoJson.Default.PaginaDeMiColeccionDto;

    /// <summary>Detalle de una obra de «Mi colección» con la serialización compartida.</summary>
    public static JsonTypeInfo<ObraMiColeccionDto> ObraMiColeccion =>
        ContextoJson.Default.ObraMiColeccionDto;

    /// <summary>Ficha con estados con la serialización compartida.</summary>
    public static JsonTypeInfo<FichaConEstadoDto> FichaConEstado =>
        ContextoJson.Default.FichaConEstadoDto;

    /// <summary>Estados de cuenta con la serialización compartida.</summary>
    public static JsonTypeInfo<EstadoCuentaDto> EstadoCuenta =>
        ContextoJson.Default.EstadoCuentaDto;

    /// <summary>Listado de cuarentena con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<FilaCuarentenaDto[]> Cuarentena => ContextoJson.Default.FilaCuarentenaDtoArray;

    /// <summary>Página de fichas de Biblioteca con la serialización compartida.</summary>
    public static JsonTypeInfo<PaginaDeFichasBibliotecaDto> PaginaBiblioteca =>
        ContextoJson.Default.PaginaDeFichasBibliotecaDto;

    /// <summary>Una ficha de Biblioteca con la serialización compartida.</summary>
    public static JsonTypeInfo<FichaBibliotecaDto> FichaBiblioteca =>
        ContextoJson.Default.FichaBibliotecaDto;

    /// <summary>Resultado de la importación del catálogo.</summary>
    public static JsonTypeInfo<ResultadoImportacionBibliotecaDto> ImportacionBiblioteca =>
        ContextoJson.Default.ResultadoImportacionBibliotecaDto;

    /// <summary>Fuentes externas configuradas con su estado.</summary>
    public static JsonTypeInfo<FuenteExternaDto[]> FuentesAdministracion =>
        ContextoJson.Default.FuenteExternaDtoArray;

    /// <summary>Ejecuciones de sincronización.</summary>
    public static JsonTypeInfo<EjecucionSincronizacionDto[]> EjecucionesSincronizacion =>
        ContextoJson.Default.EjecucionSincronizacionDtoArray;

    /// <summary>Conflictos de sincronización.</summary>
    public static JsonTypeInfo<ConflictoSincronizacionDto[]> ConflictosSincronizacion =>
        ContextoJson.Default.ConflictoSincronizacionDtoArray;

    /// <summary>Respuesta de una sincronización manual.</summary>
    public static JsonTypeInfo<ResultadoSincronizacionDto> ResultadoSincronizacion =>
        ContextoJson.Default.ResultadoSincronizacionDto;

    /// <summary>Procedencia de una ficha.</summary>
    public static JsonTypeInfo<ProcedenciaFichaDto> ProcedenciaFicha =>
        ContextoJson.Default.ProcedenciaFichaDto;

    /// <summary>Petición de sincronización manual.</summary>
    public static JsonTypeInfo<PeticionSincronizarFuente> PeticionSincronizar =>
        ContextoJson.Default.PeticionSincronizarFuente;

    /// <summary>Resolución de un conflicto pendiente.</summary>
    public static JsonTypeInfo<PeticionResolverConflicto> PeticionResolverConflicto =>
        ContextoJson.Default.PeticionResolverConflicto;
}
