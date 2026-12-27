using Comicteca.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Api;

/// <summary>
/// Aplica el esquema de SQLite con su propia conexión y su propio contexto, para que el
/// <see cref="ComictecaDbContext"/> del servicio no sea quien ejecute las migraciones al
/// arrancar.
/// </summary>
public static class Migraciones
{
    public static async Task AplicarAsync(
        string cadena,
        CancellationToken cancellationToken = default)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite(cadena);
        await using var db = new ComictecaDbContext(opciones.Options);
        await db.Database.MigrateAsync(cancellationToken);
    }
}
