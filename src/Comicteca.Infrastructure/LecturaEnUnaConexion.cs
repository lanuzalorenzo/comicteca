using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Ejecuta una lectura con varias consultas sobre una sola conexión física.
/// El ADR 0003 desactiva la agrupación para no impedir la auto-pausa de Azure SQL;
/// abrir una vez y cerrar al terminar evita pagar un inicio de sesión por consulta.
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
