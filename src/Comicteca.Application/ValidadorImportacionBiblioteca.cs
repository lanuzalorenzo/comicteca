using System.Globalization;
using Comicteca.Domain;

namespace Comicteca.Application;

/// <summary>Estado actual de la Biblioteca que necesita la validación para resolver identidades.</summary>
public sealed record EstadoBibliotecaImportacion(
    IReadOnlyList<ColeccionEnBiblioteca> Colecciones,
    IReadOnlyList<ObraEnBiblioteca> Obras,
    IReadOnlyList<FichaEnBiblioteca> Fichas,
    IReadOnlyList<TomoEnBiblioteca> Tomos)
{
    public static EstadoBibliotecaImportacion Vacio { get; } = new([], [], [], []);
}

public sealed record ColeccionEnBiblioteca(Guid Id, string Nombre);

public sealed record ObraEnBiblioteca(Guid Id, Guid ColeccionId, string Titulo);

public sealed record FichaEnBiblioteca(
    Guid Id,
    Guid ObraId,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

public sealed record TomoEnBiblioteca(Guid Id, Guid? FichaBibliotecaId, string? Codigo);

/// <summary>Cambios ya validados que la infraestructura aplica en una sola transacción.</summary>
public sealed record PlanImportacionBiblioteca(
    IReadOnlyList<ColeccionPlanificada> ColeccionesNuevas,
    IReadOnlyList<ObraPlanificada> ObrasNuevas,
    IReadOnlyList<FichaPlanificada> FichasNuevas,
    IReadOnlyList<CorreccionFichaPlanificada> FichasCorregidas,
    IReadOnlyList<Guid> ObrasEliminadas,
    IReadOnlyList<Guid> ColeccionesEliminadas);

public sealed record ColeccionPlanificada(Guid Id, string Nombre);

public sealed record ObraPlanificada(Guid Id, Guid ColeccionId, string Titulo);

public sealed record FichaPlanificada(
    Guid Id,
    Guid ObraId,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

public sealed record CorreccionFichaPlanificada(
    Guid Id,
    Guid ObraId,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

public sealed record ResultadoValidacionImportacionBiblioteca(
    PlanImportacionBiblioteca? Plan,
    IReadOnlyList<ErrorImportacionBiblioteca> Errores)
{
    public bool EsValida => Errores.Count == 0 && Plan is not null;
}

/// <summary>
/// Valida el formato y las identidades de una importación de fichas de Biblioteca sin
/// tocar la base de datos. La identidad de una ficha es el EAN cuando la fila lo trae;
/// si no, la clave natural (colección, obra, editorial, número y edición). Una fila que
/// coincide con una ficha existente la corrige; dos identidades incompatibles o repetidas
/// rechazan el lote entero.
/// </summary>
public static class ValidadorImportacionBiblioteca
{
    public static ResultadoValidacionImportacionBiblioteca Validar(
        IReadOnlyList<FilaImportacionBiblioteca> filas,
        EstadoBibliotecaImportacion estado)
    {
        ArgumentNullException.ThrowIfNull(filas);
        ArgumentNullException.ThrowIfNull(estado);

        if (filas.Count == 0)
        {
            return new(
                null,
                [new ErrorImportacionBiblioteca(0, "Importación", "La importación no contiene filas.")]);
        }

        var errores = new List<ErrorImportacionBiblioteca>();
        var normalizadas = new List<FilaNormalizada>(filas.Count);

        foreach (var fila in filas)
        {
            var normalizada = ValidarCampos(fila, errores);
            if (normalizada is not null)
            {
                normalizadas.Add(normalizada);
            }
        }

        if (errores.Count > 0)
        {
            return new(null, errores);
        }

        var plan = ValidarIdentidades(normalizadas, estado, errores);
        return errores.Count > 0 || plan is null
            ? new(null, errores)
            : new(plan, errores);
    }

    private static FilaNormalizada? ValidarCampos(
        FilaImportacionBiblioteca fila,
        List<ErrorImportacionBiblioteca> errores)
    {
        var erroresAntes = errores.Count;

        var coleccion = Limpiar(fila.Coleccion);
        ValidarObligatorio(coleccion, fila.Fila, "Coleccion", "La colección es obligatoria.", ColeccionBiblioteca.NombreMaximo, "La colección", errores);

        var titulo = Limpiar(fila.Titulo);
        ValidarObligatorio(titulo, fila.Fila, "Titulo", "El título de la obra es obligatorio.", ObraBiblioteca.TituloMaximo, "El título de la obra", errores);

        var editorial = Limpiar(fila.Editorial);
        ValidarObligatorio(editorial, fila.Fila, "Editorial", "La editorial es obligatoria.", FichaBiblioteca.EditorialMaxima, "La editorial", errores);

        var edicion = Limpiar(fila.Edicion);
        if (edicion is not null && edicion.Length > FichaBiblioteca.EdicionMaxima)
        {
            errores.Add(new(
                fila.Fila,
                "Edicion",
                $"La edición no puede superar los {FichaBiblioteca.EdicionMaxima} caracteres."));
        }

        int? numero = null;
        var textoNumero = Limpiar(fila.Numero);
        if (textoNumero is not null)
        {
            if (!int.TryParse(textoNumero, NumberStyles.None, CultureInfo.InvariantCulture, out var valor) || valor <= 0)
            {
                errores.Add(new(
                    fila.Fila,
                    "Numero",
                    "El número debe ser un entero positivo o quedar vacío."));
            }
            else
            {
                numero = valor;
            }
        }

        string? codigoEan = null;
        var textoEan = Limpiar(fila.CodigoEan);
        if (textoEan is not null)
        {
            try
            {
                codigoEan = new CodigoEan(textoEan).Valor;
            }
            catch (ArgumentException excepcion)
            {
                errores.Add(new(fila.Fila, "CodigoEan", excepcion.Message));
            }
        }

        if (errores.Count != erroresAntes || coleccion is null || titulo is null || editorial is null)
        {
            return null;
        }

        return new FilaNormalizada(
            fila.Fila,
            coleccion,
            titulo,
            editorial,
            numero,
            edicion,
            codigoEan);
    }

    private static void ValidarObligatorio(
        string? valor,
        int fila,
        string campo,
        string motivoObligatorio,
        int maximo,
        string etiqueta,
        List<ErrorImportacionBiblioteca> errores)
    {
        if (valor is null)
        {
            errores.Add(new ErrorImportacionBiblioteca(fila, campo, motivoObligatorio));
            return;
        }

        if (valor.Length > maximo)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                fila,
                campo,
                $"{etiqueta} no puede superar los {maximo} caracteres."));
        }
    }

    private static PlanImportacionBiblioteca? ValidarIdentidades(
        IReadOnlyList<FilaNormalizada> filas,
        EstadoBibliotecaImportacion estado,
        List<ErrorImportacionBiblioteca> errores)
    {
        var nuevasColecciones = new List<ColeccionPlanificada>();
        var nuevasObras = new List<ObraPlanificada>();
        var nuevasFichas = new List<FichaPlanificada>();
        var corregidas = new List<CorreccionFichaPlanificada>();

        var coleccionesPorNombre = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var nombresColeccionPorId = new Dictionary<Guid, string>();
        foreach (var coleccion in estado.Colecciones)
        {
            var normalizada = Normalizar(coleccion.Nombre);
            nombresColeccionPorId[coleccion.Id] = normalizada;
            coleccionesPorNombre.TryAdd(normalizada, coleccion.Id);
        }

        var obrasPorId = estado.Obras.GroupBy(obra => obra.Id).ToDictionary(grupo => grupo.Key, grupo => grupo.First());
        var obrasPorClave = new Dictionary<ClaveObra, Guid>();
        foreach (var obra in estado.Obras)
        {
            if (!nombresColeccionPorId.TryGetValue(obra.ColeccionId, out var coleccionNormalizada))
            {
                continue;
            }

            obrasPorClave.TryAdd(new ClaveObra(coleccionNormalizada, Normalizar(obra.Titulo)), obra.Id);
        }

        var fichasPorClave = new Dictionary<ClaveFicha, FichaSimulada>();
        var fichasPorEan = new Dictionary<string, FichaSimulada>(StringComparer.Ordinal);
        foreach (var ficha in estado.Fichas)
        {
            if (!obrasPorId.TryGetValue(ficha.ObraId, out var obra)
                || !nombresColeccionPorId.TryGetValue(obra.ColeccionId, out var coleccionNormalizada))
            {
                continue;
            }

            var claveObra = new ClaveObra(coleccionNormalizada, Normalizar(obra.Titulo));
            var claveFicha = new ClaveFicha(
                claveObra.Coleccion,
                claveObra.Titulo,
                Normalizar(ficha.Editorial),
                ficha.Numero ?? 0,
                NormalizarEdicion(ficha.Edicion));
            var simulada = new FichaSimulada(
                ficha.Id,
                claveObra,
                claveFicha,
                ficha.ObraId,
                ficha.Editorial.Trim(),
                ficha.Numero,
                Limpiar(ficha.Edicion),
                ficha.CodigoEan);

            fichasPorClave.TryAdd(claveFicha, simulada);
            if (simulada.CodigoEan is not null)
            {
                fichasPorEan.TryAdd(simulada.CodigoEan, simulada);
            }
        }

        (Guid ColeccionId, Guid ObraId) ResolverObra(ClaveObra claveObra, string coleccion, string titulo)
        {
            if (!obrasPorClave.TryGetValue(claveObra, out var obraId))
            {
                if (!coleccionesPorNombre.TryGetValue(claveObra.Coleccion, out var coleccionId))
                {
                    coleccionId = Guid.NewGuid();
                    coleccionesPorNombre[claveObra.Coleccion] = coleccionId;
                    nuevasColecciones.Add(new ColeccionPlanificada(coleccionId, coleccion.Trim()));
                }

                obraId = Guid.NewGuid();
                obrasPorClave[claveObra] = obraId;
                nuevasObras.Add(new ObraPlanificada(obraId, coleccionId, titulo.Trim()));
            }

            return (coleccionesPorNombre[claveObra.Coleccion], obraId);
        }

        foreach (var fila in filas)
        {
            var nombreColeccion = Normalizar(fila.Coleccion);
            var tituloObra = Normalizar(fila.Titulo);
            var claveObra = new ClaveObra(nombreColeccion, tituloObra);
            var clave = new ClaveFicha(
                nombreColeccion,
                tituloObra,
                Normalizar(fila.Editorial),
                fila.Numero ?? 0,
                NormalizarEdicion(fila.Edicion));

            FichaSimulada? porEan = null;
            if (fila.CodigoEan is not null)
            {
                fichasPorEan.TryGetValue(fila.CodigoEan, out porEan);
            }

            fichasPorClave.TryGetValue(clave, out var porClave);

            if (porEan is not null && porClave is not null && porEan.Id != porClave.Id)
            {
                errores.Add(new ErrorImportacionBiblioteca(
                    fila.Fila,
                    "CodigoEan",
                    $"Duplicado contra la biblioteca: el código EAN {fila.CodigoEan} pertenece a una ficha distinta de la que coincide por colección, título, editorial, número y edición."));
                continue;
            }

            var objetivo = porEan ?? porClave;
            if (objetivo is not null && objetivo.FilaTocada > 0)
            {
                var campo = fila.CodigoEan is not null && ReferenceEquals(porEan, objetivo)
                    ? "CodigoEan"
                    : "Ficha";
                errores.Add(new ErrorImportacionBiblioteca(
                    fila.Fila,
                    campo,
                    $"Duplicado en el lote: la ficha ya aparece en la fila {objetivo.FilaTocada}."));
                continue;
            }

            if (fila.CodigoEan is not null
                && estado.Tomos.Any(tomo =>
                    tomo.Codigo is not null
                    && string.Equals(tomo.Codigo, fila.CodigoEan, StringComparison.Ordinal)
                    && (objetivo is null || tomo.FichaBibliotecaId != objetivo.Id)))
            {
                errores.Add(new ErrorImportacionBiblioteca(
                    fila.Fila,
                    "CodigoEan",
                    "Duplicado contra la biblioteca: el código EAN ya está en otro tomo de la colección."));
                continue;
            }

            if (objetivo is not null)
            {
                var (_, obraId) = ResolverObra(claveObra, fila.Coleccion, fila.Titulo);

                if (!objetivo.Clave.Equals(clave))
                {
                    fichasPorClave.Remove(objetivo.Clave);
                    fichasPorClave[clave] = objetivo;
                }

                if (objetivo.CodigoEan is not null
                    && !string.Equals(objetivo.CodigoEan, fila.CodigoEan, StringComparison.Ordinal))
                {
                    fichasPorEan.Remove(objetivo.CodigoEan);
                }

                if (fila.CodigoEan is not null)
                {
                    fichasPorEan[fila.CodigoEan] = objetivo;
                }

                objetivo.ClaveObra = claveObra;
                objetivo.Clave = clave;
                objetivo.ObraId = obraId;
                objetivo.Editorial = fila.Editorial;
                objetivo.Numero = fila.Numero;
                objetivo.Edicion = fila.Edicion;
                objetivo.CodigoEan = fila.CodigoEan;
                objetivo.FilaTocada = fila.Fila;

                corregidas.Add(new CorreccionFichaPlanificada(
                    objetivo.Id,
                    obraId,
                    fila.Editorial,
                    fila.Numero,
                    fila.Edicion,
                    fila.CodigoEan));
            }
            else
            {
                var (_, obraId) = ResolverObra(claveObra, fila.Coleccion, fila.Titulo);
                var id = Guid.NewGuid();
                var nueva = new FichaSimulada(
                    id,
                    claveObra,
                    clave,
                    obraId,
                    fila.Editorial,
                    fila.Numero,
                    fila.Edicion,
                    fila.CodigoEan)
                {
                    FilaTocada = fila.Fila,
                };

                fichasPorClave[clave] = nueva;
                if (fila.CodigoEan is not null)
                {
                    fichasPorEan[fila.CodigoEan] = nueva;
                }

                nuevasFichas.Add(new FichaPlanificada(
                    id,
                    obraId,
                    fila.Editorial,
                    fila.Numero,
                    fila.Edicion,
                    fila.CodigoEan));
            }
        }

        if (errores.Count > 0)
        {
            return null;
        }

        var obraFinalPorFicha = estado.Fichas.ToDictionary(ficha => ficha.Id, ficha => ficha.ObraId);
        foreach (var correccion in corregidas)
        {
            obraFinalPorFicha[correccion.Id] = correccion.ObraId;
        }

        var obrasReferenciadas = obraFinalPorFicha.Values.ToHashSet();
        foreach (var ficha in nuevasFichas)
        {
            obrasReferenciadas.Add(ficha.ObraId);
        }

        var obrasEliminadas = estado.Obras
            .Where(obra => !obrasReferenciadas.Contains(obra.Id))
            .Select(obra => obra.Id)
            .Distinct()
            .ToList();
        var idsObrasEliminadas = obrasEliminadas.ToHashSet();

        var coleccionesReferenciadas = estado.Obras
            .Where(obra => !idsObrasEliminadas.Contains(obra.Id))
            .Select(obra => obra.ColeccionId)
            .Concat(nuevasObras.Select(obra => obra.ColeccionId))
            .ToHashSet();
        var coleccionesEliminadas = estado.Colecciones
            .Where(coleccion => !coleccionesReferenciadas.Contains(coleccion.Id))
            .Select(coleccion => coleccion.Id)
            .Distinct()
            .ToList();

        return new PlanImportacionBiblioteca(
            nuevasColecciones,
            nuevasObras,
            nuevasFichas,
            corregidas,
            obrasEliminadas,
            coleccionesEliminadas);
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string Normalizar(string valor) =>
        valor.Trim().ToUpperInvariant();

    private static string NormalizarEdicion(string? edicion) =>
        string.IsNullOrWhiteSpace(edicion) ? string.Empty : edicion.Trim().ToUpperInvariant();

    private sealed record FilaNormalizada(
        int Fila,
        string Coleccion,
        string Titulo,
        string Editorial,
        int? Numero,
        string? Edicion,
        string? CodigoEan);

    private readonly record struct ClaveObra(string Coleccion, string Titulo);

    private readonly record struct ClaveFicha(
        string Coleccion,
        string Titulo,
        string Editorial,
        int Numero,
        string Edicion);

    private sealed class FichaSimulada(
        Guid id,
        ClaveObra claveObra,
        ClaveFicha clave,
        Guid obraId,
        string editorial,
        int? numero,
        string? edicion,
        string? codigoEan)
    {
        public Guid Id { get; } = id;

        public ClaveObra ClaveObra { get; set; } = claveObra;

        public ClaveFicha Clave { get; set; } = clave;

        public Guid ObraId { get; set; } = obraId;

        public string Editorial { get; set; } = editorial;

        public int? Numero { get; set; } = numero;

        public string? Edicion { get; set; } = edicion;

        public string? CodigoEan { get; set; } = codigoEan;

        public int FilaTocada { get; set; }
    }
}
