using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Guarda los estados «Tengo» y «Leído» de una cuenta sobre una ficha del catálogo.
/// Una escritura comprueba y guarda dentro de la misma transacción; quitar las dos
/// marcas elimina la asociación sin tocar la ficha.
/// </summary>
public sealed class EfEstadoCuentaWriter(ComictecaDbContext db) : IEstadoCuentaWriter
{
    public async Task<EstadoCuentaDto?> GuardarAsync(
        string cuentaId,
        Guid fichaBibliotecaId,
        bool tengo,
        bool leido,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cuentaId))
        {
            throw new ArgumentException("La cuenta de la escritura es obligatoria.", nameof(cuentaId));
        }

        var cuenta = cuentaId.Trim();

        for (var intento = 0; intento < 2; intento++)
        {
            db.ChangeTracker.Clear();
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

            var existeFicha = await db.FichasBiblioteca.AsNoTracking()
                .AnyAsync(ficha => ficha.Id == fichaBibliotecaId, cancellationToken);
            if (!existeFicha)
            {
                await transaccion.RollbackAsync(cancellationToken);
                return null;
            }

            var existente = await db.AsociacionesCuenta.SingleOrDefaultAsync(
                asociacion => asociacion.CuentaId == cuenta
                    && asociacion.FichaBibliotecaId == fichaBibliotecaId,
                cancellationToken);

            try
            {
                if (!tengo && !leido)
                {
                    if (existente is not null)
                    {
                        db.AsociacionesCuenta.Remove(existente);
                    }
                }
                else if (existente is not null)
                {
                    existente.Actualizar(tengo, leido);
                }
                else
                {
                    db.AsociacionesCuenta.Add(
                        new AsociacionCuenta(Guid.NewGuid(), cuenta, fichaBibliotecaId, tengo, leido));
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaccion.CommitAsync(cancellationToken);
                return new EstadoCuentaDto(tengo, leido);
            }
            catch (DbUpdateException) when (intento == 0)
            {
                // Otra petición pudo crear o borrar la misma asociación entre la
                // comprobación y el guardado: se reintenta una vez con el estado fresco.
                await transaccion.RollbackAsync(CancellationToken.None);
            }
        }

        throw new DbUpdateException("No se pudo guardar el estado de la cuenta.");
    }
}
