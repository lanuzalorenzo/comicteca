namespace Comicteca.Client;

/// <summary>
/// Filtro, editoriales y paginación de 24 en 24. La web y el cliente Android
/// usan las mismas reglas; cambiar el filtro reinicia la página.
/// </summary>
public static class Listado
{
    public const int TamanoPagina = 24;
    public const string TodasLasEditoriales = "Todas las editoriales";

    public static List<string> Editoriales(IEnumerable<SerieDto> series) =>
        series
            .Select(serie => serie.Editorial)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(editorial => editorial, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static List<SerieDto> Filtrar(
        IEnumerable<SerieDto> series,
        string? texto,
        string? editorial)
    {
        var filtroTexto = texto?.Trim() ?? string.Empty;
        var filtroEditorial = editorial?.Trim() ?? string.Empty;

        return series
            .Where(serie => filtroEditorial.Length == 0 ||
                serie.Editorial.Equals(filtroEditorial, StringComparison.OrdinalIgnoreCase))
            .Where(serie => filtroTexto.Length == 0 ||
                serie.Titulo.Contains(filtroTexto, StringComparison.OrdinalIgnoreCase) ||
                serie.Editorial.Contains(filtroTexto, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static List<SerieDto> Pagina(IEnumerable<SerieDto> filtradas, int pagina) =>
        filtradas
            .Skip((Math.Max(1, pagina) - 1) * TamanoPagina)
            .Take(TamanoPagina)
            .ToList();

    public static int TotalPaginas(int total) =>
        Math.Max(1, (int)Math.Ceiling(total / (double)TamanoPagina));

    public static string Mostrando(int total, int pagina)
    {
        if (total == 0)
        {
            return "0 series";
        }

        var desde = ((Math.Max(1, pagina) - 1) * TamanoPagina) + 1;
        var hasta = Math.Min(Math.Max(1, pagina) * TamanoPagina, total);
        return $"{desde}–{hasta} de {total}";
    }
}
