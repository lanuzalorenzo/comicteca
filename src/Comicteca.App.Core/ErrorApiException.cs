namespace Comicteca.App.Core;

/// <summary>Error devuelto por la API o por la red, ya con un mensaje para la pantalla.</summary>
public sealed class ErrorApiException : Exception
{
    public ErrorApiException(int estado, string mensaje, Exception? interna = null)
        : base(mensaje, interna)
    {
        Estado = estado;
    }

    /// <summary>Código HTTP; 0 cuando no hubo respuesta.</summary>
    public int Estado { get; }
}
