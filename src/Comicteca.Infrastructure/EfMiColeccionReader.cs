using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Lectura de «Mi colección» sobre EF Core: cruza el catálogo con las asociaciones
/// de la cuenta. No modifica el catálogo ni crea entidades.
/// </summary>
public sealed class EfMiColeccionReader(ComictecaDbContext db) : IMiColeccionReader
{
    public Task<PaginaDeMiColeccionDto> ListarAsync(
        string cuentaId,
        ConsultaMiColeccion consulta,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            () => ListarPaginaAsync(cuentaId, consulta, cancellationToken),
            cancellationToken);

    private async Task<PaginaDeMiColeccionDto> ListarPaginaAsync(
        string cuentaId,
        ConsultaMiColeccion consulta,
        CancellationToken cancellationToken)
    {
        var asociadas =
            from ficha in db.FichasBiblioteca.AsNoTracking()
            join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
            join asociacion in db.AsociacionesCuenta.AsNoTracking()
                on ficha.Id equals asociacion.FichaBibliotecaId
            where asociacion.CuentaId == cuentaId
            select new { Ficha = ficha, Obra = obra, Asociacion = asociacion };

        // El filtro se traduce a LOWER() en SQL para no depender de la intercalación.
#pragma warning disable CA1304, CA1311, CA1862
        if (consulta.Editorial is not null)
        {
            var editorial = consulta.Editorial.ToLowerInvariant();
            asociadas = asociadas.Where(fila => fila.Ficha.Editorial.ToLower() == editorial);
        }

        if (consulta.Texto is not null)
        {
            var texto = consulta.Texto.ToLowerInvariant();
            asociadas = asociadas.Where(fila =>
                fila.Obra.Titulo.ToLower().Contains(texto) ||
                fila.Ficha.Editorial.ToLower().Contains(texto));
        }
#pragma warning restore CA1304, CA1311, CA1862

        var grupos = asociadas
            .GroupBy(fila => new { fila.Ficha.ObraId, fila.Obra.Titulo, fila.Ficha.Editorial })
            .Select(grupo => new
            {
                grupo.Key.ObraId,
                grupo.Key.Titulo,
                grupo.Key.Editorial,
                Tengo = grupo.Count(fila => fila.Asociacion.Tengo),
                Leido = grupo.Count(fila => fila.Asociacion.Leido),
            });

        var total = await grupos.CountAsync(cancellationToken);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)consulta.PorPagina));
        var pagina = Math.Clamp(consulta.Pagina, 1, totalPaginas);

        var entidades = await grupos
            .OrderBy(grupo => grupo.Titulo)
            .ThenBy(grupo => grupo.Editorial)
            .ThenBy(grupo => grupo.ObraId)
            .Skip((pagina - 1) * consulta.PorPagina)
            .Take(consulta.PorPagina)
            .ToListAsync(cancellationToken);

        var ids = entidades.Select(grupo => grupo.ObraId).Distinct().ToList();
        var fichasDeCatalogo = ids.Count == 0
            ? []
            : await db.FichasBiblioteca.AsNoTracking()
                .Where(ficha => ids.Contains(ficha.ObraId))
                .Select(ficha => new { ficha.ObraId, ficha.Editorial })
                .ToListAsync(cancellationToken);

        var totalesPorGrupo = fichasDeCatalogo
            .GroupBy(ficha => (ficha.ObraId, Editorial: Normalizar(ficha.Editorial)))
            .ToDictionary(grupo => grupo.Key, grupo => grupo.Count());

        var dtos = entidades
            .Select(grupo => new GrupoMiColeccionDto(
                grupo.ObraId,
                grupo.Titulo,
                grupo.Editorial,
                grupo.Tengo,
                grupo.Leido,
                totalesPorGrupo.GetValueOrDefault(
                    (grupo.ObraId, Normalizar(grupo.Editorial)))))
            .ToList();

        var totales = await db.AsociacionesCuenta.AsNoTracking()
            .Where(asociacion => asociacion.CuentaId == cuentaId)
            .GroupBy(_ => 1)
            .Select(grupo => new
            {
                Tengo = grupo.Count(asociacion => asociacion.Tengo),
                Leido = grupo.Count(asociacion => asociacion.Leido),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var editoriales = await (
                from asociacion in db.AsociacionesCuenta.AsNoTracking()
                join ficha in db.FichasBiblioteca.AsNoTracking()
                    on asociacion.FichaBibliotecaId equals ficha.Id
                where asociacion.CuentaId == cuentaId
                select ficha.Editorial)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new PaginaDeMiColeccionDto(
            dtos,
            pagina,
            consulta.PorPagina,
            total,
            totales?.Tengo ?? 0,
            totales?.Leido ?? 0,
            editoriales
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(editorial => editorial, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    public Task<ObraMiColeccionDto?> ObtenerObraAsync(
        string cuentaId,
        Guid obraId,
        string editorial,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
            {
                var editorialLimpia = editorial.Trim();
                if (obraId == Guid.Empty || editorialLimpia.Length == 0)
                {
                    return null;
                }

                var obra = await (
                        from candidata in db.ObrasBiblioteca.AsNoTracking()
                        join coleccion in db.ColeccionesBiblioteca.AsNoTracking()
                            on candidata.ColeccionId equals coleccion.Id
                        where candidata.Id == obraId
                        select new { Obra = candidata, Coleccion = coleccion })
                    .FirstOrDefaultAsync(cancellationToken);
                if (obra is null)
                {
                    return null;
                }

#pragma warning disable CA1304, CA1311, CA1862
                var editorialNormalizada = editorialLimpia.ToLowerInvariant();
                var fichas = await db.FichasBiblioteca.AsNoTracking()
                    .Where(ficha => ficha.ObraId == obraId
                        && ficha.Editorial.ToLower() == editorialNormalizada)
                    .OrderBy(ficha => ficha.Numero)
                    .ThenBy(ficha => ficha.Edicion)
                    .ThenBy(ficha => ficha.Id)
                    .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

                if (fichas.Count == 0)
                {
                    return null;
                }

                var ids = fichas.Select(ficha => ficha.Id).ToList();
                var asociaciones = await db.AsociacionesCuenta.AsNoTracking()
                    .Where(asociacion => asociacion.CuentaId == cuentaId
                        && ids.Contains(asociacion.FichaBibliotecaId))
                    .ToListAsync(cancellationToken);
                var porFicha = asociaciones.ToDictionary(asociacion => asociacion.FichaBibliotecaId);

                var dtos = fichas
                    .Select(ficha =>
                    {
                        porFicha.TryGetValue(ficha.Id, out var asociacion);
                        return ADto(
                            ficha,
                            obra.Obra,
                            obra.Coleccion,
                            asociacion?.Tengo ?? false,
                            asociacion?.Leido ?? false);
                    })
                    .ToList();

                return new ObraMiColeccionDto(
                    obra.Obra.Id,
                    obra.Obra.Titulo,
                    obra.Coleccion.Id,
                    obra.Coleccion.Nombre,
                    fichas[0].Editorial,
                    dtos);
            },
            cancellationToken);

    public Task<FichaConEstadoDto?> BuscarPorCodigoAsync(
        string cuentaId,
        string codigo,
        CancellationToken cancellationToken = default) =>
        db.EjecutarAsync(
            async () =>
            {
                var ean = new CodigoEan(codigo);
                var encontrada = await (
                        from ficha in db.FichasBiblioteca.AsNoTracking()
                        join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
                        join coleccion in db.ColeccionesBiblioteca.AsNoTracking()
                            on obra.ColeccionId equals coleccion.Id
                        from asociacion in db.AsociacionesCuenta.AsNoTracking()
                            .Where(candidata =>
                                candidata.FichaBibliotecaId == ficha.Id &&
                                candidata.CuentaId == cuentaId)
                            .DefaultIfEmpty()
                        where ficha.CodigoEan == ean
                        select new
                        {
                            Ficha = ficha,
                            Obra = obra,
                            Coleccion = coleccion,
                            Asociacion = asociacion,
                        })
                    .FirstOrDefaultAsync(cancellationToken);

                return encontrada is null
                    ? null
                    : ADto(
                        encontrada.Ficha,
                        encontrada.Obra,
                        encontrada.Coleccion,
                        encontrada.Asociacion?.Tengo ?? false,
                        encontrada.Asociacion?.Leido ?? false);
            },
            cancellationToken);

    private static FichaConEstadoDto ADto(
        FichaBiblioteca ficha,
        ObraBiblioteca obra,
        ColeccionBiblioteca coleccion,
        bool tengo,
        bool leido) =>
        new(
            ficha.Id,
            obra.Id,
            obra.Titulo,
            coleccion.Id,
            coleccion.Nombre,
            ficha.Editorial,
            ficha.Numero,
            ficha.Edicion,
            ficha.CodigoEan?.Valor,
            tengo,
            leido);

    private static string Normalizar(string valor) => valor.Trim().ToUpperInvariant();
}
