namespace Comicteca.Domain;

/// <summary>
/// Ficha canónica de la Biblioteca: una edición concreta de una obra.
/// El número y la edición o formato son opcionales para admitir tomos únicos y
/// ediciones sin formato declarado; el código EAN es opcional y, cuando existe,
/// es un EAN-13 normalizado. No guarda posesión: eso vive en la colección personal.
/// </summary>
public sealed class FichaBiblioteca
{
    public const int EditorialMaxima = 120;

    public const int EdicionMaxima = 200;

    private FichaBiblioteca()
    {
    }

    public FichaBiblioteca(
        Guid id,
        Guid obraId,
        string editorial,
        int? numero = null,
        string? edicion = null,
        CodigoEan? codigoEan = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la ficha es obligatorio.", nameof(id));
        }

        if (obraId == Guid.Empty)
        {
            throw new ArgumentException("La obra de la ficha es obligatoria.", nameof(obraId));
        }

        if (string.IsNullOrWhiteSpace(editorial))
        {
            throw new ArgumentException("La editorial es obligatoria.", nameof(editorial));
        }

        if (numero is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numero), "El número de edición debe ser positivo.");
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
        ObraId = obraId;
        Editorial = editorialLimpia;
        Numero = numero;
        Edicion = edicionLimpia;
        CodigoEan = codigoEan;
    }

    public Guid Id { get; private set; }

    public Guid ObraId { get; private set; }

    public string Editorial { get; private set; } = string.Empty;

    public int? Numero { get; private set; }

    public string? Edicion { get; private set; }

    public CodigoEan? CodigoEan { get; private set; }
}
