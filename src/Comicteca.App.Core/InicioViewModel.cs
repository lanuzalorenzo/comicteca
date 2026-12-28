using System.ComponentModel;
using System.Net;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>Una obra y editorial preparadas para el listado de «Mi colección».</summary>
public sealed class GrupoMiColeccionVista
{
    public GrupoMiColeccionVista(GrupoMiColeccionDto grupo)
    {
        Dto = grupo;
        ObraId = grupo.ObraId;
        Titulo = grupo.Titulo;
        Editorial = grupo.Editorial;
        Resumen = MiColeccion.ResumenGrupo(grupo);
    }

    public GrupoMiColeccionDto Dto { get; }

    public Guid ObraId { get; }

    public string Titulo { get; }

    public string Editorial { get; }

    public string Resumen { get; }

    public string TengoTxt => MiColeccion.EtiquetaTengo(Dto.Tengo);

    public string LeidoTxt => MiColeccion.EtiquetaLeido(Dto.Leido);

    public string CatalogoTxt => MiColeccion.EtiquetaCatalogo(Dto.Total);

    public bool TieneTengo => Dto.Tengo > 0;

    public bool TieneLeido => Dto.Leido > 0;

    public bool SinMarcas => MiColeccion.EstaSinMarcas(Dto.Tengo, Dto.Leido);

    public string SinMarcasTxt { get; } = MiColeccion.SinMarcas;

    public string Descripcion => $"{Titulo}, {Editorial}, {Resumen}";

    public ICommand AbrirObraCommand { get; internal set; } = null!;
}

/// <summary>
/// «Mi colección»: obras derivadas de las asociaciones de la cuenta, con
/// búsqueda por EAN/ISBN y estados «Tengo» y «Leído» independientes por ficha.
/// El catálogo se mantiene aparte y no hay alta libre de series ni tomos.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1822:Mark members as static",
    Justification = "Las propiedades de enlace de la vista se leen desde la instancia del ViewModel.")]
public sealed class InicioViewModel : INotifyPropertyChanged
{
    private readonly ClienteApi _api;
    private readonly ComprobadorDeSalud _salud;
    private readonly IEscannerDeCodigo _escaner;
    private readonly ILogger<InicioViewModel> _registro;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private PaginaDeMiColeccionDto _coleccion = PaginaDeMiColeccionDto.Vacia;
    private CancellationTokenSource? _cargaActual;
    private Task _ultimaCarga = Task.CompletedTask;
    private int _versionCarga;
    private bool _iniciado;
    private bool _cargando = true;
    private bool _actualizando;
    private bool _guardandoEstado;
    private string? _error;
    private string? _mensajeEstado;
    private string? _errorEstado;
    private string? _avisoConexion;
    private string _filtro = string.Empty;
    private string _editorialFiltro = Listado.TodasLasEditoriales;
    private string _textoVacio = MiColeccion.Vacio;
    private string _resumen = $"{MiColeccion.Tengo}: 0 · {MiColeccion.Leido}: 0";
    private int _pagina = 1;
    private EstadoSalud? _estadoApi;
    private string _codigoBusqueda = string.Empty;
    private bool _buscandoCodigo;
    private string? _errorCodigo;
    private string? _codigoFaltante;
    private FichaConEstadoDto? _fichaEncontrada;
    private bool _operando;

    public InicioViewModel(
        ClienteApi api,
        SesionPagina sesion,
        ComprobadorDeSalud salud,
        ILogger<InicioViewModel>? registro = null,
        IEscannerDeCodigo? escaner = null)
    {
        _api = api;
        _salud = salud;
        _escaner = escaner ?? new EscanerNoDisponible();
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<InicioViewModel>.Instance;

        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion) or nameof(SesionPagina.NombreCuenta))
            {
                NotificarSesion();
            }
        };

        ReintentarCommand = new ComandoAsync(CargarAsync);
        PaginaAnteriorCommand = new ComandoAsync(() => CambiarPaginaAsync(-1), () => PuedeIrAnterior);
        PaginaSiguienteCommand = new ComandoAsync(() => CambiarPaginaAsync(1), () => PuedeIrSiguiente);
        BuscarCodigoCommand = new ComandoAsync(BuscarPorCodigoAsync, () => PuedeBuscarCodigo);
        EscanearCodigoCommand = new ComandoAsync(EscanearCodigoAsync, () => PuedeBuscarCodigo);
        CambiarTengoEncontradaCommand = new ComandoAsync(
            () => CambiarEstadoEncontradaAsync(!TengoEncontrada, LeidoEncontrada),
            () => PuedeCambiarEstado);
        CambiarLeidoEncontradaCommand = new ComandoAsync(
            () => CambiarEstadoEncontradaAsync(TengoEncontrada, !LeidoEncontrada),
            () => PuedeCambiarEstado);
        AbrirObraEncontradaCommand = new ComandoAsync(AbrirObraEncontradaAsync, () => HayFichaEncontrada);
        AbrirCatalogoCodigoCommand = new ComandoAsync(AbrirCatalogoCodigoAsync, () => HayFaltaEnCatalogo);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand ReintentarCommand { get; }

    public ICommand PaginaAnteriorCommand { get; }

    public ICommand PaginaSiguienteCommand { get; }

    public ICommand BuscarCodigoCommand { get; }

    public ICommand EscanearCodigoCommand { get; }

    public ICommand CambiarTengoEncontradaCommand { get; }

    public ICommand CambiarLeidoEncontradaCommand { get; }

    public ICommand AbrirObraEncontradaCommand { get; }

    public ICommand AbrirCatalogoCodigoCommand { get; }

    public System.Collections.ObjectModel.ObservableCollection<GrupoMiColeccionVista> GruposVisibles { get; } = [];

    public List<string> Editoriales { get; private set; } = [Listado.TodasLasEditoriales];

    public bool HaySesion => Sesion.HaySesion;

    public bool SinSesion => Sesion.SinSesion;

    public string? NombreCuenta => Sesion.NombreCuenta;

    public string Titulo => MiColeccion.Titulo;

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                OnPropertyChanged(nameof(MostrarLista));
                NotificarPermisosCodigo();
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
                OnPropertyChanged(nameof(PuedeIrAnterior));
                OnPropertyChanged(nameof(PuedeIrSiguiente));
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
                OnPropertyChanged(nameof(PuedeIrAnterior));
                OnPropertyChanged(nameof(PuedeIrSiguiente));
            }
        }
    }

    public bool GuardandoEstado
    {
        get => _guardandoEstado;
        private set
        {
            if (Set(ref _guardandoEstado, value))
            {
                NotificarPermisosEstado();
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(HayError));
                OnPropertyChanged(nameof(MostrarLista));
            }
        }
    }

    public string? MensajeEstado
    {
        get => _mensajeEstado;
        private set
        {
            if (Set(ref _mensajeEstado, value))
            {
                OnPropertyChanged(nameof(HayMensajeEstado));
            }
        }
    }

    public string? ErrorEstado
    {
        get => _errorEstado;
        private set
        {
            if (Set(ref _errorEstado, value))
            {
                OnPropertyChanged(nameof(HayErrorEstado));
            }
        }
    }

    public string? AvisoConexion
    {
        get => _avisoConexion;
        private set
        {
            if (Set(ref _avisoConexion, value))
            {
                OnPropertyChanged(nameof(HayAvisoConexion));
            }
        }
    }

    public string Filtro
    {
        get => _filtro;
        set
        {
            if (Set(ref _filtro, value ?? string.Empty))
            {
                ProgramarCarga(resetPagina: true);
            }
        }
    }

    public string EditorialFiltro
    {
        get => _editorialFiltro;
        set
        {
            if (Set(ref _editorialFiltro, value ?? Listado.TodasLasEditoriales))
            {
                ProgramarCarga(resetPagina: true);
            }
        }
    }

    public string CodigoBusqueda
    {
        get => _codigoBusqueda;
        set
        {
            if (Set(ref _codigoBusqueda, value ?? string.Empty))
            {
                ErrorCodigo = null;
                CodigoFaltante = null;
            }
        }
    }

    public bool BuscandoCodigo
    {
        get => _buscandoCodigo;
        private set
        {
            if (Set(ref _buscandoCodigo, value))
            {
                NotificarPermisosCodigo();
            }
        }
    }

    public string? ErrorCodigo
    {
        get => _errorCodigo;
        private set
        {
            if (Set(ref _errorCodigo, value))
            {
                OnPropertyChanged(nameof(HayErrorCodigo));
            }
        }
    }

    public string? CodigoFaltante
    {
        get => _codigoFaltante;
        private set
        {
            if (Set(ref _codigoFaltante, value))
            {
                OnPropertyChanged(nameof(HayFaltaEnCatalogo));
                (AbrirCatalogoCodigoCommand as ComandoAsync)?.Elevar();
            }
        }
    }

    public FichaConEstadoDto? FichaEncontrada
    {
        get => _fichaEncontrada;
        private set
        {
            if (!Equals(_fichaEncontrada, value))
            {
                _fichaEncontrada = value;
                NotificarFichaEncontrada();
            }
        }
    }

    public bool HayErrorCodigo => !string.IsNullOrWhiteSpace(ErrorCodigo);

    public bool HayFaltaEnCatalogo => !string.IsNullOrWhiteSpace(CodigoFaltante);

    public bool HayFichaEncontrada => FichaEncontrada is not null;

    public string TituloEncontrada => FichaEncontrada?.Titulo ?? string.Empty;

    public string DetalleEncontrada => FichaEncontrada is null ? string.Empty : MiColeccion.Detalle(FichaEncontrada);

    public string CodigoEncontrada => FichaEncontrada is null ? string.Empty : MiColeccion.Codigo(FichaEncontrada);

    public bool TengoEncontrada => FichaEncontrada?.Tengo == true;

    public bool LeidoEncontrada => FichaEncontrada?.Leido == true;

    public bool HayMensajeEstado => !string.IsNullOrWhiteSpace(MensajeEstado);

    public bool HayErrorEstado => !string.IsNullOrWhiteSpace(ErrorEstado);

    public bool PuedeBuscarCodigo => HaySesion && !BuscandoCodigo && !GuardandoEstado;

    public bool PuedeCambiarEstado => HaySesion && HayFichaEncontrada && !GuardandoEstado && !BuscandoCodigo;

    public string TextoEscanear => MiColeccion.Escanear;

    public string TextoTengo => MiColeccion.Tengo;

    public string TextoLeido => MiColeccion.Leido;

    public string TextoAbrirObra => MiColeccion.AbrirObra;

    public string TextoAbrirCatalogo => MiColeccion.AbrirCatalogo;

    public string TextoVacio
    {
        get => _textoVacio;
        private set => Set(ref _textoVacio, value);
    }

    public bool HayVacio => _coleccion.Total == 0;

    public string Resumen
    {
        get => _resumen;
        private set => Set(ref _resumen, value);
    }

    public string ResumenTengo => $"{MiColeccion.Tengo}: {_coleccion.TotalTengo}";

    public string ResumenLeido => $"{MiColeccion.Leido}: {_coleccion.TotalLeido}";

    public int Pagina
    {
        get => _pagina;
        private set
        {
            if (Set(ref _pagina, value))
            {
                OnPropertyChanged(nameof(Mostrando));
                OnPropertyChanged(nameof(PaginaTexto));
                OnPropertyChanged(nameof(PuedeIrAnterior));
                OnPropertyChanged(nameof(PuedeIrSiguiente));
            }
        }
    }

    public int TotalPaginas => Listado.TotalPaginas(_coleccion.Total, _coleccion.PorPagina);

    public string Mostrando => Listado.Mostrando(_coleccion.Total, Pagina, _coleccion.PorPagina);

    public string PaginaTexto => $"Página {Pagina} de {TotalPaginas} · {Mostrando}";

    public bool PuedeIrAnterior => Pagina > 1 && !Operando && !Actualizando;

    public bool PuedeIrSiguiente => Pagina < TotalPaginas && !Operando && !Actualizando;

    public bool HayPaginacion => _coleccion.Total > 0;

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool HayAvisoConexion => !string.IsNullOrWhiteSpace(AvisoConexion);

    public bool MostrarLista => HaySesion && !Cargando && !HayError;

    public EstadoSalud? EstadoApi
    {
        get => _estadoApi;
        private set => Set(ref _estadoApi, value);
    }

    /// <summary>
    /// Se suscribe al estado de sesión mientras la pantalla se ve. La sesión es
    /// una sola para toda la aplicación: sin desuscribir, cada listado visitado
    /// quedaría retenido y recargaría en cada entrada o salida.
    /// </summary>
    public void Activar()
    {
        if (_suscritoASesion)
        {
            return;
        }

        _suscritoASesion = true;
        Sesion.SesionCambiada += AlCambiarSesionAsync;
        Sesion.PropertyChanged += _alCambiarPropiedadSesion;

        // Mientras estaba oculta pudo entrar o salir la sesión sin que esta
        // pantalla escuchara: al volver se refresca lo que depende de ella.
        NotificarSesion();
    }

    private void NotificarSesion()
    {
        OnPropertyChanged(nameof(HaySesion));
        OnPropertyChanged(nameof(SinSesion));
        OnPropertyChanged(nameof(NombreCuenta));
        OnPropertyChanged(nameof(MostrarLista));
        NotificarPermisosCodigo();
        NotificarPermisosEstado();
    }

    /// <summary>Deja de escuchar la sesión: la pantalla ya no se ve.</summary>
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

    public async Task IniciarAsync(CancellationToken ct = default)
    {
        if (_iniciado)
        {
            if (HaySesion)
            {
                await CargarAsync(ct);
            }
            else
            {
                // La sesión pudo cerrarse en otra pantalla mientras esta estaba oculta.
                LimpiarListado();
            }

            return;
        }

        _iniciado = true;
        Cargando = true;

        try
        {
            await Sesion.RestaurarAsync(ct);

            EstadoApi = await _salud.ComprobarAsync(ct);
            AvisoConexion = EstadoApi.Sana ? null : EstadoApi.Detalle;

            if (HaySesion)
            {
                var carga = CargarInternoAsync(ct);
                _ultimaCarga = carga;
                await carga;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.ArranqueFallido(_registro, ex.GetType().Name);
            Error = $"No se pudo arrancar: {ex.Message}";
        }
        finally
        {
            Cargando = false;
        }
    }

    public Task CerrarSesionAsync(CancellationToken ct = default) => Sesion.CerrarSesionAsync(ct);

    /// <summary>Espera la última recarga lanzada por un filtro o una página.</summary>
    public Task EsperarCargaAsync() => _ultimaCarga;

    public async Task CargarAsync(CancellationToken ct = default)
    {
        Cargando = true;
        try
        {
            var carga = CargarInternoAsync(ct);
            _ultimaCarga = carga;
            await carga;
        }
        finally
        {
            Cargando = false;
        }
    }

    public async Task AbrirObraAsync(GrupoMiColeccionVista grupo, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(grupo);
        if (Interaccion is not null)
        {
            await Interaccion.AbrirObraAsync(grupo.ObraId, grupo.Editorial);
        }
    }

    private async Task AbrirObraEncontradaAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (FichaEncontrada is { } ficha && Interaccion is not null)
        {
            await Interaccion.AbrirObraAsync(ficha.ObraId, ficha.Editorial);
        }
    }

    private async Task AbrirCatalogoCodigoAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!string.IsNullOrWhiteSpace(CodigoFaltante) && Interaccion is not null)
        {
            await Interaccion.AbrirBibliotecaAsync(codigo: CodigoFaltante);
        }
    }

    /// <summary>Busca un código tecleado en el catálogo y muestra los estados de la cuenta.</summary>
    public Task BuscarPorCodigoAsync(CancellationToken ct = default) =>
        BuscarCodigoInternoAsync(CodigoBusqueda, ct);

    /// <summary>Pide el código al escáner solo cuando el usuario pulsa el botón.</summary>
    public async Task EscanearCodigoAsync(CancellationToken ct = default)
    {
        if (!HaySesion)
        {
            ErrorCodigo = "Inicia sesión para buscar por código.";
            return;
        }

        if (BuscandoCodigo || GuardandoEstado)
        {
            return;
        }

        ResultadoEscaneo resultado;
        try
        {
            resultado = await _escaner.EscanearAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            ErrorCodigo = "No se pudo abrir el escáner. Escribe el código a mano.";
            return;
        }

        if (resultado.Cancelado)
        {
            return;
        }

        if (!resultado.HayCodigo)
        {
            CodigoFaltante = null;
            ErrorCodigo = string.IsNullOrWhiteSpace(resultado.Error)
                ? "No se pudo leer el código. Escribe el código a mano."
                : resultado.Error;
            return;
        }

        CodigoBusqueda = resultado.Codigo!;
        await BuscarCodigoInternoAsync(resultado.Codigo, ct);
    }

    private async Task BuscarCodigoInternoAsync(string? entrada, CancellationToken ct)
    {
        if (!HaySesion)
        {
            ErrorCodigo = "Inicia sesión para buscar por código.";
            return;
        }

        ErrorCodigo = null;
        CodigoFaltante = null;
        ErrorEstado = null;
        MensajeEstado = null;

        var normalizado = Validacion.NormalizarCodigo(entrada);
        if (!normalizado.EsValido)
        {
            ErrorCodigo = normalizado.Error;
            return;
        }

        var codigo = normalizado.Codigo!;
        CodigoBusqueda = codigo;
        BuscandoCodigo = true;

        try
        {
            var ficha = await _api.BuscarFichaPorCodigoAsync(codigo, ct);
            if (ficha is null)
            {
                FichaEncontrada = null;
                CodigoFaltante = codigo;
                ErrorCodigo = MiColeccion.NoEncontrada;
                return;
            }

            FichaEncontrada = ficha;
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
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            FichaEncontrada = null;
            ErrorCodigo = ex.Estado == 400 ? ex.Message : MiColeccion.ErrorBusqueda;
        }
        catch (Exception ex)
        {
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            FichaEncontrada = null;
            ErrorCodigo = MiColeccion.ErrorBusqueda;
        }
        finally
        {
            BuscandoCodigo = false;
        }
    }

    /// <summary>Cambia los estados de la ficha encontrada sin perder el otro estado.</summary>
    public async Task CambiarEstadoEncontradaAsync(bool tengo, bool leido, CancellationToken ct = default)
    {
        var ficha = FichaEncontrada;
        if (ficha is null || GuardandoEstado || !HaySesion)
        {
            return;
        }

        GuardandoEstado = true;
        ErrorEstado = null;
        MensajeEstado = null;

        try
        {
            var estado = await _api.GuardarEstadoCuentaAsync(ficha.Id, tengo, leido, ct);
            FichaEncontrada = ficha with { Tengo = estado.Tengo, Leido = estado.Leido };
            MensajeEstado = MiColeccion.Guardado;
            await CargarInternoAsync(ct);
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
            RegistroEventos.GuardarEstadoFallido(_registro, ex.GetType().Name);
            ErrorEstado = MiColeccion.MensajeErrorEstado((HttpStatusCode)ex.Estado);
        }
        catch (Exception ex)
        {
            RegistroEventos.GuardarEstadoFallido(_registro, ex.GetType().Name);
            ErrorEstado = MiColeccion.ErrorEstado;
        }
        finally
        {
            GuardandoEstado = false;
        }
    }

    private async Task AlCambiarSesionAsync(bool haySesion)
    {
        if (haySesion)
        {
            Cargando = true;
            try
            {
                var carga = CargarInternoAsync(CancellationToken.None);
                _ultimaCarga = carga;
                await carga;
            }
            finally
            {
                Cargando = false;
            }

            return;
        }

        LimpiarListado();
    }

    private void LimpiarListado()
    {
        _versionCarga++;
        CancelarSeguro(_cargaActual);
        _cargaActual = null;
        _coleccion = PaginaDeMiColeccionDto.Vacia;
        OnPropertyChanged(nameof(HayVacio));
        Pagina = 1;
        Actualizando = false;
        Operando = false;
        GuardandoEstado = false;
        GruposVisibles.Clear();
        Editoriales = [Listado.TodasLasEditoriales];
        OnPropertyChanged(nameof(Editoriales));
        Error = null;
        ErrorEstado = null;
        MensajeEstado = null;
        ErrorCodigo = null;
        CodigoFaltante = null;
        BuscandoCodigo = false;
        CodigoBusqueda = string.Empty;
        FichaEncontrada = null;
        ActualizarResumen();
        OnPropertyChanged(nameof(TotalPaginas));
        OnPropertyChanged(nameof(Mostrando));
        OnPropertyChanged(nameof(PaginaTexto));
        OnPropertyChanged(nameof(HayPaginacion));
        OnPropertyChanged(nameof(PuedeIrAnterior));
        OnPropertyChanged(nameof(PuedeIrSiguiente));
    }

    private void ProgramarCarga(bool resetPagina)
    {
        if (!HaySesion)
        {
            if (resetPagina)
            {
                Pagina = 1;
            }

            return;
        }

        _ultimaCarga = RecargarAsync(resetPagina);
    }

    private async Task RecargarAsync(bool resetPagina)
    {
        await CargarInternoAsync(CancellationToken.None, resetPagina ? 1 : null);
    }

    private async Task CargarInternoAsync(CancellationToken ct, int? paginaPedida = null)
    {
        var version = ++_versionCarga;
        var carga = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var anterior = _cargaActual;
        _cargaActual = carga;
        CancelarSeguro(anterior);
        Actualizando = true;

        try
        {
            while (true)
            {
                var pagina = await _api.ListarMiColeccionAsync(
                    paginaPedida ?? Pagina,
                    Filtro,
                    Listado.EditorialParaConsulta(EditorialFiltro),
                    carga.Token);

                if (version != _versionCarga)
                {
                    return;
                }

                Error = null;
                if (!Aplicar(pagina))
                {
                    break;
                }

                paginaPedida = null;
            }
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
        catch (ErrorApiException ex)
        {
            if (version == _versionCarga)
            {
                Error = $"{MiColeccion.Error} ({ex.Message})";
            }
        }
        catch (Exception ex)
        {
            if (version == _versionCarga)
            {
                RegistroEventos.CargaFallida(_registro, ex.GetType().Name);
                Error = MiColeccion.Error;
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

    private async Task CambiarPaginaAsync(int delta)
    {
        if (Actualizando)
        {
            return;
        }

        var destino = Math.Clamp(Pagina + delta, 1, TotalPaginas);
        if (destino == Pagina)
        {
            return;
        }

        var carga = CargarInternoAsync(CancellationToken.None, destino);
        _ultimaCarga = carga;
        await carga;
    }

    private static void CancelarSeguro(CancellationTokenSource? carga)
    {
        try
        {
            carga?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La carga anterior terminó y liberó su fuente antes de que esta
            // petición la sustituyera; ya no hay nada que cancelar.
        }
    }

    private bool Aplicar(PaginaDeMiColeccionDto pagina)
    {
        _coleccion = pagina;
        OnPropertyChanged(nameof(HayVacio));

        var disponibles = Listado.OpcionesDeEditorial(pagina.Editoriales);
        if (!Editoriales.SequenceEqual(disponibles, StringComparer.OrdinalIgnoreCase))
        {
            Editoriales = disponibles;
            OnPropertyChanged(nameof(Editoriales));
        }

        if (!Editoriales.Contains(EditorialFiltro, StringComparer.OrdinalIgnoreCase))
        {
            // La editorial filtrada desapareció: se limpia y se vuelve a pedir
            // la primera página sin filtro, como hace la web.
            _editorialFiltro = Listado.TodasLasEditoriales;
            OnPropertyChanged(nameof(EditorialFiltro));
            Pagina = 1;
            return true;
        }

        Pagina = pagina.Pagina;

        // Se sincroniza en sitio en vez de vaciar y volver a llenar: el
        // CollectionView conserva el encabezado (y el foco del buscador)
        // cuando cambia el filtro.
        var nuevas = pagina.Grupos.Select(CrearVista).ToList();
        var comunes = Math.Min(GruposVisibles.Count, nuevas.Count);
        for (var i = 0; i < comunes; i++)
        {
            var actual = GruposVisibles[i];
            var nueva = nuevas[i];
            if (actual.ObraId != nueva.ObraId || actual.Titulo != nueva.Titulo
                || actual.Editorial != nueva.Editorial || actual.Resumen != nueva.Resumen)
            {
                GruposVisibles[i] = nueva;
            }
        }

        for (var i = GruposVisibles.Count - 1; i >= nuevas.Count; i--)
        {
            GruposVisibles.RemoveAt(i);
        }

        for (var i = comunes; i < nuevas.Count; i++)
        {
            GruposVisibles.Add(nuevas[i]);
        }

        TextoVacio = !string.IsNullOrWhiteSpace(Filtro)
            ? $"Ninguna obra coincide con «{Filtro}»."
            : !string.IsNullOrWhiteSpace(Listado.EditorialParaConsulta(EditorialFiltro))
                ? $"Ninguna obra coincide con «{EditorialFiltro}»."
                : MiColeccion.Vacio;

        ActualizarResumen();
        OnPropertyChanged(nameof(TotalPaginas));
        OnPropertyChanged(nameof(Mostrando));
        OnPropertyChanged(nameof(PaginaTexto));
        OnPropertyChanged(nameof(HayPaginacion));
        OnPropertyChanged(nameof(PuedeIrAnterior));
        OnPropertyChanged(nameof(PuedeIrSiguiente));
        return false;
    }

    private GrupoMiColeccionVista CrearVista(GrupoMiColeccionDto grupo)
    {
        var vista = new GrupoMiColeccionVista(grupo);
        vista.AbrirObraCommand = new ComandoAsync(() => AbrirObraAsync(vista));
        return vista;
    }

    private void ActualizarResumen()
    {
        Resumen = $"{ResumenTengo} · {ResumenLeido}";
        OnPropertyChanged(nameof(ResumenTengo));
        OnPropertyChanged(nameof(ResumenLeido));
    }

    private void NotificarFichaEncontrada()
    {
        OnPropertyChanged(nameof(HayFichaEncontrada));
        OnPropertyChanged(nameof(TituloEncontrada));
        OnPropertyChanged(nameof(DetalleEncontrada));
        OnPropertyChanged(nameof(CodigoEncontrada));
        OnPropertyChanged(nameof(TengoEncontrada));
        OnPropertyChanged(nameof(LeidoEncontrada));
        (AbrirObraEncontradaCommand as ComandoAsync)?.Elevar();
        NotificarPermisosEstado();
    }

    private void NotificarPermisosCodigo() => NotificarPermisos();

    private void NotificarPermisosEstado() => NotificarPermisos();

    private void NotificarPermisos()
    {
        OnPropertyChanged(nameof(PuedeBuscarCodigo));
        OnPropertyChanged(nameof(PuedeCambiarEstado));
        (BuscarCodigoCommand as ComandoAsync)?.Elevar();
        (EscanearCodigoCommand as ComandoAsync)?.Elevar();
        (CambiarTengoEncontradaCommand as ComandoAsync)?.Elevar();
        (CambiarLeidoEncontradaCommand as ComandoAsync)?.Elevar();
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
