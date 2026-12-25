namespace Comicteca.Client;

/// <summary>
/// Reglas de presentación del listado paginado de 24 en 24. El filtrado y el
/// corte los hace la API; aquí viven las etiquetas y los topes compartidos.
/// </summary>
public static class Listado
{
    public const int PorPagina = 24;
    public const int PorPaginaMaximo = 100;
    public const string TodasLasEditoriales = "Todas las editoriales";

    public static List<string> Editoriales(IEnumerable<string> editoriales) =>
        editoriales
            .Where(editorial => !string.IsNullOrWhiteSpace(editorial))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(editorial => editorial, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static List<string> OpcionesDeEditorial(IEnumerable<string> editoriales)
    {
        var opciones = new List<string> { TodasLasEditoriales };
        opciones.AddRange(Editoriales(editoriales));
        return opciones;
    }

    public static string EditorialParaConsulta(string? editorial) =>
        string.IsNullOrWhiteSpace(editorial) ||
        editorial.Equals(TodasLasEditoriales, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : editorial.Trim();

    public static int TotalPaginas(int total, int porPagina = PorPagina)
    {
        var cantidad = porPagina > 0 ? porPagina : PorPagina;
        return Math.Max(1, (int)Math.Ceiling(Math.Max(0, total) / (double)cantidad));
    }

    public static string Mostrando(int total, int pagina, int porPagina = PorPagina)
    {
        if (total <= 0)
        {
            return "0 series";
        }

        var cantidad = porPagina > 0 ? porPagina : PorPagina;
        var paginaActual = Math.Clamp(pagina, 1, TotalPaginas(total, cantidad));
        var desde = ((paginaActual - 1) * cantidad) + 1;
        var hasta = Math.Min(paginaActual * cantidad, total);
        return $"{desde}–{hasta} de {total}";
    }
}
