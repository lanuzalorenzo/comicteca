namespace Comicteca.Application;

/// <summary>Filtro y página que se piden al listado de series.</summary>
public sealed record ConsultaDeSeries
{
    public const int PorPaginaPorDefecto = 24;
    public const int PorPaginaMaximo = 100;

    private ConsultaDeSeries(int pagina, int porPagina, string? texto, string? editorial)
    {
        Pagina = pagina;
        PorPagina = porPagina;
        Texto = texto;
        Editorial = editorial;
    }

    public int Pagina { get; }

    public int PorPagina { get; }

    public string? Texto { get; }

    public string? Editorial { get; }

    /// <summary>Normaliza la URL: página mínima 1, tamaño entre 1 y 100, filtros recortados.</summary>
    public static ConsultaDeSeries Crear(
        int? pagina = null,
        int? porPagina = null,
        string? texto = null,
        string? editorial = null) =>
        new(
            pagina is null or < 1 ? 1 : pagina.Value,
            porPagina is null or < 1 ? PorPaginaPorDefecto : Math.Min(porPagina.Value, PorPaginaMaximo),
            string.IsNullOrWhiteSpace(texto) ? null : texto.Trim(),
            string.IsNullOrWhiteSpace(editorial) ? null : editorial.Trim());
}
