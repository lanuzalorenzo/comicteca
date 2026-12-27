using System.Security.Cryptography;
using System.Text;
using Comicteca.Domain;

namespace Comicteca.Application;

/// <summary>Acción elegida por administración sobre un conflicto de sincronización.</summary>
public enum AccionConflicto
{
    Aplicar,
    Descartar,
    Vincular,
    Crear,
}

/// <summary>Resultado de pedir una sincronización manual.</summary>
public enum EstadoSolicitudSincronizacion
{
    Ejecutada,
    FuenteNoEncontrada,
    SinFuentesActivas,
}

/// <summary>Ejecuciones realizadas por una petición de sincronización.</summary>
public sealed record ResultadoSincronizacion(
    EstadoSolicitudSincronizacion Estado,
    IReadOnlyList<EjecucionSincronizacionDto> Ejecuciones);

/// <summary>Resultado de resolver o descartar un conflicto pendiente.</summary>
public sealed record ResultadoResolucionConflicto(
    EstadoResolucionConflicto Estado,
    ConflictoSincronizacionDto? Conflicto,
    string? Mensaje);

public enum EstadoResolucionConflicto
{
    Resuelto,
    Conflicto,
    NoEncontrado,
    Invalido,
}

/// <summary>
/// Configuración local de una fuente externa. La URL, los selectores, las reglas
/// y el token viven fuera del repositorio; este objeto los transporta solo en
/// memoria y nunca se serializa en las respuestas de la API.
/// </summary>
public sealed record FuenteExternaConfig(
    string Alias,
    string FormatoTexto,
    FormatoFuenteExterna? Formato,
    string Url,
    bool Activa = true,
    string? EditorialPorDefecto = null,
    string? ColeccionPorDefecto = null,
    string? Token = null,
    int RitmoMs = 250,
    int MaximoBytes = 2_000_000,
    string? RutaElementos = null,
    string? Patron = null,
    string? PatronUrl = null,
    int MaximoElementos = 200,
    IReadOnlyDictionary<string, string>? Campos = null)
{
    public bool TieneFormatoValido => Formato is not null;

    public string Campo(string clave, string porDefecto)
    {
        if (Campos is not null)
        {
            foreach (var par in Campos)
            {
                if (string.Equals(par.Key, clave, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(par.Value))
                {
                    return par.Value.Trim();
                }
            }
        }

        return porDefecto;
    }
}

/// <summary>Lista en memoria de las fuentes configuradas localmente.</summary>
public sealed class ConfiguracionFuentes : IConfiguracionFuentes
{
    private readonly Dictionary<string, FuenteExternaConfig> _fuentes;

    public ConfiguracionFuentes(IEnumerable<FuenteExternaConfig> fuentes)
    {
        ArgumentNullException.ThrowIfNull(fuentes);
        _fuentes = new Dictionary<string, FuenteExternaConfig>(StringComparer.Ordinal);
        foreach (var fuente in fuentes)
        {
            var alias = NormalizarAlias(fuente.Alias);
            if (alias.Length == 0)
            {
                throw new ArgumentException("El alias de la fuente es obligatorio.", nameof(fuentes));
            }

            _fuentes[alias] = fuente with { Alias = alias };
        }
    }

    public FuenteExternaConfig? Obtener(string aliasFuente)
    {
        var normalizado = NormalizarAlias(aliasFuente);
        return normalizado.Length > 0 && _fuentes.TryGetValue(normalizado, out var fuente)
            ? fuente
            : null;
    }

    public IReadOnlyList<FuenteExternaConfig> Listar() =>
        _fuentes.Values.OrderBy(fuente => fuente.Alias, StringComparer.Ordinal).ToList();

    public static string NormalizarAlias(string? alias) =>
        string.IsNullOrWhiteSpace(alias) ? string.Empty : alias.Trim().ToLowerInvariant();
}

/// <summary>Acceso a las fuentes declaradas en la configuración local o del despliegue.</summary>
public interface IConfiguracionFuentes
{
    FuenteExternaConfig? Obtener(string aliasFuente);

    IReadOnlyList<FuenteExternaConfig> Listar();
}

/// <summary>Normalización EAN/ISBN compartida con la validación del contrato del cliente.</summary>
public interface INormalizadorCodigo
{
    bool TryNormalizar(string? texto, out string? codigo, out string? motivo);
}

/// <summary>Respuesta de descarga acotada de una fuente externa.</summary>
public sealed record DescargaFuente(string Contenido, string TipoContenido, Uri UrlFinal);

/// <summary>
/// Descarga HTTP respetuosa con robots.txt, el ritmo y el tamaño máximo. No
/// levanta cabeceras de sesión ni registra URL o tokens en los errores.
/// </summary>
public interface IDescargadorFuente
{
    Task<DescargaFuente> DescargarAsync(
        Uri url,
        FuenteExternaConfig fuente,
        CancellationToken cancellationToken = default);
}

/// <summary>Elemento bruto leído por un adaptador antes de validar y normalizar.</summary>
public sealed record PropuestaFuente(
    string? Identificador,
    string? Url,
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    string? Numero,
    string? Edicion,
    string? Codigo);

/// <summary>Adaptador genérico por formato de fuente externa.</summary>
public interface IAdaptadorFuente
{
    FormatoFuenteExterna Formato { get; }

    Task<IReadOnlyList<PropuestaFuente>> LeerAsync(
        FuenteExternaConfig fuente,
        IDescargadorFuente descargador,
        CancellationToken cancellationToken = default);
}

/// <summary>Huella estable de los metadatos bibliográficos de una propuesta.</summary>
public static class HuellaFuente
{
    public static string Calcular(
        string coleccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        string? codigo)
    {
        var canonica = string.Join(
            '\u001f',
            coleccion.Trim().ToUpperInvariant(),
            titulo.Trim().ToUpperInvariant(),
            editorial.Trim().ToUpperInvariant(),
            numero?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            edicion?.Trim().ToUpperInvariant() ?? string.Empty,
            codigo?.Trim() ?? string.Empty);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonica)));
    }
}

/// <summary>Traducción entre los enums del dominio y los textos del contrato HTTP.</summary>
public static class ProcedenciaTextos
{
    public const string ApiJson = "api-json";
    public const string FeedJson = "feed-json";
    public const string SitemapProducto = "sitemap-producto";
    public const string CalendarioHtml = "calendario-html";

    public static FormatoFuenteExterna? ParsearFormato(string? texto) =>
        texto?.Trim().ToLowerInvariant() switch
        {
            ApiJson => FormatoFuenteExterna.ApiJson,
            FeedJson => FormatoFuenteExterna.FeedJson,
            SitemapProducto => FormatoFuenteExterna.SitemapProducto,
            CalendarioHtml => FormatoFuenteExterna.CalendarioHtml,
            _ => null,
        };

    public static string De(FormatoFuenteExterna formato) => formato switch
    {
        FormatoFuenteExterna.ApiJson => ApiJson,
        FormatoFuenteExterna.FeedJson => FeedJson,
        FormatoFuenteExterna.SitemapProducto => SitemapProducto,
        FormatoFuenteExterna.CalendarioHtml => CalendarioHtml,
        _ => ApiJson,
    };

    public static string De(EstadoFuenteExterna estado) => estado switch
    {
        EstadoFuenteExterna.Desconocida => "desconocida",
        EstadoFuenteExterna.Correcta => "correcta",
        EstadoFuenteExterna.ConError => "conError",
        _ => "desconocida",
    };

    public static string De(EstadoEjecucionSincronizacion estado) => estado switch
    {
        EstadoEjecucionSincronizacion.EnCurso => "enCurso",
        EstadoEjecucionSincronizacion.Correcta => "correcta",
        EstadoEjecucionSincronizacion.ConError => "conError",
        _ => "enCurso",
    };

    public static string De(TipoConflictoSincronizacion tipo) => tipo switch
    {
        TipoConflictoSincronizacion.CambioPropuesto => "cambioPropuesto",
        TipoConflictoSincronizacion.PosibleDuplicado => "posibleDuplicado",
        TipoConflictoSincronizacion.OverrideLocal => "overrideLocal",
        _ => "cambioPropuesto",
    };

    public static string De(EstadoConflictoSincronizacion estado) => estado switch
    {
        EstadoConflictoSincronizacion.Pendiente => "pendiente",
        EstadoConflictoSincronizacion.Aplicado => "aplicado",
        EstadoConflictoSincronizacion.Descartado => "descartado",
        _ => "pendiente",
    };

    public static AccionConflicto? ParsearAccion(string? texto) =>
        texto?.Trim().ToLowerInvariant() switch
        {
            "aplicar" => AccionConflicto.Aplicar,
            "descartar" => AccionConflicto.Descartar,
            "vincular" => AccionConflicto.Vincular,
            "crear" => AccionConflicto.Crear,
            _ => null,
        };

    public static string De(AccionConflicto accion) => accion switch
    {
        AccionConflicto.Aplicar => "aplicar",
        AccionConflicto.Descartar => "descartar",
        AccionConflicto.Vincular => "vincular",
        AccionConflicto.Crear => "crear",
        _ => "descartar",
    };

    public static EstadoConflictoSincronizacion? ParsearEstadoConflicto(string? texto) =>
        texto?.Trim().ToLowerInvariant() switch
        {
            null or "" or "pendiente" => EstadoConflictoSincronizacion.Pendiente,
            "aplicado" => EstadoConflictoSincronizacion.Aplicado,
            "descartado" => EstadoConflictoSincronizacion.Descartado,
            _ => null,
        };
}

/// <summary>Fuente configurada con su estado persistido, sin exponer URL ni secretos.</summary>
public sealed record FuenteExternaDto(
    string Alias,
    string Formato,
    bool Activa,
    bool Configurada,
    string UltimoEstado,
    DateTime? UltimaSincronizacionUtc,
    DateTime? UltimaSincronizacionCorrectaUtc,
    string? UltimoError);

/// <summary>Ejecución de sincronización con sus recuentos y error visible.</summary>
public sealed record EjecucionSincronizacionDto(
    Guid Id,
    string AliasFuente,
    DateTime FechaInicioUtc,
    DateTime? FechaFinUtc,
    string Estado,
    int Leidos,
    int Nuevas,
    int Actualizadas,
    int ConflictosCreados,
    int Obsoletos,
    int Invalidos,
    string? MensajeError);

/// <summary>Conflicto de sincronización que espera revisión o conserva su resolución.</summary>
public sealed record ConflictoSincronizacionDto(
    Guid Id,
    string AliasFuente,
    string IdentificadorExterno,
    string? UrlOrigen,
    string Tipo,
    string Estado,
    Guid? FichaBibliotecaId,
    Guid[] CandidatosIds,
    string Coleccion,
    string Titulo,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan,
    DateTime FechaDeteccionUtc,
    DateTime? FechaResolucionUtc,
    string? AccionResolucion);

/// <summary>Procedencia de una ficha: mapeos externos y campos corregidos localmente.</summary>
public sealed record MapeoExternoDto(
    Guid Id,
    Guid FichaBibliotecaId,
    string AliasFuente,
    string IdentificadorExterno,
    string? UrlOrigen,
    DateTime FechaConsultaUtc,
    string Huella,
    bool Obsoleta);

/// <summary>Procedencia completa de una ficha del Catálogo.</summary>
public sealed record ProcedenciaFichaDto(
    Guid FichaBibliotecaId,
    bool TieneCodigoEan,
    MapeoExternoDto[] Mapeos,
    string[] CamposCorregidos);

/// <summary>Lectura administrativa de fuentes, ejecuciones, conflictos y procedencia.</summary>
public interface IFuentesAdminReader
{
    Task<IReadOnlyList<FuenteExternaDto>> ListarFuentesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EjecucionSincronizacionDto>> ListarEjecucionesAsync(
        string? aliasFuente,
        int limite,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConflictoSincronizacionDto>> ListarConflictosAsync(
        EstadoConflictoSincronizacion? estado,
        CancellationToken cancellationToken = default);

    Task<ProcedenciaFichaDto?> ObtenerProcedenciaAsync(
        Guid fichaId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Sincroniza fuentes configuradas contra el Catálogo local, conserva la
/// procedencia, deja en cola los cambios que requieren revisión y resuelve
/// conflictos sin perder asociaciones de cuenta ni overrides locales.
/// </summary>
public interface ISincronizacionCatalogo
{
    Task<ResultadoSincronizacion> SincronizarAsync(
        string? aliasFuente,
        CancellationToken cancellationToken = default);

    Task<ResultadoResolucionConflicto> ResolverConflictoAsync(
        Guid conflictoId,
        AccionConflicto accion,
        Guid? fichaId,
        CancellationToken cancellationToken = default);

    Task<bool> RetirarMapeoAsync(Guid mapeoId, CancellationToken cancellationToken = default);
}
