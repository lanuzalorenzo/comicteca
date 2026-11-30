using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

public sealed class EfSerieReader(ComictecaDbContext db) : ISerieReader
{
    public async Task<IReadOnlyList<SerieDto>> ListarAsync(CancellationToken cancellationToken = default)
    {
        var series = await db.Series
            .AsNoTracking()
            .Include(serie => serie.Tomos)
            .OrderBy(serie => serie.Titulo)
            .ToListAsync(cancellationToken);

        return series.Select(ADto).ToList();
    }

    public async Task<SerieDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var serie = await db.Series
            .AsNoTracking()
            .Include(candidata => candidata.Tomos)
            .FirstOrDefaultAsync(candidata => candidata.Id == id, cancellationToken);

        return serie is null ? null : ADto(serie);
    }

    // Mismo orden de tomos y mismos números que el listado: la ficha y la
    // tarjeta no pueden contar la serie de dos formas.
    private static SerieDto ADto(Serie serie)
    {
        var tomos = serie.Tomos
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
