using System.Globalization;

namespace Comicteca.Client;

/// <summary>Fuente externa configurada con su estado persistido, sin URL ni secretos.</summary>
public sealed record FuenteExternaDto(
    string Alias,
    string Formato,
    bool Activa,
    bool Configurada,
    string UltimoEstado,
    DateTime? UltimaSincronizacionUtc,
    DateTime? UltimaSincronizacionCorrectaUtc,
    string? UltimoError);

/// <summary>Ejecución de sincronización de una fuente con sus recuentos.</summary>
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

/// <summary>Conflicto de sincronización pendiente de revisión o ya resuelto.</summary>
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

/// <summary>Mapeo externo de una ficha del Catálogo.</summary>
public sealed record MapeoExternoDto(
    Guid Id,
    Guid FichaBibliotecaId,
    string AliasFuente,
    string IdentificadorExterno,
    string? UrlOrigen,
    DateTime FechaConsultaUtc,
    string Huella,
    bool Obsoleta);

/// <summary>Procedencia de una ficha: mapeos externos y campos corregidos en local.</summary>
public sealed record ProcedenciaFichaDto(
    Guid FichaBibliotecaId,
    bool TieneCodigoEan,
    MapeoExternoDto[] Mapeos,
    string[] CamposCorregidos);

/// <summary>Resultado de una sincronización manual con una ejecución por fuente.</summary>
public sealed record ResultadoSincronizacionDto(EjecucionSincronizacionDto[] Ejecuciones);

/// <summary>Petición de sincronización manual; sin alias sincroniza todas las activas.</summary>
public sealed record PeticionSincronizarFuente(string? Alias);

/// <summary>Resolución de un conflicto pendiente.</summary>
public sealed record PeticionResolverConflicto(string? Accion, Guid? FichaId);

/// <summary>
/// Presentación y mensajes compartidos de fuentes externas, sincronización,
/// conflictos y procedencia. Web y Android muestran los mismos textos.
/// </summary>
public static class Fuentes
{
    public const string Titulo = "Fuentes y sincronización";
    public const string Cargando = "Cargando fuentes…";
    public const string Error = "No se pudieron consultar las fuentes. Inténtalo de nuevo.";
    public const string Reintentar = "Reintentar fuentes";
    public const string Explicacion =
        "Las fuentes externas son conectores con catálogos editoriales que se configuran fuera de la aplicación para traer datos al Catálogo local. No recuperan la colección personal.";
    public const string SinFuentes = "No hay fuentes externas configuradas.";
    public const string SinFuentesAyuda =
        "El Catálogo se mantiene a mano o con la importación CSV. Configura una fuente solo si quieres sincronizar novedades editoriales.";
    public const string SinConfigurada = "No configurada";
    public const string Sincronizar = "Sincronizar fuentes";
    public const string SincronizarFuente = "Sincronizar";
    public const string Sincronizando = "Sincronizando fuentes…";
    public const string Conflictos = "Conflictos pendientes";
    public const string SinConflictos = "No hay conflictos pendientes.";
    public const string Ejecuciones = "Últimas ejecuciones";
    public const string SinEjecuciones = "Todavía no hay ejecuciones.";
    public const string Procedencia = "Procedencia";
    public const string SinMapeos = "Esta ficha no tiene mapeos externos.";
    public const string SinCorrecciones = "Sin correcciones locales.";
    public const string RetirarMapeo = "Retirar mapeo";
    public const string Aplicar = "Aplicar";
    public const string Descartar = "Descartar";
    public const string Vincular = "Vincular";
    public const string Crear = "Crear ficha";
    public const string Corregidos = "Campos corregidos en local";
    public const string Mapeos = "Mapeos externos";
    public const string Obsoleta = "Obsoleta";
    public const string Activa = "Activa";
    public const string Inactiva = "Inactiva";
    public const string ErrorSincronizar = "No se pudo completar la sincronización.";
    public const string ErrorResolver = "No se pudo resolver el conflicto.";
    public const string ErrorRetirarMapeo = "No se pudo retirar el mapeo.";
    public const string CargandoProcedencia = "Cargando procedencia…";
    public const string ErrorProcedencia = "No se pudo consultar la procedencia de la ficha.";
    public const string SinFuentesActivas = "No hay fuentes activas que sincronizar.";
    public const string FuenteNoEncontrada = "La fuente externa no está configurada.";
    public const string ConflictoResuelto = "Conflicto resuelto.";
    public const string MapeoRetirado = "Mapeo retirado.";

    public static string SincronizacionCompletada(int ejecuciones) => ejecuciones switch
    {
        0 => SinFuentesActivas,
        1 => "Sincronización completada: 1 ejecución.",
        _ => $"Sincronización completada: {ejecuciones} ejecuciones.",
    };

    public static string EstadoFuente(string? estado) => estado?.Trim().ToLowerInvariant() switch
    {
        "correcta" => "Última sincronización correcta",
        "conerror" => "Última sincronización con error",
        _ => "Sin sincronizar",
    };

    public static string EstadoEjecucion(string? estado) => estado?.Trim().ToLowerInvariant() switch
    {
        "correcta" => "Correcta",
        "conerror" => "Con error",
        "encurso" => "En curso",
        _ => estado ?? "Desconocido",
    };

    public static string TipoConflicto(string? tipo) => tipo?.Trim().ToLowerInvariant() switch
    {
        "cambiopropuesto" => "Cambio propuesto",
        "posibleduplicado" => "Posible duplicado",
        "overridelocal" => "Corrección local",
        _ => tipo ?? "Conflicto",
    };

    public static string EstadoConflicto(string? estado) => estado?.Trim().ToLowerInvariant() switch
    {
        "aplicado" => "Aplicado",
        "descartado" => "Descartado",
        _ => "Pendiente",
    };

    public static string FormatoFuente(string? formato) => formato?.Trim().ToLowerInvariant() switch
    {
        "api-json" => "API JSON",
        "feed-json" => "Feed JSON",
        "sitemap-producto" => "Sitemap de producto",
        "calendario-html" => "Calendario HTML",
        _ => formato ?? "Desconocido",
    };

    public static string EstadoVisible(FuenteExternaDto fuente)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        if (!fuente.Activa)
        {
            return Inactiva;
        }

        var estado = EstadoFuente(fuente.UltimoEstado);
        return fuente.UltimaSincronizacionUtc is null
            ? estado
            : $"{estado} · {Fecha(fuente.UltimaSincronizacionUtc)}";
    }

    public static string ResumenEjecucion(EjecucionSincronizacionDto ejecucion)
    {
        ArgumentNullException.ThrowIfNull(ejecucion);
        return $"Leídos {ejecucion.Leidos} · Nuevas {ejecucion.Nuevas} · Actualizadas {ejecucion.Actualizadas} · "
            + $"Conflictos {ejecucion.ConflictosCreados} · Obsoletos {ejecucion.Obsoletos} · Inválidos {ejecucion.Invalidos}";
    }

    public static string DetalleConflicto(ConflictoSincronizacionDto conflicto)
    {
        ArgumentNullException.ThrowIfNull(conflicto);
        var tomo = conflicto.Numero is null ? "Tomo único" : $"Tomo {conflicto.Numero}";
        var edicion = string.IsNullOrWhiteSpace(conflicto.Edicion) ? string.Empty : $" · {conflicto.Edicion}";
        var codigo = string.IsNullOrWhiteSpace(conflicto.CodigoEan)
            ? string.Empty
            : $" · EAN/ISBN: {conflicto.CodigoEan}";
        return $"{conflicto.Titulo} · {conflicto.Editorial} · {conflicto.Coleccion} · {tomo}{edicion}{codigo}";
    }

    public static string DetalleMapeo(MapeoExternoDto mapeo)
    {
        ArgumentNullException.ThrowIfNull(mapeo);
        var origen = string.IsNullOrWhiteSpace(mapeo.UrlOrigen) ? "sin URL" : mapeo.UrlOrigen;
        var estado = mapeo.Obsoleta ? $" · {Obsoleta}" : string.Empty;
        return $"{mapeo.AliasFuente} · {mapeo.IdentificadorExterno} · {origen}{estado}";
    }

    public static string Fecha(DateTime? utc) =>
        utc is null
            ? string.Empty
            : utc.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}
