using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>
/// Eventos de registro generados en compilación. Los mensajes solo llevan
/// método, ruta, estado, duración y tipo de excepción: nunca token, cabeceras,
/// cuerpo ni datos de la colección.
/// </summary>
[ExcludeFromCodeCoverage]
internal static partial class RegistroEventos
{
    [LoggerMessage(EventId = 100, Level = LogLevel.Warning, Message = "No se pudo arrancar la pantalla: {Tipo}")]
    public static partial void ArranqueFallido(ILogger registro, string tipo);

    [LoggerMessage(EventId = 101, Level = LogLevel.Warning, Message = "No se pudo iniciar sesión: {Tipo}")]
    public static partial void InicioSesionFallido(ILogger registro, string tipo);

    [LoggerMessage(EventId = 102, Level = LogLevel.Warning, Message = "No se pudo añadir la serie: {Tipo}")]
    public static partial void AltaSerieFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 103, Level = LogLevel.Warning, Message = "No se pudo borrar la serie: {Tipo}")]
    public static partial void BajaSerieFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 104, Level = LogLevel.Warning, Message = "No se pudo añadir el tomo: {Tipo}")]
    public static partial void AltaTomoFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 105, Level = LogLevel.Warning, Message = "No se pudo borrar el tomo: {Tipo}")]
    public static partial void BajaTomoFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 106, Level = LogLevel.Warning, Message = "No se pudo cargar la colección: {Tipo}")]
    public static partial void CargaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 107, Level = LogLevel.Warning, Message = "No se pudo limpiar la sesión caducada: {Tipo}")]
    public static partial void LimpiezaSesionFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 112, Level = LogLevel.Warning, Message = "No se pudo cargar la cuarentena: {Tipo}")]
    public static partial void CargaCuarentenaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 113, Level = LogLevel.Warning, Message = "No se pudo cargar la Biblioteca: {Tipo}")]
    public static partial void CargaBibliotecaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 114, Level = LogLevel.Warning, Message = "No se pudo guardar la ficha de Biblioteca: {Tipo}")]
    public static partial void GuardarFichaBibliotecaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 115, Level = LogLevel.Warning, Message = "No se pudo borrar la ficha de Biblioteca: {Tipo}")]
    public static partial void BajaFichaBibliotecaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 116, Level = LogLevel.Warning, Message = "No se pudo importar la Biblioteca: {Tipo}")]
    public static partial void ImportacionBibliotecaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 117, Level = LogLevel.Warning, Message = "No se pudo añadir la ficha a la colección: {Tipo}")]
    public static partial void AltaDesdeBibliotecaFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 118, Level = LogLevel.Warning, Message = "No se pudo buscar el código: {Tipo}")]
    public static partial void BusquedaCodigoFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 109, Level = LogLevel.Warning, Message = "No se pudo iniciar sesión: {Tipo}")]
    public static partial void InicioSesionPaginaFallido(ILogger registro, string tipo);

    [LoggerMessage(EventId = 110, Level = LogLevel.Warning, Message = "No se pudo cerrar sesión: {Tipo}")]
    public static partial void CierreSesionFallido(ILogger registro, string tipo);

    [LoggerMessage(EventId = 111, Level = LogLevel.Warning, Message = "Una pantalla no respondió al cambio de sesión: {Tipo}")]
    public static partial void AvisoSesionFallido(ILogger registro, string tipo);

    [LoggerMessage(EventId = 108, Level = LogLevel.Warning, Message = "No se pudo comprobar la salud: {Tipo}")]
    public static partial void SaludFallida(ILogger registro, string tipo);

    [LoggerMessage(EventId = 200, Level = LogLevel.Information, Message = "HTTP {Metodo} {Ruta} respondió {Estado} en {Milisegundos} ms")]
    public static partial void PeticionCompletada(
        ILogger registro,
        string metodo,
        string ruta,
        int estado,
        double milisegundos);

    [LoggerMessage(EventId = 201, Level = LogLevel.Warning, Message = "HTTP {Metodo} {Ruta} falló en {Milisegundos} ms con {Tipo}")]
    public static partial void PeticionFallida(
        ILogger registro,
        string metodo,
        string ruta,
        double milisegundos,
        string tipo);
}
