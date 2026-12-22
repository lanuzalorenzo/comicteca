using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>Lectura sin seguimiento de la cuarentena. No modifica ni concilia filas.</summary>
public sealed class EfCuarentenaReader(ComictecaDbContext db) : ICuarentenaReader
{
    public async Task<IReadOnlyList<FilaCuarentenaDto>> ListarAsync(CancellationToken cancellationToken = default)
    {
        var filas = await db.Cuarentena
            .AsNoTracking()
            .OrderBy(fila => fila.Serie)
            .ThenBy(fila => fila.Editorial)
            .ThenBy(fila => fila.Numero)
            .ThenBy(fila => fila.Edicion)
            .ThenBy(fila => fila.Id)
            .ToListAsync(cancellationToken);

        return filas
            .Select(fila => new FilaCuarentenaDto(
                fila.Id,
                fila.Serie,
                fila.Editorial,
                fila.Numero,
                fila.Edicion,
                fila.Codigo?.Valor,
                FilaEnCuarentena.MarcaSinConciliar))
            .ToList();
    }
}
