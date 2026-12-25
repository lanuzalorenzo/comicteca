using Comicteca.Domain;

namespace Comicteca.Application;

/// <summary>Filtro y página que se piden a la búsqueda de fichas de la Biblioteca.</summary>
public sealed record ConsultaDeBiblioteca
{
    public const int PorPaginaPorDefecto = 24;
    public const int PorPaginaMaximo = 100;

    private ConsultaDeBiblioteca(
        int pagina,
        int porPagina,
        string? codigo,
        string? titulo,
        string? coleccion,
        string? editorial,
        int? numero)
    {
        Pagina = pagina;
        PorPagina = porPagina;
        Codigo = codigo;
        Titulo = titulo;
        Coleccion = coleccion;
        Editorial = editorial;
        Numero = numero;
    }

    public int Pagina { get; }

    public int PorPagina { get; }

    /// <summary>EAN-13 ya normalizado, o <c>null</c> si no se filtra por código.</summary>
    public string? Codigo { get; }

    public string? Titulo { get; }

    public string? Coleccion { get; }

    public string? Editorial { get; }

    public int? Numero { get; }

    /// <summary>
    /// Normaliza la URL igual que el listado: página mínima 1, tamaño entre 1
    /// y 100 y filtros recortados. El código, si llega, debe ser un EAN-13
    /// normalizado válido y el número, si llega, positivo.
    /// </summary>
    public static ConsultaDeBiblioteca Crear(
        int? pagina = null,
        int? porPagina = null,
        string? codigo = null,
        string? titulo = null,
        string? coleccion = null,
        string? editorial = null,
        int? numero = null)
    {
        var codigoLimpio = Limpiar(codigo);
        if (codigoLimpio is not null)
        {
            _ = new CodigoEan(codigoLimpio);
        }

        if (numero is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numero), numero, "El número debe ser positivo.");
        }

        return new(
            pagina is null or < 1 ? 1 : pagina.Value,
            porPagina is null or < 1 ? PorPaginaPorDefecto : Math.Min(porPagina.Value, PorPaginaMaximo),
            codigoLimpio,
            Limpiar(titulo),
            Limpiar(coleccion),
            Limpiar(editorial),
            numero);
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
