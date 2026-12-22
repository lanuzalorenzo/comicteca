namespace Comicteca.Domain;

/// <summary>
/// Catálogo canónico de la Biblioteca: colecciones, obras y fichas (ediciones).
/// No contiene posesión: qué fichas tengo vive en la colección personal.
/// </summary>
public sealed class Biblioteca
{
    private readonly List<ColeccionBiblioteca> _colecciones = [];
    private readonly List<ObraBiblioteca> _obras = [];
    private readonly List<FichaBiblioteca> _fichas = [];

    public IReadOnlyCollection<ColeccionBiblioteca> Colecciones => _colecciones;

    public IReadOnlyCollection<ObraBiblioteca> Obras => _obras;

    public IReadOnlyCollection<FichaBiblioteca> Fichas => _fichas;

    public ColeccionBiblioteca AgregarColeccion(Guid id, string nombre)
    {
        var coleccion = new ColeccionBiblioteca(id, nombre);
        if (_colecciones.Any(existente => existente.Id == id))
        {
            throw new InvalidOperationException("Ya existe una colección con ese identificador en la Biblioteca.");
        }

        _colecciones.Add(coleccion);
        return coleccion;
    }

    public ObraBiblioteca AgregarObra(Guid id, Guid coleccionId, string titulo)
    {
        var obra = new ObraBiblioteca(id, coleccionId, titulo);
        if (_obras.Any(existente => existente.Id == id))
        {
            throw new InvalidOperationException("Ya existe una obra con ese identificador en la Biblioteca.");
        }

        if (!_colecciones.Any(coleccion => coleccion.Id == coleccionId))
        {
            throw new InvalidOperationException("La colección de la obra no existe en la Biblioteca.");
        }

        _obras.Add(obra);
        return obra;
    }

    public FichaBiblioteca AgregarFicha(
        Guid id,
        Guid obraId,
        string editorial,
        int? numero = null,
        string? edicion = null,
        CodigoEan? codigoEan = null)
    {
        var ficha = new FichaBiblioteca(id, obraId, editorial, numero, edicion, codigoEan);
        if (_fichas.Any(existente => existente.Id == id))
        {
            throw new InvalidOperationException("Ya existe una ficha con ese identificador en la Biblioteca.");
        }

        if (!_obras.Any(obra => obra.Id == obraId))
        {
            throw new InvalidOperationException("La obra de la ficha no existe en la Biblioteca.");
        }

        if (ficha.CodigoEan is not null && _fichas.Any(existente => existente.CodigoEan is not null && existente.CodigoEan.Equals(ficha.CodigoEan)))
        {
            throw new InvalidOperationException("Ya existe una ficha con ese código EAN en la Biblioteca.");
        }

        if (_fichas.Any(existente =>
                existente.ObraId == ficha.ObraId
                && string.Equals(existente.Editorial, ficha.Editorial, StringComparison.OrdinalIgnoreCase)
                && existente.Numero == ficha.Numero
                && string.Equals(existente.Edicion, ficha.Edicion, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Ya existe una ficha con la misma obra, editorial, número y edición en la Biblioteca.");
        }

        _fichas.Add(ficha);
        return ficha;
    }
}
