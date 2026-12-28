using Comicteca.Infrastructure.SqlServer;

namespace Comicteca.Api;

/// <summary>
/// Decide el proveedor y la cadena antes de construir el host. Vive fuera de <c>Program</c>
/// para poder probarlo sin arrancar la API ni leer variables de entorno.
/// </summary>
public static class ConfiguracionDatos
{
    public const string CadenaPorDefecto = "Data Source=comicteca.db";

    public static bool UsaSqlServer(string? proveedor) =>
        proveedor switch
        {
            null or "" => false,
            var valor when string.Equals(valor, "Sqlite", StringComparison.OrdinalIgnoreCase) => false,
            var valor when string.Equals(valor, "SqlServer", StringComparison.OrdinalIgnoreCase) => true,
            var valor => throw new InvalidOperationException($"Proveedor de datos desconocido: {valor}.")
        };

    /// <summary>Cadena de SQLite sin proveedor explícito; se conserva por compatibilidad.</summary>
    public static string Cadena(string? cadena) => Cadena(cadena, usarSqlServer: false);

    public static string Cadena(string? cadena, bool usarSqlServer)
    {
        if (!string.IsNullOrWhiteSpace(cadena))
        {
            var recortada = cadena.Trim();
            return usarSqlServer ? SqlServerComicteca.ValidarCadena(recortada, "Comicteca") : recortada;
        }

        return usarSqlServer
            ? throw new InvalidOperationException("Falta la cadena de conexión 'Comicteca' para Azure SQL.")
            : CadenaPorDefecto;
    }

    /// <summary>
    /// El esquema no lo cambia el usuario de la aplicación. En SQL Server la cadena de las
    /// migraciones es obligatoria y no puede ser la misma que la del servicio: si coinciden,
    /// el usuario de la API tendría DDL aunque se declare una segunda cadena. SQLite no tiene
    /// usuarios.
    /// </summary>
    public static string? CadenaMigraciones(
        string? cadenaMigraciones,
        bool usarSqlServer,
        string? cadenaAplicacion = null)
    {
        if (!usarSqlServer)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(cadenaMigraciones))
        {
            throw new InvalidOperationException(
                "Falta la cadena de conexión 'ComictecaMigraciones' para Azure SQL: las migraciones no se aplican con el usuario de la aplicación.");
        }

        var migraciones = SqlServerComicteca.ValidarCadena(cadenaMigraciones.Trim(), "ComictecaMigraciones");
        if (cadenaAplicacion is not null && SqlServerComicteca.MismaCadena(migraciones, cadenaAplicacion))
        {
            throw new InvalidOperationException(
                "La cadena de conexión 'ComictecaMigraciones' no puede ser la misma que la de la aplicación: el usuario del servicio no debe tener permiso de DDL.");
        }

        return migraciones;
    }
}
