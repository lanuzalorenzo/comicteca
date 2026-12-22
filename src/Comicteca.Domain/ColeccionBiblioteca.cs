namespace Comicteca.Domain;

/// <summary>Colección canónica de la Biblioteca: agrupa obras bajo un nombre.</summary>
public sealed class ColeccionBiblioteca
{
    public const int NombreMaximo = 200;

    private ColeccionBiblioteca()
    {
    }

    public ColeccionBiblioteca(Guid id, string nombre)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la colección es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException("El nombre de la colección es obligatorio.", nameof(nombre));
        }

        var nombreLimpio = nombre.Trim();
        if (nombreLimpio.Length > NombreMaximo)
        {
            throw new ArgumentException($"El nombre de la colección no puede superar los {NombreMaximo} caracteres.", nameof(nombre));
        }

        Id = id;
        Nombre = nombreLimpio;
    }

    public Guid Id { get; private set; }

    public string Nombre { get; private set; } = string.Empty;
}
