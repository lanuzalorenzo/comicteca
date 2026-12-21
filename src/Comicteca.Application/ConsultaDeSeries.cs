namespace Comicteca.Application;

/// <summary>Filtro y página que se piden al listado de series.</summary>
public sealed record ConsultaDeSeries
{
    public const int TamanoPorDefecto = 24;
    public const int TamanoMaximo = 100;

    private ConsultaDeSeries(int pagina, int tamano, string? texto, string? editorial)
    {
        Pagina = pagina;
        Tamano = tamano;
        Texto = texto;
        Editorial = editorial;
    }

    public int Pagina { get; }

    public int Tamano { get; }

    public string? Texto { get; }

    public string? Editorial { get; }

    /// <summary>Normaliza la URL: página mínima 1, tamaño entre 1 y 100, filtros recortados.</summary>
    public static ConsultaDeSeries Crear(
        int? pagina = null,
        int? tamano = null,
        string? texto = null,
        string? editorial = null) =>
        new(
            pagina is null or < 1 ? 1 : pagina.Value,
            tamano is null or < 1 ? TamanoPorDefecto : Math.Min(tamano.Value, TamanoMaximo),
            string.IsNullOrWhiteSpace(texto) ? null : texto.Trim(),
            string.IsNullOrWhiteSpace(editorial) ? null : editorial.Trim());
}
