namespace Comicteca.Domain;

/// <summary>Obra canónica de la Biblioteca, agrupada en una colección.</summary>
public sealed class ObraBiblioteca
{
    public const int TituloMaximo = 200;

    private ObraBiblioteca()
    {
    }

    public ObraBiblioteca(Guid id, Guid coleccionId, string titulo)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la obra es obligatorio.", nameof(id));
        }

        if (coleccionId == Guid.Empty)
        {
            throw new ArgumentException("La colección de la obra es obligatoria.", nameof(coleccionId));
        }

        if (string.IsNullOrWhiteSpace(titulo))
        {
            throw new ArgumentException("El título de la obra es obligatorio.", nameof(titulo));
        }

        var tituloLimpio = titulo.Trim();
        if (tituloLimpio.Length > TituloMaximo)
        {
            throw new ArgumentException($"El título de la obra no puede superar los {TituloMaximo} caracteres.", nameof(titulo));
        }

        Id = id;
        ColeccionId = coleccionId;
        Titulo = tituloLimpio;
    }

    public Guid Id { get; private set; }

    public Guid ColeccionId { get; private set; }

    public string Titulo { get; private set; } = string.Empty;
}
