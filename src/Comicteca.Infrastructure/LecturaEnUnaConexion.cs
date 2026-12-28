using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Ejecuta una lectura con varias consultas sobre una sola conexión física.
/// Abrir una vez y cerrar al terminar evita pagar un inicio de sesión por consulta
/// y mantiene la lectura bajo una sola instantánea de SQLite.
/// </summary>
internal static class LecturaEnUnaConexion
{
    public static async Task<T> EjecutarAsync<T>(
        this ComictecaDbContext db,
        Func<Task<T>> lectura,
        CancellationToken cancellationToken = default)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            return await lectura();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
