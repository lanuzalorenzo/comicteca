namespace Comicteca.App.Core;

/// <summary>Error devuelto por la API o por la red, ya con un mensaje para la pantalla.</summary>
public sealed class ErrorApiException : Exception
{
    public ErrorApiException(
        int estado,
        string mensaje,
        Exception? interna = null,
        IReadOnlyList<ErrorImportacionBibliotecaDto>? errores = null)
        : base(mensaje, interna)
    {
        Estado = estado;
        Errores = errores ?? [];
    }

    /// <summary>Código HTTP; 0 cuando no hubo respuesta.</summary>
    public int Estado { get; }

    /// <summary>Errores de validación por campo, fila y motivo cuando la API los envía.</summary>
    public IReadOnlyList<ErrorImportacionBibliotecaDto> Errores { get; }
}
