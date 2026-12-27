using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

internal static class ProcedenciaMapeo
{
    public static EjecucionSincronizacionDto Dto(EjecucionSincronizacion ejecucion) =>
        new(
            ejecucion.Id,
            ejecucion.AliasFuente,
            ejecucion.FechaInicioUtc,
            ejecucion.FechaFinUtc,
            ProcedenciaTextos.De(ejecucion.Estado),
            ejecucion.Leidos,
            ejecucion.Nuevas,
            ejecucion.Actualizadas,
            ejecucion.ConflictosCreados,
            ejecucion.Obsoletos,
            ejecucion.Invalidos,
            ejecucion.MensajeError);

    public static ConflictoSincronizacionDto Dto(ConflictoSincronizacion conflicto) =>
        new(
            conflicto.Id,
            conflicto.AliasFuente,
            conflicto.IdentificadorExterno,
            conflicto.UrlOrigen,
            ProcedenciaTextos.De(conflicto.Tipo),
            ProcedenciaTextos.De(conflicto.Estado),
            conflicto.FichaBibliotecaId,
            conflicto.Candidatos().ToArray(),
            conflicto.Coleccion,
            conflicto.Titulo,
            conflicto.Editorial,
            conflicto.Numero,
            conflicto.Edicion,
            conflicto.CodigoEan?.Valor,
            conflicto.FechaDeteccionUtc,
            conflicto.FechaResolucionUtc,
            conflicto.AccionResolucion);

    public static MapeoExternoDto Dto(MapeoExterno mapeo) =>
        new(
            mapeo.Id,
            mapeo.FichaBibliotecaId,
            mapeo.AliasFuente,
            mapeo.IdentificadorExterno,
            mapeo.UrlOrigen,
            mapeo.FechaConsultaUtc,
            mapeo.Huella,
            mapeo.Obsoleta);
}

/// <summary>
/// Lectura administrativa de fuentes, ejecuciones, conflictos y procedencia.
/// Las lecturas con más de una consulta abren una sola conexión física.
/// </summary>
public sealed class EfFuentesAdminReader(
    ComictecaDbContext db,
    IConfiguracionFuentes configuracion) : IFuentesAdminReader
{
    public async Task<IReadOnlyList<FuenteExternaDto>> ListarFuentesAsync(
        CancellationToken cancellationToken = default)
    {
        var guardadas = await db.FuentesCatalogo
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var porAlias = guardadas.ToDictionary(fuente => fuente.Alias, StringComparer.Ordinal);
        var resultado = new List<FuenteExternaDto>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);

        foreach (var fuente in configuracion.Listar())
        {
            var alias = ConfiguracionFuentes.NormalizarAlias(fuente.Alias);
            if (alias.Length == 0 || !vistos.Add(alias))
            {
                continue;
            }

            porAlias.TryGetValue(alias, out var guardada);
            var formato = fuente.Formato is not null
                ? ProcedenciaTextos.De(fuente.Formato.Value)
                : string.IsNullOrWhiteSpace(fuente.FormatoTexto)
                    ? "desconocido"
                    : fuente.FormatoTexto.Trim().ToLowerInvariant();
            resultado.Add(new FuenteExternaDto(
                alias,
                formato,
                fuente.Activa,
                true,
                guardada is null ? "desconocida" : ProcedenciaTextos.De(guardada.UltimoEstado),
                guardada?.UltimaSincronizacionUtc,
                guardada?.UltimaSincronizacionCorrectaUtc,
                guardada?.UltimoError));
        }

        foreach (var guardada in guardadas)
        {
            if (!vistos.Add(guardada.Alias))
            {
                continue;
            }

            resultado.Add(new FuenteExternaDto(
                guardada.Alias,
                ProcedenciaTextos.De(guardada.Formato),
                false,
                false,
                ProcedenciaTextos.De(guardada.UltimoEstado),
                guardada.UltimaSincronizacionUtc,
                guardada.UltimaSincronizacionCorrectaUtc,
                guardada.UltimoError));
        }

        return resultado
            .OrderBy(fuente => fuente.Alias, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<EjecucionSincronizacionDto>> ListarEjecucionesAsync(
        string? aliasFuente,
        int limite,
        CancellationToken cancellationToken = default)
    {
        var recortado = Math.Clamp(limite <= 0 ? 20 : limite, 1, 100);
        var consulta = db.EjecucionesSincronizacion.AsNoTracking();
        var alias = ConfiguracionFuentes.NormalizarAlias(aliasFuente);
        if (alias.Length > 0)
        {
            consulta = consulta.Where(ejecucion => ejecucion.AliasFuente == alias);
        }

        var ejecuciones = await consulta
            .OrderByDescending(ejecucion => ejecucion.FechaInicioUtc)
            .ThenByDescending(ejecucion => ejecucion.Id)
            .Take(recortado)
            .ToListAsync(cancellationToken);
        return ejecuciones.Select(ProcedenciaMapeo.Dto).ToList();
    }

    public async Task<IReadOnlyList<ConflictoSincronizacionDto>> ListarConflictosAsync(
        EstadoConflictoSincronizacion? estado,
        CancellationToken cancellationToken = default)
    {
        var consulta = db.ConflictosSincronizacion.AsNoTracking();
        if (estado is not null)
        {
            consulta = consulta.Where(conflicto => conflicto.Estado == estado.Value);
        }

        var conflictos = await consulta
            .OrderByDescending(conflicto => conflicto.FechaDeteccionUtc)
            .ThenByDescending(conflicto => conflicto.Id)
            .ToListAsync(cancellationToken);
        return conflictos.Select(ProcedenciaMapeo.Dto).ToList();
    }

    public async Task<ProcedenciaFichaDto?> ObtenerProcedenciaAsync(
        Guid fichaId,
        CancellationToken cancellationToken = default)
    {
        return await db.EjecutarAsync(async () =>
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking()
                .Where(otra => otra.Id == fichaId)
                .Select(otra => new { otra.Id, otra.CodigoEan })
                .SingleOrDefaultAsync(cancellationToken);
            if (ficha is null)
            {
                return null;
            }

            var mapeos = await db.MapeosExternos.AsNoTracking()
                .Where(mapeo => mapeo.FichaBibliotecaId == fichaId)
                .OrderBy(mapeo => mapeo.AliasFuente)
                .ThenBy(mapeo => mapeo.IdentificadorExterno)
                .ToListAsync(cancellationToken);
            var correccion = await db.CorreccionesLocales.AsNoTracking()
                .SingleOrDefaultAsync(otra => otra.FichaBibliotecaId == fichaId, cancellationToken);
            return new ProcedenciaFichaDto(
                ficha.Id,
                ficha.CodigoEan is not null,
                mapeos.Select(ProcedenciaMapeo.Dto).ToArray(),
                correccion?.Campos().ToArray() ?? []);
        }, cancellationToken);
    }
}
