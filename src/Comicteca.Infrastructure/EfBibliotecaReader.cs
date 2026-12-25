using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>Lectura sin seguimiento de las fichas de la Biblioteca, sin red ni servicios externos.</summary>
public sealed class EfBibliotecaReader(ComictecaDbContext db) : IBibliotecaReader
{
    public Task<PaginaDeFichasBibliotecaDto> BuscarAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            () => BuscarPaginaAsync(consulta, cancellationToken),
            cancellationToken);

    public Task<ResultadoBusquedaBiblioteca> BuscarConExistenciaAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
            {
                var pagina = await BuscarPaginaAsync(consulta, cancellationToken);
                var existe = false;
                if (consulta.Codigo is not null && pagina.Total == 0)
                {
                    var ean = new CodigoEan(consulta.Codigo);
                    existe = await db.FichasBiblioteca
                        .AsNoTracking()
                        .AnyAsync(ficha => ficha.CodigoEan == ean, cancellationToken);
                }

                return new ResultadoBusquedaBiblioteca(pagina, existe);
            },
            cancellationToken);

    private async Task<PaginaDeFichasBibliotecaDto> BuscarPaginaAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken)
    {
        var fichas =
            from ficha in db.FichasBiblioteca.AsNoTracking()
            join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
            join coleccion in db.ColeccionesBiblioteca.AsNoTracking()
                on obra.ColeccionId equals coleccion.Id
            select new { Ficha = ficha, Obra = obra, Coleccion = coleccion };

        if (consulta.Codigo is not null)
        {
            var ean = new CodigoEan(consulta.Codigo);
            fichas = fichas.Where(fila => fila.Ficha.CodigoEan == ean);
        }

        // El filtro se traduce a LOWER() en SQL para que la comparación no
        // dependa de la intercalación del proveedor; las reglas de CA no
        // entienden de traducción a SQL y aquí la cultura no interviene.
#pragma warning disable CA1304, CA1311, CA1862
        if (consulta.Titulo is not null)
        {
            var titulo = consulta.Titulo.ToLowerInvariant();
            fichas = fichas.Where(fila => fila.Obra.Titulo.ToLower().Contains(titulo));
        }

        if (consulta.Coleccion is not null)
        {
            var coleccion = consulta.Coleccion.ToLowerInvariant();
            fichas = fichas.Where(fila => fila.Coleccion.Nombre.ToLower().Contains(coleccion));
        }

        if (consulta.Editorial is not null)
        {
            var editorial = consulta.Editorial.ToLowerInvariant();
            fichas = fichas.Where(fila => fila.Ficha.Editorial.ToLower().Contains(editorial));
        }
#pragma warning restore CA1304, CA1311, CA1862

        if (consulta.Numero is not null)
        {
            var numero = consulta.Numero.Value;
            fichas = fichas.Where(fila => fila.Ficha.Numero == numero);
        }

        var total = await fichas.CountAsync(cancellationToken);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)consulta.PorPagina));
        var pagina = Math.Clamp(consulta.Pagina, 1, totalPaginas);

        var entidades = await fichas
            .OrderBy(fila => fila.Obra.Titulo)
            .ThenBy(fila => fila.Ficha.Editorial)
            .ThenBy(fila => fila.Ficha.Numero)
            .ThenBy(fila => fila.Ficha.Edicion)
            .ThenBy(fila => fila.Ficha.Id)
            .Skip((pagina - 1) * consulta.PorPagina)
            .Take(consulta.PorPagina)
            .ToListAsync(cancellationToken);

        var dtos = entidades
            .Select(fila => ADto(fila.Ficha, fila.Obra, fila.Coleccion))
            .ToList();

        return new PaginaDeFichasBibliotecaDto(dtos, pagina, consulta.PorPagina, total);
    }

    public async Task<FichaBibliotecaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var encontrada = await (
                from ficha in db.FichasBiblioteca.AsNoTracking()
                join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
                join coleccion in db.ColeccionesBiblioteca.AsNoTracking() on obra.ColeccionId equals coleccion.Id
                where ficha.Id == id
                select new { Ficha = ficha, Obra = obra, Coleccion = coleccion })
            .FirstOrDefaultAsync(cancellationToken);

        return encontrada is null
            ? null
            : ADto(encontrada.Ficha, encontrada.Obra, encontrada.Coleccion);
    }

    private static FichaBibliotecaDto ADto(
        FichaBiblioteca ficha,
        ObraBiblioteca obra,
        ColeccionBiblioteca coleccion) =>
        new(
            ficha.Id,
            obra.Id,
            obra.Titulo,
            coleccion.Id,
            coleccion.Nombre,
            ficha.Editorial,
            ficha.Numero,
            ficha.Edicion,
            ficha.CodigoEan?.Valor);
}
