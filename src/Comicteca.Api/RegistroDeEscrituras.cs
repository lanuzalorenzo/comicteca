namespace Comicteca.Api;

/// <summary>
/// Registro de las escrituras de estado de cuenta. Solo lleva el identificador de
/// la ficha: ni título, ni editorial, ni edición entran en la línea ni en el alcance.
/// </summary>
public sealed partial class RegistroDeEscrituras(ILogger<RegistroDeEscrituras> registro)
{
    public void EstadoDeCuentaGuardado(Guid ficha)
    {
        using var alcance = registro.BeginScope(new Dictionary<string, object?> { ["ficha.id"] = ficha });
        Mensajes.EstadoDeCuentaGuardado(registro, ficha);
    }

    /// <summary>Mensajes generados en compilación; la carga no tiene parámetro por el que entrar.</summary>
    private static partial class Mensajes
    {
        [LoggerMessage(EventId = 124, Level = LogLevel.Information, Message = "Estados de la ficha {Ficha} guardados.")]
        public static partial void EstadoDeCuentaGuardado(ILogger registro, Guid ficha);
    }
}
