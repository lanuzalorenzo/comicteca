using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using MensajesFuentes = Comicteca.Client.Fuentes;

namespace Comicteca.App.Core;

/// <summary>Ficha de Biblioteca preparada para el listado y el detalle.</summary>
public sealed class FichaBibliotecaVista
{
    public FichaBibliotecaVista(FichaBibliotecaDto ficha)
    {
        Dto = ficha;
        Id = ficha.Id;
        Titulo = ficha.Titulo;
        Editorial = ficha.Editorial;
        Coleccion = ficha.Coleccion;
        Numero = ficha.Numero;
        Edicion = ficha.Edicion;
        CodigoEan = ficha.CodigoEan;
        Etiqueta = Biblioteca.Etiqueta(ficha);
        Detalle = Biblioteca.Detalle(ficha);
        Codigo = Biblioteca.Codigo(ficha);
    }

    public FichaBibliotecaDto Dto { get; }

    public Guid Id { get; }

    public string Titulo { get; }

    public string Editorial { get; }

    public string Coleccion { get; }

    public int? Numero { get; }

    public string? Edicion { get; }

    public string? CodigoEan { get; }

    public string Etiqueta { get; }

    public string Detalle { get; }

    public string Codigo { get; }

    public string Descripcion => $"{Titulo}, {Detalle}";

    public ICommand AbrirDetalleCommand { get; internal set; } = null!;
}

/// <summary>Error de importación del catálogo con su fila y campo ya legibles.</summary>
public sealed class ErrorImportacionVista(ErrorImportacionBibliotecaDto error)
{
    public int Fila { get; } = error.Fila;

    public string Campo { get; } = error.Campo;

    public string Motivo { get; } = error.Motivo;

    public string Texto { get; } = error.Fila > 0
        ? $"Fila {error.Fila} · {error.Campo}: {error.Motivo}"
        : $"{error.Campo}: {error.Motivo}";
}

/// <summary>
/// Base de las vistas de fuentes y conflictos con una habilitación que se
/// actualiza cuando cambia el estado de la pantalla.
/// </summary>
public abstract class VistaOperable : INotifyPropertyChanged
{
    private bool _habilitado = true;

    public bool Habilitado
    {
        get => _habilitado;
        internal set
        {
            if (_habilitado == value)
            {
                return;
            }

            _habilitado = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Habilitado)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Fuente externa con su estado y comando de sincronización manual.</summary>
public sealed class FuenteExternaVista(FuenteExternaDto dto) : VistaOperable
{
    public FuenteExternaDto Dto { get; } = dto;

    public string Alias { get; } = dto.Alias;

    public string Formato { get; } = Fuentes.FormatoFuente(dto.Formato);

    public string EstadoVisible { get; } = Fuentes.EstadoVisible(dto);

    public bool Configurada { get; } = dto.Configurada;

    public bool Activa { get; } = dto.Activa;

    public string? UltimoError { get; } = string.IsNullOrWhiteSpace(dto.UltimoError) ? null : dto.UltimoError;

    public bool HayError => UltimoError is not null;

    public bool MostrarEstado => Activa;

    public bool MostrarSincronizar => Activa;

    public string TextoTipo => $"{Formato} · {(Activa ? Fuentes.Activa : Fuentes.Inactiva)}";

    public string TextoSincronizar { get; } = Fuentes.SincronizarFuente;

    public ICommand SincronizarCommand { get; internal set; } = null!;
}

/// <summary>Ficha candidata a la que se puede vincular un posible duplicado.</summary>
public sealed class CandidatoConflictoVista(Guid id, string texto) : VistaOperable
{
    public Guid Id { get; } = id;

    public string Texto { get; } = texto;

    public string TextoVincular { get; } = Fuentes.Vincular;

    public ICommand VincularCommand { get; internal set; } = null!;
}

/// <summary>Conflicto pendiente con las acciones que admite su tipo.</summary>
public sealed class ConflictoVista(ConflictoSincronizacionDto dto) : VistaOperable
{
    public ConflictoSincronizacionDto Dto { get; } = dto;

    public Guid Id { get; } = dto.Id;

    public string AliasFuente { get; } = dto.AliasFuente;

    public string IdentificadorExterno { get; } = dto.IdentificadorExterno;

    public string TipoTexto { get; } = Fuentes.TipoConflicto(dto.Tipo);

    public string EstadoTexto { get; } = Fuentes.EstadoConflicto(dto.Estado);

    public string Detalle { get; } = Fuentes.DetalleConflicto(dto);

    public string? UrlOrigen { get; } = string.IsNullOrWhiteSpace(dto.UrlOrigen) ? null : dto.UrlOrigen;

    public bool HayUrlOrigen => UrlOrigen is not null;

    public bool Pendiente { get; } = string.Equals(dto.Estado, "pendiente", StringComparison.OrdinalIgnoreCase);

    public bool PuedeAplicar { get; } = string.Equals(dto.Estado, "pendiente", StringComparison.OrdinalIgnoreCase)
        && dto.FichaBibliotecaId is not null;

    public bool PuedeCrear { get; } = string.Equals(dto.Estado, "pendiente", StringComparison.OrdinalIgnoreCase)
        && string.Equals(dto.Tipo, "posibleDuplicado", StringComparison.OrdinalIgnoreCase);

    public CandidatoConflictoVista[] Candidatos { get; } = dto.CandidatosIds
        .Select(id => new CandidatoConflictoVista(id, $"Ficha {id:D}"))
        .ToArray();

    public bool HayCandidatos => Candidatos.Length > 0;

    public string TextoAplicar { get; } = Fuentes.Aplicar;

    public string TextoDescartar { get; } = Fuentes.Descartar;

    public string TextoCrear { get; } = Fuentes.Crear;

    public ICommand AplicarCommand { get; internal set; } = null!;

    public ICommand DescartarCommand { get; internal set; } = null!;

    public ICommand CrearCommand { get; internal set; } = null!;
}

/// <summary>Ejecución de sincronización preparada para el listado.</summary>
public sealed class EjecucionVista(EjecucionSincronizacionDto dto)
{
    public EjecucionSincronizacionDto Dto { get; } = dto;

    public string Titulo { get; } = $"{dto.AliasFuente} · {Fuentes.EstadoEjecucion(dto.Estado)}";

    public string FechaTexto { get; } = Fuentes.Fecha(dto.FechaInicioUtc);

    public string Resumen { get; } = Fuentes.ResumenEjecucion(dto);

    public string? MensajeError { get; } = string.IsNullOrWhiteSpace(dto.MensajeError) ? null : dto.MensajeError;

    public bool HayError => MensajeError is not null;
}

/// <summary>Mapeo externo de una ficha con la acción de retirarlo.</summary>
public sealed class MapeoVista(MapeoExternoDto dto) : VistaOperable
{
    public MapeoExternoDto Dto { get; } = dto;

    public Guid Id { get; } = dto.Id;

    public string AliasFuente { get; } = dto.AliasFuente;

    public string IdentificadorExterno { get; } = dto.IdentificadorExterno;

    public string Detalle { get; } = Fuentes.DetalleMapeo(dto);

    public bool Obsoleta { get; } = dto.Obsoleta;

    public string TextoRetirar { get; } = Fuentes.RetirarMapeo;

    public ICommand RetirarCommand { get; internal set; } = null!;
}

/// <summary>
/// Catálogo canónico de fichas: listado y búsqueda paginada de 24, detalle,
/// alta, edición, baja e importación CSV. Se mantiene desde administración y
/// es independiente de los estados de cada cuenta.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1822:Mark members as static",
    Justification = "Las propiedades de enlace de la vista se leen desde la instancia del ViewModel.")]
public sealed class BibliotecaViewModel : INotifyPropertyChanged
{
    private readonly ClienteApi _api;
    private readonly ILogger<BibliotecaViewModel> _registro;
    private readonly IEscannerDeCodigo _escaner;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private PaginaDeFichasBibliotecaDto _pagina = new([], 1, Listado.PorPagina, 0);
    private CancellationTokenSource? _cargaActual;
    private Task _ultimaCarga = Task.CompletedTask;
    private int _versionCarga;
    private bool _listaCargada;

    private bool _iniciado;
    private bool _cargando = true;
    private bool _actualizando;
    private bool _operando;
    private bool _guardando;
    private bool _importando;
    private bool _viendoDetalle;
    private bool _formularioVisible;
    private bool _esNuevaFicha = true;
    private bool _mostrarImportacion;
    private Guid? _editandoId;
    private Guid? _fichaIdInicial;
    private string? _codigoInicial;
    private bool _nuevaInicial;

    private string? _error;
    private string? _errorFiltro;
    private string? _errorFormulario;
    private string? _errorAccion;
    private string? _mensaje;
    private string? _mensajeImportacion;
    private string? _errorImportacion;
    private string _filtroCodigo = string.Empty;
    private string _filtroTitulo = string.Empty;
    private string _filtroColeccion = string.Empty;
    private string _filtroEditorial = string.Empty;
    private string _filtroNumero = string.Empty;
    private int _paginaActual = 1;
    private FichaBibliotecaVista? _fichaActual;

    private string _formularioColeccion = string.Empty;
    private string _formularioTitulo = string.Empty;
    private string _formularioEditorial = string.Empty;
    private string _formularioNumero = string.Empty;
    private string _formularioEdicion = string.Empty;
    private string _formularioCodigo = string.Empty;
    private string _csvImportacion = string.Empty;

    private bool _cargandoFuentes;
    private bool _sincronizando;
    private string? _errorFuentes;
    private string? _mensajeFuentes;
    private string? _errorConflictos;
    private string? _errorProcedencia;
    private string? _mensajeProcedencia;
    private bool _procedenciaCargada;
    private bool _cargandoProcedencia;
    private string? _camposCorregidos;

    public BibliotecaViewModel(
        ClienteApi api,
        SesionPagina sesion,
        ILogger<BibliotecaViewModel>? registro = null,
        IEscannerDeCodigo? escaner = null)
    {
        _api = api;
        _escaner = escaner ?? new EscanerNoDisponible();
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<BibliotecaViewModel>.Instance;

        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion) or nameof(SesionPagina.NombreCuenta))
            {
                NotificarSesion();
            }
        };

        ReintentarCommand = new ComandoAsync(CargarAsync);
        BuscarCommand = new ComandoAsync(BuscarAsync, () => PuedeBuscar);
        PaginaAnteriorCommand = new ComandoAsync(() => CambiarPaginaAsync(-1), () => PuedeIrAnterior);
        PaginaSiguienteCommand = new ComandoAsync(() => CambiarPaginaAsync(1), () => PuedeIrSiguiente);
        NuevaFichaCommand = new ComandoAsync(AbrirFormularioNuevaAsync, () => PuedeOperar);
        EditarFichaCommand = new ComandoAsync(AbrirFormularioEdicionAsync, () => PuedeOperar && FichaActual is not null);
        GuardarFichaCommand = new ComandoAsync(GuardarFichaAsync, () => PuedeGuardar);
        CancelarFormularioCommand = new ComandoAsync(CancelarFormularioAsync, () => !Guardando);
        BorrarFichaCommand = new ComandoAsync(BorrarFichaAsync, () => PuedeOperar && FichaActual is not null);
        VolverAlListadoCommand = new ComandoAsync(VolverAlListadoAsync, () => !Guardando && !Operando);
        AbrirImportacionCommand = new ComandoAsync(AbrirImportacionAsync, () => PuedeOperar);
        CerrarImportacionCommand = new ComandoAsync(CerrarImportacionAsync, () => !Importando);
        ImportarCsvCommand = new ComandoAsync(ImportarCsvAsync, () => !Importando && !Operando);
        EscanearFiltroCommand = new ComandoAsync(EscanearFiltroAsync, () => PuedeBuscar);
        EscanearFormularioCommand = new ComandoAsync(EscanearFormularioAsync, () => PuedeGuardar && FormularioVisible);
        SincronizarFuentesCommand = new ComandoAsync(
            () => SincronizarFuentesAsync(null),
            () => PuedeSincronizar);
        ReintentarFuentesCommand = new ComandoAsync(
            CargarFuentesAsync,
            () => PuedeReintentarFuentes);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand ReintentarCommand { get; }

    public ICommand BuscarCommand { get; }

    public ICommand PaginaAnteriorCommand { get; }

    public ICommand PaginaSiguienteCommand { get; }

    public ICommand NuevaFichaCommand { get; }

    public ICommand EditarFichaCommand { get; }

    public ICommand GuardarFichaCommand { get; }

    public ICommand CancelarFormularioCommand { get; }

    public ICommand BorrarFichaCommand { get; }

    public ICommand VolverAlListadoCommand { get; }

    public ICommand AbrirImportacionCommand { get; }

    public ICommand CerrarImportacionCommand { get; }

    public ICommand ImportarCsvCommand { get; }

    public ICommand EscanearFiltroCommand { get; }

    public ICommand EscanearFormularioCommand { get; }

    public ICommand SincronizarFuentesCommand { get; }

    public ICommand ReintentarFuentesCommand { get; }

    public ObservableCollection<FichaBibliotecaVista> Fichas { get; } = [];

    public ObservableCollection<ErrorImportacionVista> ErroresImportacion { get; } = [];

    public ObservableCollection<FuenteExternaVista> Fuentes { get; } = [];

    public ObservableCollection<ConflictoVista> Conflictos { get; } = [];

    public ObservableCollection<EjecucionVista> Ejecuciones { get; } = [];

    public ObservableCollection<MapeoVista> Mapeos { get; } = [];

    public ObservableCollection<string> CamposCorregidos { get; } = [];

    public bool HaySesion => Sesion.HaySesion;

    public bool SinSesion => Sesion.SinSesion;

    public string Titulo => Biblioteca.Titulo;

    public string Subtitulo => Biblioteca.Subtitulo;

    public string Ayuda => Biblioteca.Ayuda;

    public string TextoCargando => Biblioteca.Cargando;

    public string TextoSinSesion => Biblioteca.SinSesion;

    public string TextoError => Biblioteca.Error;

    public string TextoReintentar => Biblioteca.Reintentar;

    public string TextoVacio => Biblioteca.TextoVacio;

    public string TextoVolver => Biblioteca.VolverColeccion;

    public string TextoNuevaFicha => Biblioteca.NuevaFicha;

    public string TextoEditar => Biblioteca.Editar;

    public string TextoBorrar => Biblioteca.Borrar;

    public string TextoGuardar => Biblioteca.Guardar;

    public string TextoCancelar => Biblioteca.Cancelar;

    public string TextoImportar => Biblioteca.Importar;

    public string TextoBuscar => Biblioteca.Buscar;

    public string TextoEscanear => Biblioteca.Escanear;

    public string TextoTituloFormulario => _esNuevaFicha ? Biblioteca.NuevaFicha : Biblioteca.Editar;

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                NotificarVistas();
                NotificarPermisos();
            }
        }
    }

    public bool Actualizando
    {
        get => _actualizando;
        private set
        {
            if (Set(ref _actualizando, value))
            {
                NotificarPermisos();
            }
        }
    }

    public bool Operando
    {
        get => _operando;
        private set
        {
            if (Set(ref _operando, value))
            {
                NotificarPermisos();
            }
        }
    }

    public bool Guardando
    {
        get => _guardando;
        private set
        {
            if (Set(ref _guardando, value))
            {
                NotificarPermisos();
            }
        }
    }

    public bool Importando
    {
        get => _importando;
        private set
        {
            if (Set(ref _importando, value))
            {
                NotificarPermisos();
            }
        }
    }

    public bool ViendoDetalle
    {
        get => _viendoDetalle;
        private set
        {
            if (Set(ref _viendoDetalle, value))
            {
                NotificarVistas();
            }
        }
    }

    public bool FormularioVisible
    {
        get => _formularioVisible;
        private set
        {
            if (Set(ref _formularioVisible, value))
            {
                NotificarVistas();
            }
        }
    }

    public bool MostrarImportacion
    {
        get => _mostrarImportacion;
        private set => Set(ref _mostrarImportacion, value);
    }

    public bool EsNuevaFicha => _esNuevaFicha;

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(HayError));
                NotificarVistas();
            }
        }
    }

    public string? ErrorFiltro
    {
        get => _errorFiltro;
        private set
        {
            if (Set(ref _errorFiltro, value))
            {
                OnPropertyChanged(nameof(HayErrorFiltro));
            }
        }
    }

    public string? ErrorFormulario
    {
        get => _errorFormulario;
        private set
        {
            if (Set(ref _errorFormulario, value))
            {
                OnPropertyChanged(nameof(HayErrorFormulario));
            }
        }
    }

    public string? ErrorAccion
    {
        get => _errorAccion;
        private set
        {
            if (Set(ref _errorAccion, value))
            {
                OnPropertyChanged(nameof(HayErrorAccion));
            }
        }
    }

    public string? Mensaje
    {
        get => _mensaje;
        private set
        {
            if (Set(ref _mensaje, value))
            {
                OnPropertyChanged(nameof(HayMensaje));
            }
        }
    }

    public string? MensajeImportacion
    {
        get => _mensajeImportacion;
        private set
        {
            if (Set(ref _mensajeImportacion, value))
            {
                OnPropertyChanged(nameof(HayMensajeImportacion));
            }
        }
    }

    public string? ErrorImportacion
    {
        get => _errorImportacion;
        private set
        {
            if (Set(ref _errorImportacion, value))
            {
                OnPropertyChanged(nameof(HayErrorImportacion));
            }
        }
    }

    public string FiltroCodigo
    {
        get => _filtroCodigo;
        set
        {
            if (Set(ref _filtroCodigo, value ?? string.Empty))
            {
                ErrorFiltro = null;
            }
        }
    }

    public string FiltroTitulo
    {
        get => _filtroTitulo;
        set
        {
            if (Set(ref _filtroTitulo, value ?? string.Empty))
            {
                ErrorFiltro = null;
            }
        }
    }

    public string FiltroColeccion
    {
        get => _filtroColeccion;
        set
        {
            if (Set(ref _filtroColeccion, value ?? string.Empty))
            {
                ErrorFiltro = null;
            }
        }
    }

    public string FiltroEditorial
    {
        get => _filtroEditorial;
        set
        {
            if (Set(ref _filtroEditorial, value ?? string.Empty))
            {
                ErrorFiltro = null;
            }
        }
    }

    public string FiltroNumero
    {
        get => _filtroNumero;
        set
        {
            if (Set(ref _filtroNumero, value ?? string.Empty))
            {
                ErrorFiltro = null;
            }
        }
    }

    public int Pagina
    {
        get => _paginaActual;
        private set
        {
            if (Set(ref _paginaActual, value))
            {
                OnPropertyChanged(nameof(Mostrando));
                OnPropertyChanged(nameof(PaginaTexto));
                NotificarPaginacion();
            }
        }
    }

    public int TotalPaginas => Listado.TotalPaginas(_pagina.Total, _pagina.PorPagina);

    public string Mostrando => _pagina.Total == 0
        ? Biblioteca.Resumen(0)
        : Listado.Mostrando(_pagina.Total, Pagina, _pagina.PorPagina);

    public string PaginaTexto => $"Página {Pagina} de {TotalPaginas} · {Mostrando}";

    public string Resumen => Biblioteca.Resumen(_pagina.Total);

    public bool HayFichas => Fichas.Count > 0;

    public bool MostrarVacio => MostrarLista && !HayFichas;

    public bool HayPaginacion => _pagina.Total > 0;

    public bool PuedeIrAnterior => Pagina > 1 && !Actualizando && !Operando && !Cargando;

    public bool PuedeIrSiguiente => Pagina < TotalPaginas && !Actualizando && !Operando && !Cargando;

    public bool PuedeBuscar => HaySesion && !Cargando && !Actualizando && !Operando;

    public bool PuedeGuardar => !Guardando && !Operando;

    public bool PuedeOperar => !Operando && !Guardando && !Importando;

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool HayErrorFiltro => !string.IsNullOrWhiteSpace(ErrorFiltro);

    public bool HayErrorFormulario => !string.IsNullOrWhiteSpace(ErrorFormulario);

    public bool HayErrorAccion => !string.IsNullOrWhiteSpace(ErrorAccion);

    public bool HayMensaje => !string.IsNullOrWhiteSpace(Mensaje);

    public bool HayMensajeImportacion => !string.IsNullOrWhiteSpace(MensajeImportacion);

    public bool HayErrorImportacion => !string.IsNullOrWhiteSpace(ErrorImportacion);

    public bool HayErroresImportacion => ErroresImportacion.Count > 0;

    public bool MostrarLista => HaySesion && !Cargando && !HayError && !ViendoDetalle && !FormularioVisible;

    public bool MostrarDetalle => HaySesion && !Cargando && !HayError && ViendoDetalle
        && FichaActual is not null && !FormularioVisible;

    public bool MostrarFormulario => HaySesion && !Cargando && !HayError && FormularioVisible;

    public FichaBibliotecaVista? FichaActual
    {
        get => _fichaActual;
        private set
        {
            if (Set(ref _fichaActual, value))
            {
                NotificarDetalle();
                NotificarPermisos();
            }
        }
    }

    public string DetalleTitulo => FichaActual?.Titulo ?? string.Empty;

    public string DetalleEtiqueta => FichaActual?.Etiqueta ?? string.Empty;

    public string DetalleColeccion => FichaActual?.Coleccion ?? string.Empty;

    public string DetalleEditorial => FichaActual?.Editorial ?? string.Empty;

    public string DetalleCodigo => FichaActual?.Codigo ?? string.Empty;

    public string FormularioColeccion
    {
        get => _formularioColeccion;
        set => Set(ref _formularioColeccion, value ?? string.Empty);
    }

    public string FormularioTitulo
    {
        get => _formularioTitulo;
        set => Set(ref _formularioTitulo, value ?? string.Empty);
    }

    public string FormularioEditorial
    {
        get => _formularioEditorial;
        set => Set(ref _formularioEditorial, value ?? string.Empty);
    }

    public string FormularioNumero
    {
        get => _formularioNumero;
        set => Set(ref _formularioNumero, value ?? string.Empty);
    }

    public string FormularioEdicion
    {
        get => _formularioEdicion;
        set => Set(ref _formularioEdicion, value ?? string.Empty);
    }

    public string FormularioCodigo
    {
        get => _formularioCodigo;
        set => Set(ref _formularioCodigo, value ?? string.Empty);
    }

    public string CsvImportacion
    {
        get => _csvImportacion;
        set
        {
            if (Set(ref _csvImportacion, value ?? string.Empty))
            {
                ErrorImportacion = null;
            }
        }
    }

    public string TextoFuentesTitulo => MensajesFuentes.Titulo;

    public string TextoFuentesExplicacion => MensajesFuentes.Explicacion;

    public string TextoFuentesCargando => MensajesFuentes.Cargando;

    public string TextoFuentesReintentar => MensajesFuentes.Reintentar;

    public string TextoFuentesSinFuentes => MensajesFuentes.SinFuentes;

    public string TextoFuentesSinFuentesAyuda => MensajesFuentes.SinFuentesAyuda;

    public string TextoFuentesSincronizar => MensajesFuentes.Sincronizar;

    public string TextoFuentesSincronizarFuente => MensajesFuentes.SincronizarFuente;

    public string TextoFuentesSincronizando => MensajesFuentes.Sincronizando;

    public string TextoFuentesConflictos => MensajesFuentes.Conflictos;

    public string TextoFuentesSinConflictos => MensajesFuentes.SinConflictos;

    public string TextoFuentesEjecuciones => MensajesFuentes.Ejecuciones;

    public string TextoFuentesSinEjecuciones => MensajesFuentes.SinEjecuciones;

    public string TextoFuentesProcedencia => MensajesFuentes.Procedencia;

    public string TextoFuentesCargandoProcedencia => MensajesFuentes.CargandoProcedencia;

    public string TextoFuentesMapeos => MensajesFuentes.Mapeos;

    public string TextoFuentesSinMapeos => MensajesFuentes.SinMapeos;

    public string TextoFuentesCorregidos => MensajesFuentes.Corregidos;

    public string TextoFuentesSinCorrecciones => MensajesFuentes.SinCorrecciones;

    public string TextoFuentesAplicar => MensajesFuentes.Aplicar;

    public string TextoFuentesDescartar => MensajesFuentes.Descartar;

    public string TextoFuentesVincular => MensajesFuentes.Vincular;

    public string TextoFuentesCrear => MensajesFuentes.Crear;

    public string TextoFuentesRetirarMapeo => MensajesFuentes.RetirarMapeo;

    public bool CargandoFuentes
    {
        get => _cargandoFuentes;
        private set
        {
            if (Set(ref _cargandoFuentes, value))
            {
                NotificarFuentes();
                NotificarPermisos();
            }
        }
    }

    public bool Sincronizando
    {
        get => _sincronizando;
        private set
        {
            if (Set(ref _sincronizando, value))
            {
                NotificarPermisos();
            }
        }
    }

    public string? ErrorFuentes
    {
        get => _errorFuentes;
        private set
        {
            if (Set(ref _errorFuentes, value))
            {
                OnPropertyChanged(nameof(HayErrorFuentes));
                NotificarFuentes();
            }
        }
    }

    public bool HayErrorFuentes => !string.IsNullOrWhiteSpace(ErrorFuentes);

    public string? MensajeFuentes
    {
        get => _mensajeFuentes;
        private set
        {
            if (Set(ref _mensajeFuentes, value))
            {
                OnPropertyChanged(nameof(HayMensajeFuentes));
            }
        }
    }

    public bool HayMensajeFuentes => !string.IsNullOrWhiteSpace(MensajeFuentes);

    public string? ErrorConflictos
    {
        get => _errorConflictos;
        private set
        {
            if (Set(ref _errorConflictos, value))
            {
                OnPropertyChanged(nameof(HayErrorConflictos));
            }
        }
    }

    public bool HayErrorConflictos => !string.IsNullOrWhiteSpace(ErrorConflictos);

    public string? ErrorProcedencia
    {
        get => _errorProcedencia;
        private set
        {
            if (Set(ref _errorProcedencia, value))
            {
                OnPropertyChanged(nameof(HayErrorProcedencia));
            }
        }
    }

    public bool HayErrorProcedencia => !string.IsNullOrWhiteSpace(ErrorProcedencia);

    public string? MensajeProcedencia
    {
        get => _mensajeProcedencia;
        private set
        {
            if (Set(ref _mensajeProcedencia, value))
            {
                OnPropertyChanged(nameof(HayMensajeProcedencia));
            }
        }
    }

    public bool HayMensajeProcedencia => !string.IsNullOrWhiteSpace(MensajeProcedencia);

    public bool CargandoProcedencia
    {
        get => _cargandoProcedencia;
        private set
        {
            if (Set(ref _cargandoProcedencia, value))
            {
                OnPropertyChanged(nameof(MostrarSinMapeos));
                OnPropertyChanged(nameof(MostrarSinCorrecciones));
            }
        }
    }

    public bool ProcedenciaCargada
    {
        get => _procedenciaCargada;
        private set
        {
            if (Set(ref _procedenciaCargada, value))
            {
                OnPropertyChanged(nameof(MostrarSinMapeos));
                OnPropertyChanged(nameof(MostrarSinCorrecciones));
            }
        }
    }

    public string CamposCorregidosTexto
    {
        get => _camposCorregidos ?? string.Empty;
        private set => Set(ref _camposCorregidos, value);
    }

    public bool HayFuentes => Fuentes.Count > 0;

    public bool HayFuentesActivas => Fuentes.Any(fuente => fuente.Activa);

    public bool MostrarSinFuentes => HaySesion && !CargandoFuentes && !HayErrorFuentes && !HayFuentes;

    public bool MostrarSincronizarFuentes => HaySesion && !CargandoFuentes
        && !HayErrorFuentes && HayFuentesActivas;

    public bool HayConflictos => Conflictos.Count > 0;

    public bool MostrarConflictosFuentes => HaySesion && !CargandoFuentes
        && !HayErrorFuentes && (HayFuentes || HayConflictos);

    public bool MostrarSinConflictos => MostrarConflictosFuentes && !HayConflictos;

    public bool HayEjecuciones => Ejecuciones.Count > 0;

    public bool MostrarEjecucionesFuentes => HaySesion && !CargandoFuentes
        && !HayErrorFuentes && (HayFuentes || HayEjecuciones);

    public bool MostrarSinEjecuciones => MostrarEjecucionesFuentes && !HayEjecuciones;

    public bool HayMapeos => Mapeos.Count > 0;

    public bool MostrarSinMapeos => ProcedenciaCargada && !CargandoProcedencia && !HayErrorProcedencia && !HayMapeos;

    public bool HayCamposCorregidos => CamposCorregidos.Count > 0;

    public bool MostrarSinCorrecciones => ProcedenciaCargada && !CargandoProcedencia
        && !HayErrorProcedencia && !HayCamposCorregidos;

    public bool PuedeSincronizar => HaySesion && !Sincronizando && !Operando && !Guardando
        && !Importando && !CargandoFuentes;

    public bool PuedeReintentarFuentes => HaySesion && !CargandoFuentes;

    public bool PuedeResolver => HaySesion && !Sincronizando && !Operando && !Guardando && !Importando;

    /// <summary>
    /// Carga fuentes, conflictos pendientes y últimas ejecuciones sin tumbar el
    /// catálogo si la administración de fuentes no está disponible.
    /// </summary>
    public async Task CargarFuentesAsync(CancellationToken ct = default)
    {
        if (!HaySesion)
        {
            return;
        }

        CargandoFuentes = true;
        ErrorFuentes = null;
        ErrorConflictos = null;

        try
        {
            await RecargarFuentesAsync(ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            ErrorFuentes = MensajesFuentes.Error;
        }
        finally
        {
            CargandoFuentes = false;
        }
    }

    /// <summary>Sincroniza todas las fuentes activas o solo la indicada.</summary>
    public async Task SincronizarFuentesAsync(string? alias = null, CancellationToken ct = default)
    {
        if (!HaySesion || !PuedeSincronizar)
        {
            return;
        }

        Sincronizando = true;
        ErrorFuentes = null;
        MensajeFuentes = null;
        ErrorConflictos = null;

        try
        {
            var resultado = await _api.SincronizarFuentesAsync(alias, ct);
            MensajeFuentes = MensajesFuentes.SincronizacionCompletada(resultado.Ejecuciones.Length);
            await RecargarFuentesAsync(ct);
            _listaCargada = false;
            if (ViendoDetalle && FichaActual is not null)
            {
                await RecargarFichaActualAsync(ct);
            }
            else if (!FormularioVisible && !HayError)
            {
                await CargarConFiltrosAsync(Pagina, ct);
            }
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            ErrorFuentes = MensajesFuentes.FuenteNoEncontrada;
        }
        catch (ErrorApiException ex)
        {
            ErrorFuentes = string.IsNullOrWhiteSpace(ex.Message)
                ? MensajesFuentes.ErrorSincronizar
                : $"{MensajesFuentes.ErrorSincronizar} {ex.Message}";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ErrorFuentes = MensajesFuentes.ErrorSincronizar;
        }
        finally
        {
            Sincronizando = false;
        }
    }

    /// <summary>Resuelve un conflicto pendiente con aplicar, descartar, vincular o crear.</summary>
    public async Task ResolverConflictoAsync(
        Guid conflictoId,
        string accion,
        Guid? fichaId = null,
        CancellationToken ct = default)
    {
        if (!HaySesion || !PuedeResolver)
        {
            return;
        }

        Operando = true;
        ErrorConflictos = null;
        MensajeFuentes = null;
        MensajeProcedencia = null;

        try
        {
            await _api.ResolverConflictoFuenteAsync(conflictoId, accion, fichaId, ct);
            MensajeFuentes = MensajesFuentes.ConflictoResuelto;
            await RecargarFuentesAsync(ct);
            _listaCargada = false;
            if (ViendoDetalle && FichaActual is not null)
            {
                await RecargarFichaActualAsync(ct);
            }
            else if (!FormularioVisible && !HayError)
            {
                await CargarConFiltrosAsync(Pagina, ct);
            }
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex)
        {
            ErrorConflictos = string.IsNullOrWhiteSpace(ex.Message)
                ? MensajesFuentes.ErrorResolver
                : ex.Message;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ErrorConflictos = MensajesFuentes.ErrorResolver;
        }
        finally
        {
            Operando = false;
        }
    }

    /// <summary>Retira un mapeo externo tras confirmarlo y recarga la procedencia.</summary>
    public async Task RetirarMapeoAsync(Guid mapeoId, CancellationToken ct = default)
    {
        if (!HaySesion || !PuedeResolver)
        {
            return;
        }

        if (Interaccion is not null && !await Interaccion.ConfirmarAsync(
                MensajesFuentes.RetirarMapeo,
                "El mapeo externo dejará de relacionar esta ficha con su identificador de origen.",
                "Sí, retirar",
                "Cancelar"))
        {
            return;
        }

        Operando = true;
        ErrorProcedencia = null;
        MensajeProcedencia = null;

        try
        {
            await _api.RetirarMapeoFuenteAsync(mapeoId, ct);
            if (FichaActual is not null)
            {
                await CargarProcedenciaAsync(FichaActual.Id, ct);
            }

            if (!HayErrorProcedencia)
            {
                MensajeProcedencia = MensajesFuentes.MapeoRetirado;
            }
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex)
        {
            ErrorProcedencia = string.IsNullOrWhiteSpace(ex.Message)
                ? MensajesFuentes.ErrorRetirarMapeo
                : ex.Message;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ErrorProcedencia = MensajesFuentes.ErrorRetirarMapeo;
        }
        finally
        {
            Operando = false;
        }
    }

    private async Task RecargarFuentesAsync(CancellationToken ct)
    {
        var tareaFuentes = _api.ListarFuentesAsync(ct);
        var tareaConflictos = _api.ListarConflictosFuentesAsync(null, ct);
        var tareaEjecuciones = _api.ListarEjecucionesFuentesAsync(limite: 20, ct: ct);
        await Task.WhenAll(tareaFuentes, tareaConflictos, tareaEjecuciones);
        AplicarFuentes(
            await tareaFuentes,
            await tareaConflictos,
            await tareaEjecuciones);
    }

    private void AplicarFuentes(
        FuenteExternaDto[] fuentes,
        ConflictoSincronizacionDto[] conflictos,
        EjecucionSincronizacionDto[] ejecuciones)
    {
        Fuentes.Clear();
        foreach (var fuente in fuentes)
        {
            var vista = new FuenteExternaVista(fuente)
            {
                SincronizarCommand = new ComandoAsync(
                    () => SincronizarFuentesAsync(fuente.Alias),
                    () => fuente.Activa && PuedeSincronizar),
            };
            Fuentes.Add(vista);
        }

        Conflictos.Clear();
        foreach (var conflicto in conflictos)
        {
            var vista = new ConflictoVista(conflicto)
            {
                AplicarCommand = new ComandoAsync(
                    () => ResolverConflictoAsync(conflicto.Id, "aplicar", conflicto.FichaBibliotecaId),
                    () => PuedeResolver),
                DescartarCommand = new ComandoAsync(
                    () => ResolverConflictoAsync(conflicto.Id, "descartar"),
                    () => PuedeResolver),
                CrearCommand = new ComandoAsync(
                    () => ResolverConflictoAsync(conflicto.Id, "crear"),
                    () => PuedeResolver),
            };
            foreach (var candidato in vista.Candidatos)
            {
                candidato.VincularCommand = new ComandoAsync(
                    () => ResolverConflictoAsync(conflicto.Id, "vincular", candidato.Id),
                    () => PuedeResolver);
            }

            Conflictos.Add(vista);
        }

        Ejecuciones.Clear();
        foreach (var ejecucion in ejecuciones)
        {
            Ejecuciones.Add(new EjecucionVista(ejecucion));
        }

        NotificarFuentes();
        ActualizarHabilitacionFuentes();
    }

    private async Task CargarProcedenciaAsync(Guid fichaId, CancellationToken ct)
    {
        LimpiarProcedencia();
        CargandoProcedencia = true;

        try
        {
            var procedencia = await _api.ObtenerProcedenciaAsync(fichaId, ct);
            if (procedencia is null)
            {
                ErrorProcedencia = MensajesFuentes.ErrorProcedencia;
                return;
            }

            foreach (var mapeo in procedencia.Mapeos)
            {
                var vista = new MapeoVista(mapeo)
                {
                    RetirarCommand = new ComandoAsync(
                        () => RetirarMapeoAsync(mapeo.Id),
                        () => PuedeResolver),
                };
                Mapeos.Add(vista);
            }

            foreach (var campo in procedencia.CamposCorregidos)
            {
                CamposCorregidos.Add(campo);
            }

            CamposCorregidosTexto = procedencia.CamposCorregidos.Length == 0
                ? string.Empty
                : string.Join(", ", procedencia.CamposCorregidos);
            ProcedenciaCargada = true;
            NotificarProcedencia();
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ErrorApiException or HttpRequestException or System.Text.Json.JsonException)
        {
            ErrorProcedencia = MensajesFuentes.ErrorProcedencia;
        }
        finally
        {
            CargandoProcedencia = false;
        }
    }

    private void LimpiarProcedencia()
    {
        Mapeos.Clear();
        CamposCorregidos.Clear();
        CamposCorregidosTexto = string.Empty;
        ErrorProcedencia = null;
        MensajeProcedencia = null;
        ProcedenciaCargada = false;
        NotificarProcedencia();
    }

    private void NotificarProcedencia()
    {
        OnPropertyChanged(nameof(HayMapeos));
        OnPropertyChanged(nameof(MostrarSinMapeos));
        OnPropertyChanged(nameof(HayCamposCorregidos));
        OnPropertyChanged(nameof(MostrarSinCorrecciones));
    }

    private void NotificarFuentes()
    {
        OnPropertyChanged(nameof(HayFuentes));
        OnPropertyChanged(nameof(HayFuentesActivas));
        OnPropertyChanged(nameof(MostrarSinFuentes));
        OnPropertyChanged(nameof(MostrarSincronizarFuentes));
        OnPropertyChanged(nameof(HayConflictos));
        OnPropertyChanged(nameof(MostrarConflictosFuentes));
        OnPropertyChanged(nameof(MostrarSinConflictos));
        OnPropertyChanged(nameof(HayEjecuciones));
        OnPropertyChanged(nameof(MostrarEjecucionesFuentes));
        OnPropertyChanged(nameof(MostrarSinEjecuciones));
        OnPropertyChanged(nameof(PuedeReintentarFuentes));
    }

    private void ActualizarHabilitacionFuentes()
    {
        var puedeSincronizar = PuedeSincronizar;
        var puedeResolver = PuedeResolver;
        foreach (var fuente in Fuentes)
        {
            fuente.Habilitado = puedeSincronizar && fuente.Activa;
        }

        foreach (var conflicto in Conflictos)
        {
            conflicto.Habilitado = puedeResolver;
            foreach (var candidato in conflicto.Candidatos)
            {
                candidato.Habilitado = puedeResolver;
            }
        }

        foreach (var mapeo in Mapeos)
        {
            mapeo.Habilitado = puedeResolver;
        }
    }

    /// <summary>
    /// Configura la apertura de la pantalla: una ficha concreta, un código
    /// filtrado o el formulario de alta con el código ya puesto.
    /// </summary>
    public void Configurar(Guid? fichaId = null, string? codigo = null, bool nueva = false)
    {
        _fichaIdInicial = fichaId;
        _codigoInicial = codigo;
        _nuevaInicial = nueva;
        _iniciado = false;
        _listaCargada = false;

        if (!string.IsNullOrWhiteSpace(codigo))
        {
            FiltroCodigo = codigo.Trim();
        }
    }

    /// <summary>Se suscribe al estado de sesión mientras la pantalla se ve.</summary>
    public void Activar()
    {
        if (_suscritoASesion)
        {
            return;
        }

        _suscritoASesion = true;
        Sesion.SesionCambiada += AlCambiarSesionAsync;
        Sesion.PropertyChanged += _alCambiarPropiedadSesion;
        NotificarSesion();
    }

    public void Desactivar()
    {
        if (!_suscritoASesion)
        {
            return;
        }

        _suscritoASesion = false;
        Sesion.SesionCambiada -= AlCambiarSesionAsync;
        Sesion.PropertyChanged -= _alCambiarPropiedadSesion;
    }

    public async Task IniciarAsync(bool conFuentes = false, CancellationToken ct = default)
    {
        if (_iniciado)
        {
            if (!HaySesion)
            {
                Limpiar();
                return;
            }

            Task? tareaFuentes = conFuentes ? CargarFuentesAsync(ct) : null;
            try
            {
                if (FormularioVisible)
                {
                    return;
                }

                if (ViendoDetalle && FichaActual is not null)
                {
                    await RecargarFichaActualAsync(ct);
                }
                else if (!_listaCargada)
                {
                    await CargarAsync(ct);
                }
            }
            finally
            {
                if (tareaFuentes is not null)
                {
                    await tareaFuentes;
                }
            }

            return;
        }

        _iniciado = true;
        Cargando = true;
        Task? fuentesIniciales = null;

        try
        {
            await Sesion.RestaurarAsync(ct);
            if (!HaySesion)
            {
                return;
            }

            if (conFuentes)
            {
                fuentesIniciales = CargarFuentesAsync(ct);
            }

            if (_nuevaInicial)
            {
                AbrirFormularioNueva(_codigoInicial);
            }
            else if (_fichaIdInicial is { } fichaId)
            {
                await AbrirFichaInicialAsync(fichaId, ct);
            }
            else
            {
                await CargarInicialAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaBibliotecaFallida(_registro, ex.GetType().Name);
            Error = Biblioteca.Error;
        }
        finally
        {
            Cargando = false;
            if (fuentesIniciales is not null)
            {
                await fuentesIniciales;
            }
        }
    }

    public async Task CargarAsync(CancellationToken ct = default)
    {
        if (!HaySesion)
        {
            return;
        }

        Cargando = true;
        try
        {
            await CargarConFiltrosAsync(Pagina, ct);
        }
        finally
        {
            Cargando = false;
        }
    }

    public async Task BuscarAsync(CancellationToken ct = default)
    {
        ErrorFiltro = null;
        if (!TryPrepararFiltros(out var codigo, out var numero))
        {
            return;
        }

        await CargarPaginaConFiltrosAsync(1, codigo, numero, ct);
    }

    public async Task EscanearFiltroAsync(CancellationToken ct = default)
    {
        ErrorFiltro = null;
        var resultado = await PedirCodigoAsync(ct);
        if (resultado.Cancelado)
        {
            return;
        }

        if (!resultado.HayCodigo)
        {
            ErrorFiltro = string.IsNullOrWhiteSpace(resultado.Error)
                ? "No se pudo leer el código. Escribe el código a mano."
                : resultado.Error;
            return;
        }

        FiltroCodigo = resultado.Codigo!;
        await BuscarAsync(ct);
    }

    public async Task EscanearFormularioAsync(CancellationToken ct = default)
    {
        ErrorFormulario = null;
        var resultado = await PedirCodigoAsync(ct);
        if (resultado.Cancelado)
        {
            return;
        }

        if (!resultado.HayCodigo)
        {
            ErrorFormulario = string.IsNullOrWhiteSpace(resultado.Error)
                ? "No se pudo leer el código. Escribe el código a mano."
                : resultado.Error;
            return;
        }

        FormularioCodigo = resultado.Codigo!;
    }

    private async Task<ResultadoEscaneo> PedirCodigoAsync(CancellationToken ct)
    {
        try
        {
            return await _escaner.EscanearAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            return new ResultadoEscaneo(null, "No se pudo abrir el escáner. Escribe el código a mano.");
        }
    }

    public async Task VerFichaAsync(FichaBibliotecaVista ficha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        ErrorAccion = null;
        Mensaje = null;
        ErrorFiltro = null;

        try
        {
            var actualizada = await _api.ObtenerFichaBibliotecaAsync(ficha.Id, ct);
            if (actualizada is null)
            {
                await VolverAlListadoAsync(ct);
                ErrorAccion = "La ficha ya no existe en el catálogo.";
                return;
            }

            FichaActual = new FichaBibliotecaVista(actualizada);
            FormularioVisible = false;
            ViendoDetalle = true;
            await CargarProcedenciaAsync(actualizada.Id, ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex)
        {
            ErrorAccion = $"No se pudo cargar la ficha: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaBibliotecaFallida(_registro, ex.GetType().Name);
            ErrorAccion = $"No se pudo cargar la ficha: {ex.Message}";
        }
    }

    public Task AbrirFormularioNuevaAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        AbrirFormularioNueva(null);
        return Task.CompletedTask;
    }

    public Task AbrirFormularioEdicionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (FichaActual is null)
        {
            return Task.CompletedTask;
        }

        _editandoId = FichaActual.Id;
        _esNuevaFicha = false;
        FormularioColeccion = FichaActual.Coleccion;
        FormularioTitulo = FichaActual.Titulo;
        FormularioEditorial = FichaActual.Editorial;
        FormularioNumero = FichaActual.Numero?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        FormularioEdicion = FichaActual.Edicion ?? string.Empty;
        FormularioCodigo = FichaActual.CodigoEan ?? string.Empty;
        ErrorFormulario = null;
        ErrorAccion = null;
        Mensaje = null;
        FormularioVisible = true;
        ViendoDetalle = false;
        OnPropertyChanged(nameof(EsNuevaFicha));
        OnPropertyChanged(nameof(TextoTituloFormulario));
        NotificarVistas();
        return Task.CompletedTask;
    }

    public async Task CancelarFormularioAsync(CancellationToken ct = default)
    {
        FormularioVisible = false;
        ErrorFormulario = null;
        ErrorAccion = null;

        if (!_esNuevaFicha && FichaActual is not null)
        {
            ViendoDetalle = true;
        }
        else
        {
            ViendoDetalle = false;
            if (!_listaCargada)
            {
                await CargarAsync(ct);
            }
        }
    }

    public async Task VolverAlListadoAsync(CancellationToken ct = default)
    {
        ErrorAccion = null;
        Mensaje = null;
        ErrorFormulario = null;
        FormularioVisible = false;
        ViendoDetalle = false;
        FichaActual = null;
        LimpiarProcedencia();

        if (!_listaCargada)
        {
            await CargarAsync(ct);
        }
    }

    public async Task GuardarFichaAsync(CancellationToken ct = default)
    {
        ErrorFormulario = null;
        if (!TryLeerNumero(FormularioNumero, out var numero, out var errorNumero))
        {
            ErrorFormulario = errorNumero;
            return;
        }

        var error = Validacion.ValidarFichaBiblioteca(
            FormularioColeccion,
            FormularioTitulo,
            FormularioEditorial,
            numero,
            FormularioEdicion);
        if (error is not null)
        {
            ErrorFormulario = error;
            return;
        }

        string? codigo = null;
        if (!string.IsNullOrWhiteSpace(FormularioCodigo))
        {
            var normalizado = Validacion.NormalizarCodigo(FormularioCodigo);
            if (!normalizado.EsValido)
            {
                ErrorFormulario = normalizado.Error;
                return;
            }

            codigo = normalizado.Codigo;
        }

        var peticion = new PeticionFichaBiblioteca(
            FormularioColeccion.Trim(),
            FormularioTitulo.Trim(),
            FormularioEditorial.Trim(),
            numero,
            string.IsNullOrWhiteSpace(FormularioEdicion) ? null : FormularioEdicion.Trim(),
            codigo);

        Guardando = true;
        ErrorAccion = null;
        Mensaje = null;

        try
        {
            var eraNueva = _editandoId is null;
            var guardada = eraNueva
                ? await _api.CrearFichaBibliotecaAsync(peticion, ct)
                : await _api.ActualizarFichaBibliotecaAsync(_editandoId!.Value, peticion, ct);

            FichaActual = new FichaBibliotecaVista(guardada);
            FormularioVisible = false;
            ViendoDetalle = true;
            Mensaje = eraNueva ? "Ficha creada." : "Ficha guardada.";
            _listaCargada = false;
            await CargarProcedenciaAsync(guardada.Id, ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex) when (ex.Estado == 409)
        {
            ErrorFormulario = ex.Message;
        }
        catch (ErrorApiException ex)
        {
            ErrorFormulario = $"No se pudo guardar la ficha: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.GuardarFichaBibliotecaFallida(_registro, ex.GetType().Name);
            ErrorFormulario = $"No se pudo guardar la ficha: {ex.Message}";
        }
        finally
        {
            Guardando = false;
        }
    }

    public async Task BorrarFichaAsync(CancellationToken ct = default)
    {
        var ficha = FichaActual;
        if (ficha is null || Interaccion is null)
        {
            return;
        }

        if (!await Interaccion.ConfirmarAsync(
                "Borrar ficha",
                $"¿Borrar «{ficha.Titulo}» ({ficha.Etiqueta}) del catálogo?",
                "Sí, borrar",
                "Cancelar"))
        {
            return;
        }

        Operando = true;
        ErrorAccion = null;
        Mensaje = null;

        try
        {
            await _api.BorrarFichaBibliotecaAsync(ficha.Id, ct);
            FichaActual = null;
            LimpiarProcedencia();
            ViendoDetalle = false;
            Mensaje = "Ficha borrada.";
            _listaCargada = false;
            await CargarPaginaConFiltrosAsync(1, null, null, ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            FichaActual = null;
            ViendoDetalle = false;
            _listaCargada = false;
            ErrorAccion = "La ficha ya no existe en el catálogo.";
            await CargarPaginaConFiltrosAsync(1, null, null, ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 409)
        {
            ErrorAccion = string.IsNullOrWhiteSpace(ex.Message)
                ? "No se puede borrar: la ficha está enlazada a un tomo heredado."
                : ex.Message;
        }
        catch (ErrorApiException ex)
        {
            ErrorAccion = $"No se pudo borrar la ficha: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.BajaFichaBibliotecaFallida(_registro, ex.GetType().Name);
            ErrorAccion = $"No se pudo borrar la ficha: {ex.Message}";
        }
        finally
        {
            Operando = false;
        }
    }

    public Task AbrirImportacionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ErrorAccion = null;
        Mensaje = null;
        LimpiarResultadoImportacion();
        MostrarImportacion = true;
        return Task.CompletedTask;
    }

    public Task CerrarImportacionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        LimpiarResultadoImportacion();
        MostrarImportacion = false;
        return Task.CompletedTask;
    }

    private void LimpiarResultadoImportacion()
    {
        ErrorImportacion = null;
        MensajeImportacion = null;
        ErroresImportacion.Clear();
        OnPropertyChanged(nameof(HayErroresImportacion));
    }

    public async Task ImportarCsvAsync(CancellationToken ct = default)
    {
        ErrorImportacion = null;
        MensajeImportacion = null;
        ErroresImportacion.Clear();
        OnPropertyChanged(nameof(HayErroresImportacion));
        ErrorAccion = null;

        if (string.IsNullOrWhiteSpace(CsvImportacion))
        {
            ErrorImportacion = "Pega el contenido CSV del Catálogo.";
            return;
        }

        Importando = true;

        try
        {
            var resultado = await _api.ImportarBibliotecaAsync(CsvImportacion, ct);
            foreach (var error in resultado.Errores)
            {
                ErroresImportacion.Add(new ErrorImportacionVista(error));
            }

            OnPropertyChanged(nameof(HayErroresImportacion));

            if (resultado.Importada)
            {
                MensajeImportacion = $"Importación aplicada: {resultado.Creadas} creadas y {resultado.Corregidas} corregidas.";
                CsvImportacion = string.Empty;
                FiltroCodigo = string.Empty;
                FiltroNumero = string.Empty;
                ErrorFiltro = null;
                _listaCargada = false;
                await CargarPaginaConFiltrosAsync(1, null, null, ct);
            }
            else
            {
                ErrorImportacion = resultado.Errores.Length > 0
                    ? "La importación no se aplicó. Corrige estos errores:"
                    : "La importación no se aplicó.";
            }
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex)
        {
            foreach (var error in ex.Errores)
            {
                ErroresImportacion.Add(new ErrorImportacionVista(error));
            }

            OnPropertyChanged(nameof(HayErroresImportacion));
            ErrorImportacion = ex.Errores.Count > 0
                ? "La importación no se aplicó. Corrige estos errores:"
                : $"No se pudo importar: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.ImportacionBibliotecaFallida(_registro, ex.GetType().Name);
            ErrorImportacion = $"No se pudo importar: {ex.Message}";
        }
        finally
        {
            Importando = false;
        }
    }

    /// <summary>Espera la última carga lanzada.</summary>
    public Task EsperarCargaAsync() => _ultimaCarga;

    private void AbrirFormularioNueva(string? codigo)
    {
        _editandoId = null;
        _esNuevaFicha = true;
        FormularioColeccion = string.Empty;
        FormularioTitulo = string.Empty;
        FormularioEditorial = string.Empty;
        FormularioNumero = string.Empty;
        FormularioEdicion = string.Empty;
        FormularioCodigo = string.IsNullOrWhiteSpace(codigo) ? string.Empty : codigo.Trim();
        ErrorFormulario = null;
        ErrorAccion = null;
        Mensaje = null;
        FichaActual = null;
        LimpiarProcedencia();
        ViendoDetalle = false;
        FormularioVisible = true;
        OnPropertyChanged(nameof(EsNuevaFicha));
        OnPropertyChanged(nameof(TextoTituloFormulario));
        NotificarVistas();
    }

    private async Task AbrirFichaInicialAsync(Guid fichaId, CancellationToken ct)
    {
        try
        {
            var ficha = await _api.ObtenerFichaBibliotecaAsync(fichaId, ct);
            if (ficha is null)
            {
                ErrorAccion = "La ficha ya no existe en el catálogo.";
                await CargarInicialAsync(ct);
                return;
            }

            FichaActual = new FichaBibliotecaVista(ficha);
            FormularioVisible = false;
            ViendoDetalle = true;
            await CargarProcedenciaAsync(ficha.Id, ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorApiException ex)
        {
            ErrorAccion = $"No se pudo cargar la ficha: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaBibliotecaFallida(_registro, ex.GetType().Name);
            ErrorAccion = $"No se pudo cargar la ficha: {ex.Message}";
        }
    }

    private async Task RecargarFichaActualAsync(CancellationToken ct)
    {
        if (FichaActual is null)
        {
            return;
        }

        try
        {
            var ficha = await _api.ObtenerFichaBibliotecaAsync(FichaActual.Id, ct);
            if (ficha is null)
            {
                FichaActual = null;
                LimpiarProcedencia();
                ViendoDetalle = false;
                ErrorAccion = "La ficha ya no existe en el catálogo.";
                await CargarConFiltrosAsync(1, ct);
                return;
            }

            FichaActual = new FichaBibliotecaVista(ficha);
            await CargarProcedenciaAsync(ficha.Id, ct);
        }
        catch (SesionCaducadaException)
        {
            await Sesion.CaducarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ErrorApiException or HttpRequestException)
        {
            // Se conserva la ficha ya visible y se permite reintentar al volver.
        }
    }

    private async Task CargarInicialAsync(CancellationToken ct)
    {
        if (!TryPrepararFiltros(out var codigo, out var numero))
        {
            await CargarPaginaConFiltrosAsync(1, null, null, ct);
            return;
        }

        await CargarPaginaConFiltrosAsync(1, codigo, numero, ct);
    }

    private async Task CargarConFiltrosAsync(int pagina, CancellationToken ct)
    {
        if (!TryPrepararFiltros(out var codigo, out var numero))
        {
            return;
        }

        await CargarPaginaConFiltrosAsync(pagina, codigo, numero, ct);
    }

    private bool TryPrepararFiltros(out string? codigo, out int? numero)
    {
        codigo = null;
        numero = null;
        ErrorFiltro = null;

        if (!string.IsNullOrWhiteSpace(FiltroCodigo))
        {
            var normalizado = Validacion.NormalizarCodigo(FiltroCodigo);
            if (!normalizado.EsValido)
            {
                ErrorFiltro = normalizado.Error;
                return false;
            }

            codigo = normalizado.Codigo;
        }

        if (!string.IsNullOrWhiteSpace(FiltroNumero))
        {
            if (!TryLeerNumero(FiltroNumero, out var leido, out var error))
            {
                ErrorFiltro = error;
                return false;
            }

            numero = leido;
        }

        return true;
    }

    private static bool TryLeerNumero(string? texto, out int? numero, out string? error)
    {
        numero = null;
        error = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (!int.TryParse(
                texto.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var valor) ||
            valor <= 0)
        {
            error = "El número debe ser un entero positivo o quedar vacío.";
            return false;
        }

        numero = valor;
        return true;
    }

    private async Task CargarPaginaConFiltrosAsync(
        int pagina,
        string? codigo,
        int? numero,
        CancellationToken ct)
    {
        var version = ++_versionCarga;
        var carga = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var anterior = _cargaActual;
        _cargaActual = carga;
        CancelarSeguro(anterior);
        Actualizando = true;

        try
        {
            var consulta = new ConsultaDeFichasBiblioteca(
                codigo,
                string.IsNullOrWhiteSpace(FiltroTitulo) ? null : FiltroTitulo,
                string.IsNullOrWhiteSpace(FiltroColeccion) ? null : FiltroColeccion,
                string.IsNullOrWhiteSpace(FiltroEditorial) ? null : FiltroEditorial,
                numero,
                pagina);

            var resultado = await _api.ListarBibliotecaAsync(consulta, carga.Token);
            if (version != _versionCarga)
            {
                return;
            }

            Error = null;
            Aplicar(resultado);
        }
        catch (SesionCaducadaException)
        {
            if (version == _versionCarga)
            {
                await Sesion.CaducarAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (carga.IsCancellationRequested)
        {
            // Otra búsqueda o página la sustituyó.
        }
        catch (ErrorApiException ex) when (ex.Estado == 404 && codigo is not null)
        {
            if (version == _versionCarga)
            {
                Error = null;
                Aplicar(new PaginaDeFichasBibliotecaDto([], 1, Listado.PorPagina, 0));
                ErrorFiltro = $"El código {codigo} no está en el catálogo.";
            }
        }
        catch (ErrorApiException ex)
        {
            if (version == _versionCarga)
            {
                RegistroEventos.CargaBibliotecaFallida(_registro, ex.GetType().Name);
                Error = Biblioteca.Error;
            }
        }
        catch (Exception ex)
        {
            if (version == _versionCarga)
            {
                RegistroEventos.CargaBibliotecaFallida(_registro, ex.GetType().Name);
                Error = Biblioteca.Error;
            }
        }
        finally
        {
            if (ReferenceEquals(_cargaActual, carga))
            {
                _cargaActual = null;
                Actualizando = false;
            }

            carga.Dispose();
        }
    }

    private void Aplicar(PaginaDeFichasBibliotecaDto pagina)
    {
        _pagina = pagina;
        _listaCargada = true;
        Pagina = pagina.Pagina;

        Fichas.Clear();
        foreach (var ficha in pagina.Fichas)
        {
            var vista = new FichaBibliotecaVista(ficha);
            vista.AbrirDetalleCommand = new ComandoAsync(() => VerFichaAsync(vista));
            Fichas.Add(vista);
        }

        OnPropertyChanged(nameof(HayFichas));
        OnPropertyChanged(nameof(MostrarVacio));
        OnPropertyChanged(nameof(Resumen));
        OnPropertyChanged(nameof(Mostrando));
        OnPropertyChanged(nameof(TotalPaginas));
        OnPropertyChanged(nameof(PaginaTexto));
        OnPropertyChanged(nameof(HayPaginacion));
        NotificarPaginacion();
    }

    private async Task CambiarPaginaAsync(int delta)
    {
        if (Actualizando || Operando)
        {
            return;
        }

        if (!TryPrepararFiltros(out var codigo, out var numero))
        {
            return;
        }

        var destino = Math.Clamp(Pagina + delta, 1, TotalPaginas);
        if (destino == Pagina)
        {
            return;
        }

        var carga = CargarPaginaConFiltrosAsync(destino, codigo, numero, CancellationToken.None);
        _ultimaCarga = carga;
        await carga;
    }

    private async Task AlCambiarSesionAsync(bool haySesion)
    {
        if (!haySesion)
        {
            Limpiar();
            return;
        }

        if (FormularioVisible)
        {
            return;
        }

        Cargando = true;
        try
        {
            if (ViendoDetalle && FichaActual is not null)
            {
                await RecargarFichaActualAsync(CancellationToken.None);
            }
            else
            {
                await CargarConFiltrosAsync(1, CancellationToken.None);
            }
        }
        finally
        {
            Cargando = false;
        }
    }

    private void Limpiar()
    {
        _versionCarga++;
        CancelarSeguro(_cargaActual);
        _cargaActual = null;
        _listaCargada = false;
        _pagina = new PaginaDeFichasBibliotecaDto([], 1, Listado.PorPagina, 0);
        Fichas.Clear();
        FichaActual = null;
        LimpiarProcedencia();
        ViendoDetalle = false;
        FormularioVisible = false;
        MostrarImportacion = false;
        Error = null;
        ErrorFiltro = null;
        ErrorFormulario = null;
        ErrorAccion = null;
        Mensaje = null;
        MensajeImportacion = null;
        ErrorImportacion = null;
        ErroresImportacion.Clear();
        Fuentes.Clear();
        Conflictos.Clear();
        Ejecuciones.Clear();
        ErrorFuentes = null;
        MensajeFuentes = null;
        ErrorConflictos = null;
        CargandoFuentes = false;
        Sincronizando = false;
        OnPropertyChanged(nameof(HayErroresImportacion));
        OnPropertyChanged(nameof(HayFichas));
        OnPropertyChanged(nameof(MostrarVacio));
        OnPropertyChanged(nameof(Resumen));
        OnPropertyChanged(nameof(Mostrando));
        OnPropertyChanged(nameof(TotalPaginas));
        OnPropertyChanged(nameof(PaginaTexto));
        OnPropertyChanged(nameof(HayPaginacion));
        NotificarVistas();
        NotificarPaginacion();
    }

    private static void CancelarSeguro(CancellationTokenSource? carga)
    {
        try
        {
            carga?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La carga anterior ya terminó y liberó su fuente.
        }
    }

    private void NotificarSesion()
    {
        OnPropertyChanged(nameof(HaySesion));
        OnPropertyChanged(nameof(SinSesion));
        NotificarVistas();
        NotificarFuentes();
        NotificarPermisos();
    }

    private void NotificarVistas()
    {
        OnPropertyChanged(nameof(MostrarLista));
        OnPropertyChanged(nameof(MostrarDetalle));
        OnPropertyChanged(nameof(MostrarFormulario));
        OnPropertyChanged(nameof(MostrarVacio));
    }

    private void NotificarPaginacion()
    {
        OnPropertyChanged(nameof(PuedeIrAnterior));
        OnPropertyChanged(nameof(PuedeIrSiguiente));
    }

    private void NotificarDetalle()
    {
        OnPropertyChanged(nameof(DetalleTitulo));
        OnPropertyChanged(nameof(DetalleEtiqueta));
        OnPropertyChanged(nameof(DetalleColeccion));
        OnPropertyChanged(nameof(DetalleEditorial));
        OnPropertyChanged(nameof(DetalleCodigo));
        NotificarVistas();
    }

    private void NotificarPermisos()
    {
        OnPropertyChanged(nameof(PuedeBuscar));
        OnPropertyChanged(nameof(PuedeGuardar));
        OnPropertyChanged(nameof(PuedeOperar));
        OnPropertyChanged(nameof(PuedeSincronizar));
        OnPropertyChanged(nameof(PuedeResolver));
        ActualizarHabilitacionFuentes();
        NotificarPaginacion();
    }

    private bool Set<T>(ref T campo, T valor, [CallerMemberName] string? propiedad = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor))
        {
            return false;
        }

        campo = valor;
        OnPropertyChanged(propiedad);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propiedad = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
}
