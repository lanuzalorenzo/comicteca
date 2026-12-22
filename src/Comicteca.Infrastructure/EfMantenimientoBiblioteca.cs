using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Mantenimiento de la Biblioteca sobre EF Core. Valida con
/// <see cref="ValidadorImportacionBiblioteca"/> dentro de una transacción y solo guarda si
/// todas las filas son válidas; cualquier error deja la base intacta.
/// </summary>
public sealed class EfMantenimientoBiblioteca(ComictecaDbContext db) : IMantenimientoBiblioteca
{
    public async Task<ResultadoImportacionBiblioteca> ImportarCsvAsync(
        string contenidoCsv,
        CancellationToken cancellationToken = default)
    {
        var lectura = LectorCsvBiblioteca.Leer(contenidoCsv);
        if (lectura.Errores.Count > 0)
        {
            return ResultadoImportacionBiblioteca.Rechazada(lectura.Errores);
        }

        return await ImportarAsync(lectura.Filas, cancellationToken);
    }

    public async Task<ResultadoImportacionBiblioteca> ImportarAsync(
        IReadOnlyList<FilaImportacionBiblioteca> filas,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var colecciones = await db.ColeccionesBiblioteca.ToListAsync(cancellationToken);
        var obras = await db.ObrasBiblioteca.ToListAsync(cancellationToken);
        var fichas = await db.FichasBiblioteca.ToListAsync(cancellationToken);
        var tomos = await db.Tomos.AsNoTracking().ToListAsync(cancellationToken);

        var estado = new EstadoBibliotecaImportacion(
            colecciones
                .Select(coleccion => new ColeccionEnBiblioteca(coleccion.Id, coleccion.Nombre))
                .ToList(),
            obras
                .Select(obra => new ObraEnBiblioteca(obra.Id, obra.ColeccionId, obra.Titulo))
                .ToList(),
            fichas
                .Select(ficha => new FichaEnBiblioteca(
                    ficha.Id,
                    ficha.ObraId,
                    ficha.Editorial,
                    ficha.Numero,
                    ficha.Edicion,
                    ficha.CodigoEan?.Valor))
                .ToList(),
            tomos
                .Select(tomo => new TomoEnBiblioteca(tomo.Id, tomo.FichaBibliotecaId, tomo.Codigo?.Valor))
                .ToList());

        var validacion = ValidadorImportacionBiblioteca.Validar(filas, estado);
        if (!validacion.EsValida || validacion.Plan is null)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoImportacionBiblioteca.Rechazada(validacion.Errores);
        }

        var plan = validacion.Plan;
        var fichasPorId = fichas.ToDictionary(ficha => ficha.Id);

        try
        {
            foreach (var coleccion in plan.ColeccionesNuevas)
            {
                db.ColeccionesBiblioteca.Add(new ColeccionBiblioteca(coleccion.Id, coleccion.Nombre));
            }

            foreach (var obra in plan.ObrasNuevas)
            {
                db.ObrasBiblioteca.Add(new ObraBiblioteca(obra.Id, obra.ColeccionId, obra.Titulo));
            }

            foreach (var ficha in plan.FichasNuevas)
            {
                db.FichasBiblioteca.Add(new FichaBiblioteca(
                    ficha.Id,
                    ficha.ObraId,
                    ficha.Editorial,
                    ficha.Numero,
                    ficha.Edicion,
                    ficha.CodigoEan is null ? null : new CodigoEan(ficha.CodigoEan)));
            }

            if (plan.FichasCorregidas.Count > 0)
            {
                var idsCorregidos = plan.FichasCorregidas.Select(correccion => correccion.Id).ToHashSet();
                var tomosEnlazados = await db.Tomos
                    .Where(tomo => tomo.FichaBibliotecaId.HasValue && idsCorregidos.Contains(tomo.FichaBibliotecaId.Value))
                    .ToListAsync(cancellationToken);

                foreach (var correccion in plan.FichasCorregidas)
                {
                    if (!fichasPorId.TryGetValue(correccion.Id, out var ficha))
                    {
                        await transaccion.RollbackAsync(CancellationToken.None);
                        return ResultadoImportacionBiblioteca.Rechazada(
                        [
                            new ErrorImportacionBiblioteca(
                                0,
                                "Importación",
                                "La ficha a corregir ya no existe en la biblioteca.")
                        ]);
                    }

                    var codigo = correccion.CodigoEan is null ? null : new CodigoEan(correccion.CodigoEan);
                    var entrada = db.Entry(ficha);

                    entrada.Property(otra => otra.ObraId).CurrentValue = correccion.ObraId;
                    entrada.Property(otra => otra.ObraId).IsModified = true;
                    entrada.Property(otra => otra.Editorial).CurrentValue = correccion.Editorial;
                    entrada.Property(otra => otra.Editorial).IsModified = true;
                    entrada.Property(otra => otra.Numero).CurrentValue = correccion.Numero;
                    entrada.Property(otra => otra.Numero).IsModified = true;
                    entrada.Property(otra => otra.Edicion).CurrentValue = correccion.Edicion;
                    entrada.Property(otra => otra.Edicion).IsModified = true;
                    entrada.Property(otra => otra.CodigoEan).CurrentValue = codigo;
                    entrada.Property(otra => otra.CodigoEan).IsModified = true;

                    foreach (var tomo in tomosEnlazados.Where(tomo => tomo.FichaBibliotecaId == correccion.Id))
                    {
                        var entradaTomo = db.Entry(tomo);
                        entradaTomo.Property(otro => otro.Codigo).CurrentValue = codigo;
                        entradaTomo.Property(otro => otro.Codigo).IsModified = true;
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return ResultadoImportacionBiblioteca.Rechazada(
            [
                new ErrorImportacionBiblioteca(
                    0,
                    "Importación",
                    "No se pudo guardar la importación completa; no se aplicó ningún cambio.")
            ]);
        }

        return new ResultadoImportacionBiblioteca(
            true,
            plan.FichasNuevas.Count,
            plan.FichasCorregidas.Count,
            []);
    }
}
