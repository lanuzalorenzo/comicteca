using Microsoft.Extensions.Logging;

namespace Comicteca.Api;

/// <summary>
/// Escribe las transiciones de escritura con el identificador de la serie o del
/// tomo y sin la carga: no hay parámetro para el título ni la editorial, así que
/// no pueden acabar en el registro por descuido. El identificador va también en
/// el alcance para agrupar las líneas de una misma petición.
/// </summary>
public sealed partial class RegistroDeEscrituras(ILogger<RegistroDeEscrituras> registro)
{
    public void SerieCreada(Guid serie)
    {
        using var alcance = AlcanceDeSerie(serie);
        Mensajes.SerieCreada(registro, serie);
    }

    public void SerieBorrada(Guid serie)
    {
        using var alcance = AlcanceDeSerie(serie);
        Mensajes.SerieBorrada(registro, serie);
    }

    public void TomoCreado(Guid serie, Guid tomo)
    {
        using var alcance = AlcanceDeSerie(serie, tomo);
        Mensajes.TomoCreado(registro, tomo, serie);
    }

    public void TomoBorrado(Guid serie, Guid tomo)
    {
        using var alcance = AlcanceDeSerie(serie, tomo);
        Mensajes.TomoBorrado(registro, tomo, serie);
    }

    private IDisposable? AlcanceDeSerie(Guid serie, Guid? tomo = null)
    {
        var valores = new Dictionary<string, object?> { ["serie.id"] = serie };
        if (tomo is not null)
        {
            valores["tomo.id"] = tomo.Value;
        }

        return registro.BeginScope(valores);
    }

    /// <summary>
    /// Mensajes generados en compilación. Solo reciben identificadores: la carga
    /// no tiene parámetro por el que entrar.
    /// </summary>
    private static partial class Mensajes
    {
        [LoggerMessage(EventId = 120, Level = LogLevel.Information, Message = "Serie {Serie} creada.")]
        public static partial void SerieCreada(ILogger registro, Guid serie);

        [LoggerMessage(EventId = 121, Level = LogLevel.Information, Message = "Serie {Serie} borrada.")]
        public static partial void SerieBorrada(ILogger registro, Guid serie);

        [LoggerMessage(EventId = 122, Level = LogLevel.Information, Message = "Tomo {Tomo} creado en la serie {Serie}.")]
        public static partial void TomoCreado(ILogger registro, Guid tomo, Guid serie);

        [LoggerMessage(EventId = 123, Level = LogLevel.Information, Message = "Tomo {Tomo} borrado de la serie {Serie}.")]
        public static partial void TomoBorrado(ILogger registro, Guid tomo, Guid serie);
    }
}
