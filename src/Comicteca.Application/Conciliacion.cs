namespace Comicteca.Application;

/// <summary>
/// Una fila de la colección que se intenta conciliar contra la Biblioteca. El número
/// y el código llegan como texto porque el CSV los entrega así; la validación los
/// convierte antes de escribir. <see cref="Fila"/> es la línea del CSV, o 0 si la
/// fila es una entrada de la API.
/// </summary>
public sealed record FilaConciliacion(
    int Fila,
    string? Serie,
    string? Editorial,
    string? Numero,
    string? Edicion,
    string? Codigo);

/// <summary>Motivo por el que una conciliación no se ha podido aplicar, con fila y campo.</summary>
public sealed record ErrorConciliacion(int Fila, string Campo, string Motivo);

/// <summary>
/// Resultado de una conciliación. <see cref="Enlazadas"/> cuenta los tomos nuevos o
/// heredados que quedan enlazados en esta pasada; <see cref="YaEnlazadas"/> cuenta las
/// filas que ya tenían su ficha vinculada. <see cref="SinConciliar"/> cuenta las filas
/// que han ido a cuarentena; <see cref="NuevasEnCuarentena"/> solo las que se han
/// añadido ahora, porque repetir la conciliación no duplica filas.
/// </summary>
public sealed record ResultadoConciliacion(
    bool Aplicada,
    int Filas,
    int Confirmadas,
    int Enlazadas,
    int YaEnlazadas,
    int SinConciliar,
    int NuevasEnCuarentena,
    int CuarentenaYaExistente,
    int CuarentenaTotal,
    IReadOnlyList<ErrorConciliacion> Errores)
{
    public static ResultadoConciliacion Rechazada(IReadOnlyList<ErrorConciliacion> errores) =>
        new(false, 0, 0, 0, 0, 0, 0, 0, 0, errores);
}

/// <summary>
/// Fila en cuarentena tal y como la devuelve la API: datos heredados en solo lectura,
/// el código EAN/ISBN si lo traía y la marca fija «sin conciliar». No es una ficha de
/// Biblioteca ni un tomo.
/// </summary>
public sealed record FilaCuarentenaDto(
    Guid Id,
    string Serie,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? Codigo,
    string Marca);

/// <summary>
/// Caso de uso de conciliación de la colección con la Biblioteca. Resuelve cada fila
/// heredada y cada fila del CSV por EAN/ISBN o por título, editorial y número; las
/// confirmadas quedan enlazadas a su ficha y las no resueltas pasan a cuarentena.
/// Repetir la operación no duplica enlaces ni filas de cuarentena y nunca crea ni
/// modifica fichas de Biblioteca.
/// </summary>
public interface IConciliacionColeccion
{
    /// <summary>
    /// Concilia las filas heredadas de la base y, si las hay, las del CSV ya separadas.
    /// Si alguna fila del CSV no es válida no escribe nada y devuelve los errores.
    /// </summary>
    Task<ResultadoConciliacion> ConciliarAsync(
        IReadOnlyList<FilaConciliacion> filasCsv,
        CancellationToken cancellationToken = default);
}

/// <summary>Lectura de la cuarentena para revisión. Solo lee: no concilia ni modifica filas.</summary>
public interface ICuarentenaReader
{
    Task<IReadOnlyList<FilaCuarentenaDto>> ListarAsync(CancellationToken cancellationToken = default);
}
