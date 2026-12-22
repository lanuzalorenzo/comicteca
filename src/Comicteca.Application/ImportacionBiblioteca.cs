namespace Comicteca.Application;

/// <summary>
/// Una fila del formato de importación de fichas de Biblioteca. Los campos opcionales
/// vacíos se guardan como ausencia; <see cref="Fila"/> es la línea del CSV, o la
/// posición que se usa para señalar los errores, contando la cabecera como fila 1.
/// </summary>
public sealed record FilaImportacionBiblioteca(
    int Fila,
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    string? Numero,
    string? Edicion,
    string? CodigoEan);

/// <summary>Motivo de rechazo de una importación, con la fila y el campo que lo provocan.</summary>
public sealed record ErrorImportacionBiblioteca(int Fila, string Campo, string Motivo);

/// <summary>Resultado de una importación: o entra entera con sus recuentos, o no escribe nada.</summary>
public sealed record ResultadoImportacionBiblioteca(
    bool Importada,
    int Creadas,
    int Corregidas,
    IReadOnlyList<ErrorImportacionBiblioteca> Errores)
{
    public static ResultadoImportacionBiblioteca Rechazada(IReadOnlyList<ErrorImportacionBiblioteca> errores) =>
        new(false, 0, 0, errores);
}

/// <summary>
/// Caso de uso de mantenimiento de la Biblioteca. Es independiente de la escritura de la
/// colección (<see cref="ISerieWriter"/>): ni el alta de series ni la de tomos lo usan ni
/// pueden crear o modificar fichas.
/// </summary>
public interface IMantenimientoBiblioteca
{
    /// <summary>Importa filas ya separadas; si hay cualquier error no escribe nada.</summary>
    Task<ResultadoImportacionBiblioteca> ImportarAsync(
        IReadOnlyList<FilaImportacionBiblioteca> filas,
        CancellationToken cancellationToken = default);

    /// <summary>Lee un CSV de fichas de Biblioteca con cabecera y aplica la importación validada.</summary>
    Task<ResultadoImportacionBiblioteca> ImportarCsvAsync(
        string contenidoCsv,
        CancellationToken cancellationToken = default);
}
