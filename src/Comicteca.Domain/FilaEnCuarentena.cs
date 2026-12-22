namespace Comicteca.Domain;

/// <summary>
/// Fila heredada de la colección que todavía no se ha podido conciliar con una ficha de
/// Biblioteca. Vive fuera del agregado <see cref="Serie"/> y de <see cref="Tomo"/>: no
/// cuenta como Biblioteca ni permite altas nuevas; es de solo lectura desde la aplicación.
/// </summary>
public sealed class FilaEnCuarentena
{
    /// <summary>Marca visible de toda fila en cuarentena, que no cuenta como colección conciliada.</summary>
    public const string MarcaSinConciliar = "sin conciliar";

    public const int SerieMaxima = 200;

    public const int EditorialMaxima = 120;

    public const int EdicionMaxima = 200;

    private FilaEnCuarentena()
    {
    }

    public FilaEnCuarentena(
        Guid id,
        string serie,
        string editorial,
        int? numero,
        string? edicion,
        CodigoEan? codigo = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la fila en cuarentena es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(serie))
        {
            throw new ArgumentException("La serie de la fila en cuarentena es obligatoria.", nameof(serie));
        }

        if (string.IsNullOrWhiteSpace(editorial))
        {
            throw new ArgumentException("La editorial de la fila en cuarentena es obligatoria.", nameof(editorial));
        }

        if (numero is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numero), "El número de la fila en cuarentena debe ser positivo.");
        }

        var serieLimpia = serie.Trim();
        if (serieLimpia.Length > SerieMaxima)
        {
            throw new ArgumentException($"La serie no puede superar los {SerieMaxima} caracteres.", nameof(serie));
        }

        var editorialLimpia = editorial.Trim();
        if (editorialLimpia.Length > EditorialMaxima)
        {
            throw new ArgumentException($"La editorial no puede superar los {EditorialMaxima} caracteres.", nameof(editorial));
        }

        var edicionLimpia = string.IsNullOrWhiteSpace(edicion) ? null : edicion.Trim();
        if (edicionLimpia is not null && edicionLimpia.Length > EdicionMaxima)
        {
            throw new ArgumentException($"La edición no puede superar los {EdicionMaxima} caracteres.", nameof(edicion));
        }

        Id = id;
        Serie = serieLimpia;
        Editorial = editorialLimpia;
        Numero = numero;
        Edicion = edicionLimpia;
        Codigo = codigo;
    }

    public Guid Id { get; private set; }

    public string Serie { get; private set; } = string.Empty;

    public string Editorial { get; private set; } = string.Empty;

    public int? Numero { get; private set; }

    public string? Edicion { get; private set; }

    /// <summary>Código EAN/ISBN normalizado que traía la fila, si lo tenía.</summary>
    public CodigoEan? Codigo { get; private set; }
}
