namespace Comicteca.Domain;

/// <summary>
/// Una edición de la colección dentro de una serie. El número y la edición se leen de
/// la ficha de Biblioteca cuando el tomo la referencia; las columnas heredadas solo
/// conservan datos de filas anteriores a la Biblioteca hasta la conciliación.
/// </summary>
public sealed class Tomo
{
    private Tomo()
    {
    }

    public Tomo(Guid id, Guid serieId, Guid fichaBibliotecaId, CodigoEan? codigo = null)
    {
        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha de Biblioteca es obligatoria.", nameof(fichaBibliotecaId));
        }

        Id = id;
        SerieId = serieId;
        FichaBibliotecaId = fichaBibliotecaId;
        Codigo = codigo;
    }

    public Guid Id { get; private set; }

    public Guid SerieId { get; private set; }

    /// <summary>
    /// Referencia a la ficha de Biblioteca. Es obligatoria en el dominio y en las
    /// escrituras nuevas; solo queda nula al materializar filas heredadas que se
    /// conservan hasta la conciliación.
    /// </summary>
    public Guid? FichaBibliotecaId { get; private set; }

    /// <summary>Número conservado de una fila heredada sin ficha; no se edita ni se copia en altas nuevas.</summary>
    public int? NumeroHeredado { get; private set; }

    /// <summary>Edición conservada de una fila heredada sin ficha; no se edita ni se copia en altas nuevas.</summary>
    public string? EdicionHeredada { get; private set; }

    public CodigoEan? Codigo { get; private set; }
}
