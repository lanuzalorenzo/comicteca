namespace Comicteca.Application;

/// <summary>Filtro y página de «Mi colección», derivada del catálogo y de la cuenta.</summary>
public sealed record ConsultaMiColeccion
{
    public const int PorPaginaPorDefecto = 24;
    public const int PorPaginaMaximo = 100;

    private ConsultaMiColeccion(int pagina, int porPagina, string? texto, string? editorial)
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

    public static ConsultaMiColeccion Crear(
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
