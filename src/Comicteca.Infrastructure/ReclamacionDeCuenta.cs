using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Pasa las asociaciones creadas por la migración con la cuenta marcador a la cuenta
/// permitida. Si la cuenta destino ya tiene la ficha, conserva la suya y retira la
/// marcador. Se ejecuta al arrancar, antes de atender peticiones.
/// </summary>
public static class ReclamacionDeCuenta
{
    public static async Task<int> ReclamarAsync(
        ComictecaDbContext db,
        string cuentaDestino,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cuentaDestino))
        {
            return 0;
        }

        var destino = cuentaDestino.Trim();
        var marcador = AsociacionCuenta.CuentaDeMigracion;
        if (string.Equals(destino, marcador, StringComparison.Ordinal))
        {
            return 0;
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var pendientes = await db.AsociacionesCuenta
            .Where(asociacion => asociacion.CuentaId == marcador)
            .ToListAsync(cancellationToken);
        if (pendientes.Count == 0)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return 0;
        }

        var fichasPendientes = pendientes.Select(asociacion => asociacion.FichaBibliotecaId).ToList();
        var existentes = await db.AsociacionesCuenta
            .Where(asociacion => asociacion.CuentaId == destino
                && fichasPendientes.Contains(asociacion.FichaBibliotecaId))
            .Select(asociacion => asociacion.FichaBibliotecaId)
            .ToListAsync(cancellationToken);
        var yaTiene = existentes.ToHashSet();

        var reclamadas = 0;
        foreach (var asociacion in pendientes)
        {
            if (yaTiene.Contains(asociacion.FichaBibliotecaId))
            {
                db.AsociacionesCuenta.Remove(asociacion);
                continue;
            }

            asociacion.CambiarCuenta(destino);
            reclamadas++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return reclamadas;
    }
}
