using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

public sealed class EfSerieReader(ComictecaDbContext db) : ISerieReader
{
    public async Task<PaginaDeSeriesDto> ListarAsync(
        ConsultaDeSeries consulta,
        CancellationToken cancellationToken = default)
    {
        var series = db.Series.AsNoTracking();

        // El filtro se traduce a LOWER() en SQL para que la comparación no
        // dependa de la intercalación del proveedor; las reglas de CA no
        // entienden de traducción a SQL y aquí la cultura no interviene.
#pragma warning disable CA1304, CA1311, CA1862
        if (consulta.Editorial is not null)
        {
            var editorial = consulta.Editorial.ToLowerInvariant();
            series = series.Where(serie => serie.Editorial.ToLower() == editorial);
        }

        if (consulta.Texto is not null)
        {
            var texto = consulta.Texto.ToLowerInvariant();
            series = series.Where(serie =>
                serie.Titulo.ToLower().Contains(texto) ||
                serie.Editorial.ToLower().Contains(texto));
        }
#pragma warning restore CA1304, CA1311, CA1862

        var total = await series.CountAsync(cancellationToken);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)consulta.Tamano));
        var pagina = Math.Clamp(consulta.Pagina, 1, totalPaginas);

        var entidades = await series
            .OrderBy(serie => serie.Titulo)
            .ThenBy(serie => serie.Id)
            .Skip((pagina - 1) * consulta.Tamano)
            .Take(consulta.Tamano)
            .ToListAsync(cancellationToken);

        var ids = entidades.Select(serie => serie.Id).ToList();
        List<Tomo> tomos = [];
        if (ids.Count > 0)
        {
            tomos = await db.Tomos
                .AsNoTracking()
                .Where(tomo => ids.Contains(tomo.SerieId))
                .ToListAsync(cancellationToken);
        }

        var porSerie = tomos
            .GroupBy(tomo => tomo.SerieId)
            .ToDictionary(grupo => grupo.Key, grupo => grupo.AsEnumerable());

        var dtos = entidades
            .Select(serie => ADto(serie, porSerie.GetValueOrDefault(serie.Id, [])))
            .ToList();

        var totalSeries = await db.Series.AsNoTracking().CountAsync(cancellationToken);
        var totalTomos = await db.Tomos.AsNoTracking().CountAsync(cancellationToken);
        var editoriales = await db.Series
            .AsNoTracking()
            .Select(serie => serie.Editorial)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new PaginaDeSeriesDto(
            dtos,
            pagina,
            consulta.Tamano,
            total,
            totalSeries,
            totalTomos,
            editoriales
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(editorial => editorial, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    public async Task<SerieDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var serie = await db.Series
            .AsNoTracking()
            .Include(candidata => candidata.Tomos)
            .FirstOrDefaultAsync(candidata => candidata.Id == id, cancellationToken);

        return serie is null ? null : ADto(serie, serie.Tomos);
    }

    // Mismo orden de tomos y mismos números que el listado: la ficha y la
    // tarjeta no pueden contar la serie de dos formas.
    private static SerieDto ADto(Serie serie, IEnumerable<Tomo> tomosDeLaSerie)
    {
        var tomos = tomosDeLaSerie
            .Select(tomo => new TomoDto(tomo.Id, tomo.Numero, tomo.Edicion))
            .OrderBy(tomo => tomo.Numero)
            .ThenBy(tomo => tomo.Id)
            .ToList();

        return new SerieDto(
            serie.Id,
            serie.Titulo,
            serie.Editorial,
            tomos.Select(tomo => tomo.Numero).ToList(),
            tomos);
    }
}
