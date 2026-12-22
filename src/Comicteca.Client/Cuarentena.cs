namespace Comicteca.Client;

/// <summary>
/// Mensajes y presentación compartidos de la cuarentena de solo lectura. Las
/// filas «sin conciliar» están separadas de la colección y de la Biblioteca:
/// no cuentan como ninguna de las dos ni ofrecen acciones de edición o alta.
/// </summary>
public static class Cuarentena
{
    public const string MarcaSinConciliar = "sin conciliar";
    public const string Titulo = "Cuarentena";
    public const string Subtitulo = "Filas sin conciliar, en solo lectura.";
    public const string Ayuda =
        "Estas filas están separadas de la colección y de la Biblioteca: no cuentan como ninguna de las dos y no se pueden editar, borrar, crear ni enlazar desde aquí.";
    public const string Cargando = "Cargando la cuarentena…";
    public const string SinSesion = "Inicia sesión para ver la cuarentena.";
    public const string Error = "No se pudo cargar la cuarentena. Inténtalo de nuevo.";
    public const string Reintentar = "Reintentar";
    public const string TextoVacio = "No hay filas en cuarentena.";
    public const string VolverColeccion = "← Colección";

    public static string Marca(FilaCuarentenaDto fila) =>
        string.IsNullOrWhiteSpace(fila.Marca) ? MarcaSinConciliar : fila.Marca.Trim();

    public static string Resumen(int total) =>
        total == 1 ? "1 fila sin conciliar" : $"{total} filas sin conciliar";

    public static string Numero(FilaCuarentenaDto fila) =>
        fila.Numero is null ? "Sin número" : $"N.º {fila.Numero}";

    public static string Detalle(FilaCuarentenaDto fila)
    {
        var partes = new List<string> { fila.Editorial.Trim(), Numero(fila) };
        if (!string.IsNullOrWhiteSpace(fila.Edicion))
        {
            partes.Add(fila.Edicion.Trim());
        }

        return string.Join(" · ", partes);
    }

    public static string Codigo(FilaCuarentenaDto fila) =>
        string.IsNullOrWhiteSpace(fila.Codigo) ? string.Empty : $"Código: {fila.Codigo.Trim()}";
}
