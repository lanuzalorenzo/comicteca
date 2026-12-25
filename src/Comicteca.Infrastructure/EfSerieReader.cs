using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

public sealed class EfSerieReader(ComictecaDbContext db) : ISerieReader
{
    public Task<PaginaDeSeriesDto> ListarAsync(
        ConsultaDeSeries consulta,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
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
                var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)consulta.PorPagina));
                var pagina = Math.Clamp(consulta.Pagina, 1, totalPaginas);

                var entidades = await series
                    .OrderBy(serie => serie.Titulo)
                    .ThenBy(serie => serie.Id)
                    .Skip((pagina - 1) * consulta.PorPagina)
                    .Take(consulta.PorPagina)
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
                var fichas = await CargarFichasAsync(tomos, cancellationToken);

                var dtos = entidades
                    .Select(serie => ADto(serie, porSerie.GetValueOrDefault(serie.Id, []), fichas))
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
                    consulta.PorPagina,
                    total,
                    totalSeries,
                    totalTomos,
                    editoriales
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(editorial => editorial, StringComparer.OrdinalIgnoreCase)
                        .ToList());
            },
            cancellationToken);

    public Task<SerieDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
            {
                var serie = await db.Series
                    .AsNoTracking()
                    .Include(candidata => candidata.Tomos)
                    .FirstOrDefaultAsync(candidata => candidata.Id == id, cancellationToken);

                if (serie is null)
                {
                    return null;
                }

                var fichas = await CargarFichasAsync(serie.Tomos, cancellationToken);
                return ADto(serie, serie.Tomos, fichas);
            },
            cancellationToken);

    public Task<TomoPorCodigoDto?> ObtenerPorCodigoAsync(
        string codigo,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
            {
                var ean = new CodigoEan(codigo);
                var encontrado = await (
                        from tomo in db.Tomos.AsNoTracking()
                        join serie in db.Series.AsNoTracking() on tomo.SerieId equals serie.Id
                        where tomo.Codigo == ean
                        select new { Tomo = tomo, Serie = serie })
                    .FirstOrDefaultAsync(cancellationToken);

                if (encontrado is null)
                {
                    return null;
                }

                var fichas = await CargarFichasAsync([encontrado.Tomo], cancellationToken);
                var tomoDto = ADtoTomo(encontrado.Tomo, fichas);
                return new TomoPorCodigoDto(
                    new TomoEncontradoDto(encontrado.Tomo.Id, ean.Valor, tomoDto.Numero, tomoDto.Edicion),
                    new SerieResumenDto(encontrado.Serie.Id, encontrado.Serie.Titulo, encontrado.Serie.Editorial));
            },
            cancellationToken);

    // Mismo orden de tomos y mismos números que el listado: la ficha y la
    // tarjeta no pueden contar la serie de dos formas.
    private static SerieDto ADto(
        Serie serie,
        IEnumerable<Tomo> tomosDeLaSerie,
        IReadOnlyDictionary<Guid, FichaDeCatalogo> fichas)
    {
        var tomos = tomosDeLaSerie
            .Select(tomo => ADtoTomo(tomo, fichas))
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

    private async Task<Dictionary<Guid, FichaDeCatalogo>> CargarFichasAsync(
        IEnumerable<Tomo> tomos,
        CancellationToken cancellationToken)
    {
        var ids = tomos
            .Where(tomo => tomo.FichaBibliotecaId is not null)
            .Select(tomo => tomo.FichaBibliotecaId!.Value)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        var filas = await (
                from ficha in db.FichasBiblioteca.AsNoTracking()
                join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
                where ids.Contains(ficha.Id)
                select new { Ficha = ficha, Obra = obra })
            .ToListAsync(cancellationToken);

        return filas.ToDictionary(
            fila => fila.Ficha.Id,
            fila => new FichaDeCatalogo(
                fila.Ficha.Id,
                fila.Obra.Titulo,
                fila.Ficha.Editorial,
                fila.Ficha.Numero,
                fila.Ficha.Edicion,
                fila.Ficha.CodigoEan?.Valor));
    }

    private static TomoDto ADtoTomo(Tomo tomo, IReadOnlyDictionary<Guid, FichaDeCatalogo> fichas)
    {
        if (tomo.FichaBibliotecaId is { } fichaId)
        {
            if (!fichas.TryGetValue(fichaId, out var ficha))
            {
                throw new InvalidOperationException(
                    $"La ficha de Biblioteca {fichaId} del tomo {tomo.Id} no existe.");
            }

            return new TomoDto(
                tomo.Id,
                ficha.Numero,
                ficha.Edicion,
                ficha.Id,
                ficha.Titulo,
                ficha.Editorial,
                ficha.CodigoEan);
        }

        // Solo las filas heredadas sin ficha usan los campos explícitos hasta la conciliación.
        return new TomoDto(
            tomo.Id,
            tomo.NumeroHeredado,
            tomo.EdicionHeredada,
            null,
            null,
            null,
            tomo.Codigo?.Valor);
    }

    private sealed record FichaDeCatalogo(
        Guid Id,
        string Titulo,
        string Editorial,
        int? Numero,
        string? Edicion,
        string? CodigoEan);
}
