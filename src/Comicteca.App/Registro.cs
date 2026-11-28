using Serilog;
using Serilog.Formatting.Json;

namespace Comicteca.App;

/// <summary>
/// Registro estructurado a un archivo rotativo dentro del almacenamiento
/// privado de la aplicación. Los mensajes de la capa de API no llevan token,
/// cabeceras, cuerpo ni datos de la colección.
/// </summary>
public static class Registro
{
    public static ILogger Crear(string carpeta)
    {
        Directory.CreateDirectory(carpeta);

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.WithProperty("aplicacion", "comicteca-android")
            .WriteTo.File(
                new JsonFormatter(renderMessage: true),
                Path.Combine(carpeta, "comicteca-.json"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 5 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: false)
            .CreateLogger();
    }
}
