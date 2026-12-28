namespace Comicteca.Api;

/// <summary>
/// Decide la cadena de conexión de SQLite antes de construir el host. Vive fuera de
/// <c>Program</c> para poder probarlo sin arrancar la API ni leer variables de entorno.
/// </summary>
public static class ConfiguracionDatos
{
    public const string CadenaPorDefecto = "Data Source=comicteca.db";

    public static string Cadena(string? cadena) =>
        string.IsNullOrWhiteSpace(cadena) ? CadenaPorDefecto : cadena.Trim();
}
