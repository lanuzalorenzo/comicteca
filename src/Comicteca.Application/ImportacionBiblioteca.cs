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

    /// <summary>Crea una ficha de Biblioteca, creando colección u obra si no existen.</summary>
    Task<ResultadoFichaBiblioteca> CrearFichaAsync(
        EntradaFichaBiblioteca entrada,
        CancellationToken cancellationToken = default);

    /// <summary>Corrige una ficha existente y actualiza el código de los tomos enlazados.</summary>
    Task<ResultadoFichaBiblioteca> ActualizarFichaAsync(
        Guid id,
        EntradaFichaBiblioteca entrada,
        CancellationToken cancellationToken = default);

    /// <summary>Borra una ficha solo si ningún tomo de la colección la referencia.</summary>
    Task<EstadoBorradoFicha> BorrarFichaAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Datos de una ficha que llegan del mantenedor de la Biblioteca.</summary>
public sealed record EntradaFichaBiblioteca(
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

public enum EstadoFichaBiblioteca
{
    Guardada,
    Invalida,
    Conflicto,
    NoEncontrada,
}

public sealed record ResultadoFichaBiblioteca(
    EstadoFichaBiblioteca Estado,
    FichaBibliotecaDto? Ficha,
    IReadOnlyList<ErrorImportacionBiblioteca> Errores)
{
    public static ResultadoFichaBiblioteca Guardada(FichaBibliotecaDto ficha) =>
        new(EstadoFichaBiblioteca.Guardada, ficha, []);

    public static ResultadoFichaBiblioteca Invalida(IReadOnlyList<ErrorImportacionBiblioteca> errores) =>
        new(EstadoFichaBiblioteca.Invalida, null, errores);

    public static ResultadoFichaBiblioteca Conflicto(string campo, string motivo) =>
        new(EstadoFichaBiblioteca.Conflicto, null, [new ErrorImportacionBiblioteca(0, campo, motivo)]);

    public static ResultadoFichaBiblioteca NoEncontrada(string motivo) =>
        new(EstadoFichaBiblioteca.NoEncontrada, null, [new ErrorImportacionBiblioteca(0, "Ficha", motivo)]);
}

public enum EstadoBorradoFicha
{
    Borrada,
    NoEncontrada,
    EnUso,
}
