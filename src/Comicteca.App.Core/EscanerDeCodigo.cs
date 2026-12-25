namespace Comicteca.App.Core;

/// <summary>Resultado de leer un código EAN/ISBN con la cámara del dispositivo.</summary>
public sealed record ResultadoEscaneo(string? Codigo, string? Error)
{
    /// <summary>Hay un código que se puede normalizar y buscar.</summary>
    public bool HayCodigo => !string.IsNullOrWhiteSpace(Codigo);

    /// <summary>El usuario cerró el escáner sin leer nada.</summary>
    public bool Cancelado => string.IsNullOrWhiteSpace(Codigo) && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// Puerta al escáner de códigos de la plataforma. El núcleo solo la usa cuando
/// el usuario pulsa el botón; la implementación real vive en la app Android y
/// en las pruebas se sustituye por un doble.
/// </summary>
public interface IEscannerDeCodigo
{
    Task<ResultadoEscaneo> EscanearAsync(CancellationToken ct = default);
}

/// <summary>
/// Implementación de reserva para plataformas o compilaciones sin cámara:
/// explica el motivo y deja que el usuario teclee el código a mano.
/// </summary>
public sealed class EscanerNoDisponible : IEscannerDeCodigo
{
    public const string Mensaje =
        "El escáner de cámara no está disponible en esta compilación. Escribe el código a mano.";

    public Task<ResultadoEscaneo> EscanearAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new ResultadoEscaneo(null, Mensaje));
    }
}
