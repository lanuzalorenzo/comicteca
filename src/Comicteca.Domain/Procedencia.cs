namespace Comicteca.Domain;

/// <summary>Formato de acceso que entiende un adaptador genérico de fuentes externas.</summary>
public enum FormatoFuenteExterna
{
    ApiJson,
    FeedJson,
    SitemapProducto,
    CalendarioHtml,
}

/// <summary>Estado visible de la última sincronización de una fuente.</summary>
public enum EstadoFuenteExterna
{
    Desconocida,
    Correcta,
    ConError,
}

/// <summary>Estado de una ejecución de sincronización.</summary>
public enum EstadoEjecucionSincronizacion
{
    EnCurso,
    Correcta,
    ConError,
}

/// <summary>Motivo por el que una propuesta externa queda pendiente de revisión.</summary>
public enum TipoConflictoSincronizacion
{
    CambioPropuesto,
    PosibleDuplicado,
    OverrideLocal,
}

/// <summary>Situación de un conflicto en la cola de revisión.</summary>
public enum EstadoConflictoSincronizacion
{
    Pendiente,
    Aplicado,
    Descartado,
}

/// <summary>
/// Estado persistido de una fuente externa configurada. La URL, los selectores,
/// las reglas y los secretos viven en configuración local o del despliegue y no
/// se guardan aquí; solo se conserva el alias, el formato y el último resultado.
/// </summary>
public sealed class FuenteCatalogo
{
    public const int AliasMaximo = 100;
    public const int FormatoMaximo = 40;
    public const int ErrorMaximo = 500;

    private FuenteCatalogo()
    {
    }

    public FuenteCatalogo(Guid id, string alias, FormatoFuenteExterna formato, bool activa = true)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la fuente es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(alias))
        {
            throw new ArgumentException("El alias de la fuente es obligatorio.", nameof(alias));
        }

        var aliasLimpio = alias.Trim().ToLowerInvariant();
        if (aliasLimpio.Length > AliasMaximo)
        {
            throw new ArgumentException($"El alias de la fuente no puede superar los {AliasMaximo} caracteres.", nameof(alias));
        }

        Id = id;
        Alias = aliasLimpio;
        Formato = formato;
        Activa = activa;
        UltimoEstado = EstadoFuenteExterna.Desconocida;
    }

    public Guid Id { get; private set; }

    public string Alias { get; private set; } = string.Empty;

    public FormatoFuenteExterna Formato { get; private set; }

    public bool Activa { get; private set; }

    public DateTime? UltimaSincronizacionUtc { get; private set; }

    public DateTime? UltimaSincronizacionCorrectaUtc { get; private set; }

    public EstadoFuenteExterna UltimoEstado { get; private set; }

    public string? UltimoError { get; private set; }

    public void ActualizarConfiguracion(FormatoFuenteExterna formato, bool activa)
    {
        Formato = formato;
        Activa = activa;
    }

    public void RegistrarCorrecta(DateTime fechaUtc)
    {
        var fecha = fechaUtc.ToUniversalTime();
        UltimaSincronizacionUtc = fecha;
        UltimaSincronizacionCorrectaUtc = fecha;
        UltimoEstado = EstadoFuenteExterna.Correcta;
        UltimoError = null;
    }

    public void RegistrarError(DateTime fechaUtc, string error)
    {
        UltimaSincronizacionUtc = fechaUtc.ToUniversalTime();
        UltimoEstado = EstadoFuenteExterna.ConError;
        UltimoError = LimpiarError(error);
    }

    public static string LimpiarError(string? error)
    {
        var limpio = string.IsNullOrWhiteSpace(error) ? "No se pudo sincronizar la fuente." : error.Trim();
        return limpio.Length <= ErrorMaximo ? limpio : limpio[..ErrorMaximo];
    }
}

/// <summary>
/// Procedencia de una ficha: el emparejamiento con una fuente externa por su
/// alias e identificador, con la URL de origen que solo vive en tiempo de
/// ejecución, la fecha de consulta y la huella de la última versión conocida.
/// </summary>
public sealed class MapeoExterno
{
    public const int AliasMaximo = 100;
    public const int IdentificadorMaximo = 300;
    public const int UrlMaxima = 1000;
    public const int HuellaMaxima = 64;

    private MapeoExterno()
    {
    }

    public MapeoExterno(
        Guid id,
        Guid fichaBibliotecaId,
        string aliasFuente,
        string identificadorExterno,
        string? urlOrigen,
        string huella,
        DateTime fechaConsultaUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador del mapeo es obligatorio.", nameof(id));
        }

        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha del mapeo es obligatoria.", nameof(fichaBibliotecaId));
        }

        if (string.IsNullOrWhiteSpace(aliasFuente))
        {
            throw new ArgumentException("El alias de la fuente es obligatorio.", nameof(aliasFuente));
        }

        if (string.IsNullOrWhiteSpace(identificadorExterno))
        {
            throw new ArgumentException("El identificador externo es obligatorio.", nameof(identificadorExterno));
        }

        var alias = aliasFuente.Trim().ToLowerInvariant();
        if (alias.Length > AliasMaximo)
        {
            throw new ArgumentException($"El alias de la fuente no puede superar los {AliasMaximo} caracteres.", nameof(aliasFuente));
        }

        var identificador = identificadorExterno.Trim();
        if (identificador.Length > IdentificadorMaximo)
        {
            throw new ArgumentException($"El identificador externo no puede superar los {IdentificadorMaximo} caracteres.", nameof(identificadorExterno));
        }

        Id = id;
        FichaBibliotecaId = fichaBibliotecaId;
        AliasFuente = alias;
        IdentificadorExterno = identificador;
        UrlOrigen = NormalizarUrl(urlOrigen);
        Huella = NormalizarHuella(huella);
        FechaConsultaUtc = fechaConsultaUtc.ToUniversalTime();
        Obsoleta = false;
    }

    public Guid Id { get; private set; }

    public Guid FichaBibliotecaId { get; private set; }

    public string AliasFuente { get; private set; } = string.Empty;

    public string IdentificadorExterno { get; private set; } = string.Empty;

    public string? UrlOrigen { get; private set; }

    public DateTime FechaConsultaUtc { get; private set; }

    public string Huella { get; private set; } = string.Empty;

    /// <summary>La fuente dejó de devolver este elemento en su última sincronización correcta.</summary>
    public bool Obsoleta { get; private set; }

    public void Actualizar(string? urlOrigen, string huella, DateTime fechaConsultaUtc)
    {
        UrlOrigen = NormalizarUrl(urlOrigen);
        Huella = NormalizarHuella(huella);
        FechaConsultaUtc = fechaConsultaUtc.ToUniversalTime();
        Obsoleta = false;
    }

    public void MarcarObsoleta(DateTime fechaUtc)
    {
        if (!Obsoleta)
        {
            Obsoleta = true;
            FechaConsultaUtc = fechaUtc.ToUniversalTime();
        }
    }

    public void ReasignarFicha(Guid fichaBibliotecaId)
    {
        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha del mapeo es obligatoria.", nameof(fichaBibliotecaId));
        }

        FichaBibliotecaId = fichaBibliotecaId;
    }

    public static string? NormalizarUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var limpia = url.Trim();
        if (limpia.Length > UrlMaxima)
        {
            throw new ArgumentException($"La URL de origen no puede superar los {UrlMaxima} caracteres.", nameof(url));
        }

        if (!Uri.TryCreate(limpia, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("La URL de origen debe ser una dirección http o https.", nameof(url));
        }

        return limpia;
    }

    public static string NormalizarHuella(string huella)
    {
        if (string.IsNullOrWhiteSpace(huella))
        {
            throw new ArgumentException("La huella de la versión conocida es obligatoria.", nameof(huella));
        }

        var limpia = huella.Trim();
        if (limpia.Length > HuellaMaxima)
        {
            throw new ArgumentException($"La huella no puede superar los {HuellaMaxima} caracteres.", nameof(huella));
        }

        return limpia;
    }
}

/// <summary>
/// Corrección local de una ficha, marcada campo a campo. Al resincronizar, los
/// campos marcados no se sobrescriben sin revisión: la propuesta externa queda en
/// la cola de conflictos como override local.
/// </summary>
public sealed class CorreccionLocal
{
    private CorreccionLocal()
    {
    }

    public CorreccionLocal(Guid id, Guid fichaBibliotecaId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la corrección es obligatorio.", nameof(id));
        }

        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha de la corrección es obligatoria.", nameof(fichaBibliotecaId));
        }

        Id = id;
        FichaBibliotecaId = fichaBibliotecaId;
    }

    public Guid Id { get; private set; }

    public Guid FichaBibliotecaId { get; private set; }

    public bool TituloMarcado { get; private set; }

    public string? Titulo { get; private set; }

    public bool ColeccionMarcada { get; private set; }

    public string? Coleccion { get; private set; }

    public bool EditorialMarcada { get; private set; }

    public string? Editorial { get; private set; }

    public bool NumeroMarcado { get; private set; }

    public int? Numero { get; private set; }

    public bool EdicionMarcada { get; private set; }

    public string? Edicion { get; private set; }

    public bool CodigoMarcado { get; private set; }

    public CodigoEan? CodigoEan { get; private set; }

    public bool TieneAlgunCampo =>
        TituloMarcado || ColeccionMarcada || EditorialMarcada || NumeroMarcado || EdicionMarcada || CodigoMarcado;

    public void Marcar(
        string? titulo,
        string? coleccion,
        string? editorial,
        int? numero,
        string? edicion,
        CodigoEan? codigoEan)
    {
        TituloMarcado = true;
        Titulo = titulo?.Trim();
        ColeccionMarcada = true;
        Coleccion = coleccion?.Trim();
        EditorialMarcada = true;
        Editorial = editorial?.Trim();
        NumeroMarcado = true;
        Numero = numero;
        EdicionMarcada = true;
        Edicion = string.IsNullOrWhiteSpace(edicion) ? null : edicion.Trim();
        CodigoMarcado = true;
        CodigoEan = codigoEan;
    }

    public void LimpiarTitulo()
    {
        TituloMarcado = false;
        Titulo = null;
    }

    public void LimpiarColeccion()
    {
        ColeccionMarcada = false;
        Coleccion = null;
    }

    public void LimpiarEditorial()
    {
        EditorialMarcada = false;
        Editorial = null;
    }

    public void LimpiarNumero()
    {
        NumeroMarcado = false;
        Numero = null;
    }

    public void LimpiarEdicion()
    {
        EdicionMarcada = false;
        Edicion = null;
    }

    public void LimpiarCodigo()
    {
        CodigoMarcado = false;
        CodigoEan = null;
    }

    public IReadOnlyList<string> Campos()
    {
        var campos = new List<string>();
        if (TituloMarcado)
        {
            campos.Add("titulo");
        }

        if (ColeccionMarcada)
        {
            campos.Add("coleccion");
        }

        if (EditorialMarcada)
        {
            campos.Add("editorial");
        }

        if (NumeroMarcado)
        {
            campos.Add("numero");
        }

        if (EdicionMarcada)
        {
            campos.Add("edicion");
        }

        if (CodigoMarcado)
        {
            campos.Add("codigoEan");
        }

        return campos;
    }
}

/// <summary>Ejecución de una sincronización manual o programada, con sus recuentos.</summary>
public sealed class EjecucionSincronizacion
{
    public const int AliasMaximo = 100;
    public const int MensajeMaximo = 500;

    private EjecucionSincronizacion()
    {
    }

    public EjecucionSincronizacion(Guid id, string aliasFuente, DateTime fechaInicioUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la ejecución es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(aliasFuente))
        {
            throw new ArgumentException("El alias de la fuente es obligatorio.", nameof(aliasFuente));
        }

        Id = id;
        AliasFuente = aliasFuente.Trim().ToLowerInvariant();
        FechaInicioUtc = fechaInicioUtc.ToUniversalTime();
        Estado = EstadoEjecucionSincronizacion.EnCurso;
    }

    public Guid Id { get; private set; }

    public string AliasFuente { get; private set; } = string.Empty;

    public DateTime FechaInicioUtc { get; private set; }

    public DateTime? FechaFinUtc { get; private set; }

    public EstadoEjecucionSincronizacion Estado { get; private set; }

    public int Leidos { get; private set; }

    public int Nuevas { get; private set; }

    public int Actualizadas { get; private set; }

    public int ConflictosCreados { get; private set; }

    public int Obsoletos { get; private set; }

    public int Invalidos { get; private set; }

    public string? MensajeError { get; private set; }

    public void Completar(
        DateTime fechaFinUtc,
        int leidos,
        int nuevas,
        int actualizadas,
        int conflictosCreados,
        int obsoletos,
        int invalidos)
    {
        FechaFinUtc = fechaFinUtc.ToUniversalTime();
        Estado = EstadoEjecucionSincronizacion.Correcta;
        Leidos = leidos;
        Nuevas = nuevas;
        Actualizadas = actualizadas;
        ConflictosCreados = conflictosCreados;
        Obsoletos = obsoletos;
        Invalidos = invalidos;
        MensajeError = null;
    }

    public void Fallar(DateTime fechaFinUtc, string? error)
    {
        FechaFinUtc = fechaFinUtc.ToUniversalTime();
        Estado = EstadoEjecucionSincronizacion.ConError;
        MensajeError = FuenteCatalogo.LimpiarError(error);
    }
}

/// <summary>
/// Propuesta externa que no se aplicó o que no pudo aplicarse sin revisión.
/// Conserva los metadatos bibliográficos mínimos de la propuesta, su procedencia
/// y, en duplicados, los identificadores locales candidatos.
/// </summary>
public sealed class ConflictoSincronizacion
{
    public const int AliasMaximo = 100;
    public const int IdentificadorMaximo = 300;
    public const int UrlMaxima = 1000;
    public const int CandidatosMaximo = 1000;
    public const int HuellaMaxima = 64;

    private ConflictoSincronizacion()
    {
    }

    public ConflictoSincronizacion(
        Guid id,
        string aliasFuente,
        string identificadorExterno,
        string? urlOrigen,
        TipoConflictoSincronizacion tipo,
        Guid? fichaBibliotecaId,
        IReadOnlyCollection<Guid> candidatos,
        string coleccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        CodigoEan? codigoEan,
        string huella,
        DateTime fechaDeteccionUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador del conflicto es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(aliasFuente) || string.IsNullOrWhiteSpace(identificadorExterno))
        {
            throw new ArgumentException("El conflicto necesita alias e identificador externo.");
        }

        Id = id;
        AliasFuente = aliasFuente.Trim().ToLowerInvariant();
        IdentificadorExterno = identificadorExterno.Trim();
        UrlOrigen = MapeoExterno.NormalizarUrl(urlOrigen);
        Tipo = tipo;
        Estado = EstadoConflictoSincronizacion.Pendiente;
        FichaBibliotecaId = fichaBibliotecaId;
        CandidatosIds = SerializarCandidatos(candidatos);
        ActualizarPropuesta(coleccion, titulo, editorial, numero, edicion, codigoEan, huella, fechaDeteccionUtc);
    }

    public Guid Id { get; private set; }

    public string AliasFuente { get; private set; } = string.Empty;

    public string IdentificadorExterno { get; private set; } = string.Empty;

    public string? UrlOrigen { get; private set; }

    public TipoConflictoSincronizacion Tipo { get; private set; }

    public EstadoConflictoSincronizacion Estado { get; private set; }

    public Guid? FichaBibliotecaId { get; private set; }

    public string? CandidatosIds { get; private set; }

    public string Coleccion { get; private set; } = string.Empty;

    public string Titulo { get; private set; } = string.Empty;

    public string Editorial { get; private set; } = string.Empty;

    public int? Numero { get; private set; }

    public string? Edicion { get; private set; }

    public CodigoEan? CodigoEan { get; private set; }

    public string Huella { get; private set; } = string.Empty;

    public DateTime FechaDeteccionUtc { get; private set; }

    public DateTime? FechaResolucionUtc { get; private set; }

    public string? AccionResolucion { get; private set; }

    public void ActualizarPropuesta(
        string coleccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        CodigoEan? codigoEan,
        string huella,
        DateTime fechaDeteccionUtc)
    {
        Coleccion = Recortar(coleccion, ObraBiblioteca.TituloMaximo, nameof(coleccion));
        Titulo = Recortar(titulo, ObraBiblioteca.TituloMaximo, nameof(titulo));
        Editorial = Recortar(editorial, FichaBiblioteca.EditorialMaxima, nameof(editorial));
        Numero = numero;
        Edicion = string.IsNullOrWhiteSpace(edicion) ? null : Recortar(edicion, FichaBiblioteca.EdicionMaxima, nameof(edicion));
        CodigoEan = codigoEan;
        Huella = MapeoExterno.NormalizarHuella(huella);
        FechaDeteccionUtc = fechaDeteccionUtc.ToUniversalTime();
    }

    public void Reasignar(
        TipoConflictoSincronizacion tipo,
        Guid? fichaBibliotecaId,
        IReadOnlyCollection<Guid> candidatos,
        string? urlOrigen,
        string coleccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        CodigoEan? codigoEan,
        string huella,
        DateTime fechaDeteccionUtc)
    {
        Tipo = tipo;
        FichaBibliotecaId = fichaBibliotecaId;
        CandidatosIds = SerializarCandidatos(candidatos);
        UrlOrigen = MapeoExterno.NormalizarUrl(urlOrigen);
        ActualizarPropuesta(coleccion, titulo, editorial, numero, edicion, codigoEan, huella, fechaDeteccionUtc);
    }

    public void MarcarAplicado(DateTime fechaUtc, string accion)
    {
        Estado = EstadoConflictoSincronizacion.Aplicado;
        FechaResolucionUtc = fechaUtc.ToUniversalTime();
        AccionResolucion = accion;
    }

    public void MarcarDescartado(DateTime fechaUtc, string accion)
    {
        Estado = EstadoConflictoSincronizacion.Descartado;
        FechaResolucionUtc = fechaUtc.ToUniversalTime();
        AccionResolucion = accion;
    }

    public IReadOnlyList<Guid> Candidatos()
    {
        if (string.IsNullOrWhiteSpace(CandidatosIds))
        {
            return [];
        }

        var resultado = new List<Guid>();
        foreach (var parte in CandidatosIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(parte, out var id))
            {
                resultado.Add(id);
            }
        }

        return resultado;
    }

    private static string? SerializarCandidatos(IReadOnlyCollection<Guid> candidatos)
    {
        if (candidatos.Count == 0)
        {
            return null;
        }

        var texto = string.Join(',', candidatos.Distinct().Order().Select(id => id.ToString("D")));
        if (texto.Length > CandidatosMaximo)
        {
            var lista = candidatos.Distinct().Order().Take(CandidatosMaximo / 37).ToList();
            texto = string.Join(',', lista.Select(id => id.ToString("D")));
        }

        return texto;
    }

    private static string Recortar(string valor, int maximo, string campo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new ArgumentException($"El campo {campo} es obligatorio.", campo);
        }

        var limpio = valor.Trim();
        if (limpio.Length > maximo)
        {
            throw new ArgumentException($"El campo {campo} no puede superar los {maximo} caracteres.", campo);
        }

        return limpio;
    }
}
