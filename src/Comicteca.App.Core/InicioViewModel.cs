using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>Una serie preparada para una pantalla, con sus tomos y comandos.</summary>
public sealed class SerieVista
{
    public SerieVista(SerieDto serie, IReadOnlyList<TomoVista>? tomos = null)
    {
        Id = serie.Id;
        Titulo = serie.Titulo;
        Editorial = serie.Editorial;
        Resumen = Formato.Texto(serie);
        Tomos = tomos ?? [];
    }

    public Guid Id { get; }

    public string Titulo { get; }

    public string Editorial { get; }

    public string Resumen { get; }

    public IReadOnlyList<TomoVista> Tomos { get; }

    public string Descripcion => $"{Titulo}, {Editorial}, {Resumen}";

    public ICommand AbrirDetalleCommand { get; internal set; } = null!;

    public ICommand BorrarCommand { get; internal set; } = null!;
}

/// <summary>Un tomo con la etiqueta y el comando de baja del detalle.</summary>
public sealed class TomoVista(TomoDto tomo, string serieTitulo)
{
    public Guid Id { get; } = tomo.Id;

    public int? Numero { get; } = tomo.Numero;

    public string? Edicion { get; } = tomo.Edicion;

    public string Etiqueta { get; } = Formato.EtiquetaTomo(tomo);

    public string SerieTitulo { get; } = serieTitulo;

    public string DescripcionBorrado => $"Borrar {Etiqueta} de {SerieTitulo}";

    public ICommand BorrarCommand { get; internal set; } = null!;
}

/// <summary>
/// Listado general: solo series, con búsqueda por texto, filtro por editorial
/// y páginas de 24. El detalle y las acciones viven en su propia pantalla.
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

    private PaginaDeSeriesDto _coleccion = PaginaDeSeriesDto.Vacia;
    private CancellationTokenSource? _cargaActual;
    private Task _ultimaCarga = Task.CompletedTask;
    private int _versionCarga;
    private bool _iniciado;
    private bool _cargando = true;
    private bool _actualizando;
    private bool _operando;
    private bool _guardandoSerie;
    private string? _error;
    private string? _errorAccion;
    private string? _errorSerie;
    private string? _aviso;
    private string? _avisoConexion;
    private string _filtro = string.Empty;
    private string _editorialFiltro = Listado.TodasLasEditoriales;
    private string _tituloSerie = string.Empty;
    private string _editorialSerie = string.Empty;
    private string _textoVacio = "No hay series todavía.";
    private string _resumen = "0 series · 0 tomos";
    private int _pagina = 1;
    private EstadoSalud? _estadoApi;
    private string _codigoBusqueda = string.Empty;
    private bool _buscandoCodigo;
    private string? _errorCodigo;
    private string? _codigoFaltante;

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

        CrearSerieCommand = new ComandoAsync(CrearSerieAsync, () => PuedeGuardarSerie);
        ReintentarCommand = new ComandoAsync(CargarAsync);
        PaginaAnteriorCommand = new ComandoAsync(() => CambiarPaginaAsync(-1), () => PuedeIrAnterior);
        PaginaSiguienteCommand = new ComandoAsync(() => CambiarPaginaAsync(1), () => PuedeIrSiguiente);
        BuscarCodigoCommand = new ComandoAsync(BuscarPorCodigoAsync, () => PuedeBuscarCodigo);
        EscanearCodigoCommand = new ComandoAsync(EscanearCodigoAsync, () => PuedeBuscarCodigo);
        CrearFichaBibliotecaCommand = new ComandoAsync(AbrirBibliotecaNuevaAsync, () => HayFaltaEnBiblioteca);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand CrearSerieCommand { get; }

    public ICommand ReintentarCommand { get; }

    public ICommand PaginaAnteriorCommand { get; }

    public ICommand PaginaSiguienteCommand { get; }

    public ICommand BuscarCodigoCommand { get; }

    public ICommand EscanearCodigoCommand { get; }

    public ICommand CrearFichaBibliotecaCommand { get; }

    public System.Collections.ObjectModel.ObservableCollection<SerieVista> SeriesVisibles { get; } = [];

    public List<string> Editoriales { get; private set; } = [Listado.TodasLasEditoriales];

    public bool HaySesion => Sesion.HaySesion;

    public bool SinSesion => Sesion.SinSesion;

    public string? NombreCuenta => Sesion.NombreCuenta;

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                OnPropertyChanged(nameof(MostrarLista));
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
                OnPropertyChanged(nameof(PuedeGuardarSerie));
                OnPropertyChanged(nameof(PuedeIrAnterior));
                OnPropertyChanged(nameof(PuedeIrSiguiente));
            }
        }
    }

    public bool GuardandoSerie
    {
        get => _guardandoSerie;
        private set
        {
            if (Set(ref _guardandoSerie, value))
            {
                OnPropertyChanged(nameof(PuedeGuardarSerie));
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

    public string? ErrorSerie
    {
        get => _errorSerie;
        private set
        {
            if (Set(ref _errorSerie, value))
            {
                OnPropertyChanged(nameof(HayErrorSerie));
            }
        }
    }

    public string? Aviso
    {
        get => _aviso;
        private set
        {
            if (Set(ref _aviso, value))
            {
                OnPropertyChanged(nameof(HayAviso));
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

    public string TituloSerie
    {
        get => _tituloSerie;
        set => Set(ref _tituloSerie, value);
    }

    public string EditorialSerie
    {
        get => _editorialSerie;
        set => Set(ref _editorialSerie, value);
    }

    public string CodigoBusqueda
    {
        get => _codigoBusqueda;
        set
        {
            if (Set(ref _codigoBusqueda, value ?? string.Empty))
            {
                ErrorCodigo = null;
                EstablecerCodigoFaltante(null);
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
                OnPropertyChanged(nameof(PuedeBuscarCodigo));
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
                OnPropertyChanged(nameof(HayFaltaEnBiblioteca));
                OnPropertyChanged(nameof(MensajeFaltaBiblioteca));
            }
        }
    }

    public bool HayErrorCodigo => !string.IsNullOrWhiteSpace(ErrorCodigo);

    public bool HayFaltaEnBiblioteca => !string.IsNullOrWhiteSpace(CodigoFaltante);

    public string MensajeFaltaBiblioteca =>
        string.IsNullOrWhiteSpace(CodigoFaltante) ? string.Empty : Biblioteca.FaltaEnBiblioteca(CodigoFaltante);

    public bool PuedeBuscarCodigo => HaySesion && !BuscandoCodigo;

    public string TextoEscanear => Biblioteca.Escanear;

    public string TextoCrearFicha => "Crear ficha en Biblioteca";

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

    public bool PuedeGuardarSerie => !GuardandoSerie && !Operando;

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool HayErrorAccion => !string.IsNullOrWhiteSpace(ErrorAccion);

    public bool HayErrorSerie => !string.IsNullOrWhiteSpace(ErrorSerie);

    public bool HayAviso => !string.IsNullOrWhiteSpace(Aviso);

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
        OnPropertyChanged(nameof(PuedeBuscarCodigo));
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

    public Task IniciarSesionAsync(CancellationToken ct = default) => Sesion.IniciarSesionAsync(ct);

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

    public async Task CrearSerieAsync(CancellationToken ct = default)
    {
        ErrorSerie = Validacion.ValidarSerie(TituloSerie, EditorialSerie);
        if (ErrorSerie is not null)
        {
            return;
        }

        GuardandoSerie = true;
        Aviso = null;
        ErrorAccion = null;
        var titulo = TituloSerie.Trim();

        try
        {
            await _api.CrearSerieAsync(titulo, EditorialSerie.Trim(), ct);
            Aviso = $"Serie «{titulo}» añadida.";
            TituloSerie = string.Empty;
            EditorialSerie = string.Empty;
            Cargando = true;
            var carga = CargarInternoAsync(ct);
            _ultimaCarga = carga;
            await carga;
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
            ErrorSerie = ex.Estado == 409
                ? ex.Message
                : $"No se pudo añadir la serie: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.AltaSerieFallida(_registro, ex.GetType().Name);
            ErrorSerie = $"No se pudo añadir la serie: {ex.Message}";
        }
        finally
        {
            Cargando = false;
            GuardandoSerie = false;
        }
    }

    public async Task AbrirDetalleAsync(SerieVista serie, CancellationToken ct = default)
    {
        if (Interaccion is not null)
        {
            await Interaccion.AbrirSerieAsync(serie.Id);
        }
    }

    /// <summary>
    /// Busca un código tecleado: primero en la colección; si no está, en la
    /// Biblioteca; si tampoco existe, ofrece crearlo como ficha nueva.
    /// </summary>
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

        if (BuscandoCodigo)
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
            EstablecerCodigoFaltante(null);
            ErrorCodigo = string.IsNullOrWhiteSpace(resultado.Error)
                ? "No se pudo leer el código. Escribe el código a mano."
                : resultado.Error;
            return;
        }

        CodigoBusqueda = resultado.Codigo!;
        await BuscarCodigoInternoAsync(resultado.Codigo, ct);
    }

    public async Task AbrirBibliotecaNuevaAsync(CancellationToken ct = default)
    {
        if (!HayFaltaEnBiblioteca || Interaccion is null)
        {
            return;
        }

        await Interaccion.AbrirBibliotecaAsync(codigo: CodigoFaltante, nueva: true);
    }

    private async Task BuscarCodigoInternoAsync(string? entrada, CancellationToken ct)
    {
        if (!HaySesion)
        {
            ErrorCodigo = "Inicia sesión para buscar por código.";
            return;
        }

        ErrorCodigo = null;
        EstablecerCodigoFaltante(null);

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
            var tomo = await _api.BuscarTomoPorCodigoAsync(codigo, ct);
            if (tomo is not null)
            {
                if (Interaccion is not null)
                {
                    await Interaccion.AbrirSerieAsync(tomo.Serie.Id);
                }

                return;
            }

            PaginaDeFichasBibliotecaDto pagina;
            try
            {
                pagina = await _api.ListarBibliotecaAsync(
                    new ConsultaDeFichasBiblioteca(Codigo: codigo, Pagina: 1),
                    ct);
            }
            catch (ErrorApiException ex) when (ex.Estado == 404)
            {
                EstablecerCodigoFaltante(codigo);
                return;
            }
            catch (ErrorApiException ex) when (ex.Estado == 400)
            {
                ErrorCodigo = ex.Message;
                return;
            }

            var ficha = pagina.Fichas.FirstOrDefault();
            if (ficha is null)
            {
                EstablecerCodigoFaltante(codigo);
                return;
            }

            if (Interaccion is not null)
            {
                await Interaccion.AbrirBibliotecaAsync(fichaId: ficha.Id);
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
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            ErrorCodigo = ex.Estado == 400 ? ex.Message : $"No se pudo buscar el código: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.BusquedaCodigoFallida(_registro, ex.GetType().Name);
            ErrorCodigo = $"No se pudo buscar el código: {ex.Message}";
        }
        finally
        {
            BuscandoCodigo = false;
        }
    }

    private void EstablecerCodigoFaltante(string? codigo)
    {
        CodigoFaltante = codigo;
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
        _coleccion = PaginaDeSeriesDto.Vacia;
        OnPropertyChanged(nameof(HayVacio));
        Pagina = 1;
        Actualizando = false;
        SeriesVisibles.Clear();
        Editoriales = [Listado.TodasLasEditoriales];
        OnPropertyChanged(nameof(Editoriales));
        Error = null;
        ErrorAccion = null;
        ErrorSerie = null;
        Aviso = null;
        ErrorCodigo = null;
        CodigoFaltante = null;
        BuscandoCodigo = false;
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
                var pagina = await _api.ListarAsync(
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
                Error = $"No se pudo cargar la colección: {ex.Message}";
            }
        }
        catch (Exception ex)
        {
            if (version == _versionCarga)
            {
                RegistroEventos.CargaFallida(_registro, ex.GetType().Name);
                Error = $"No se pudo cargar la colección: {ex.Message}";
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

    private bool Aplicar(PaginaDeSeriesDto pagina)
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
            // La editorial filtrada desapareció (por ejemplo, al borrar su
            // última serie): se limpia y se vuelve a pedir la primera página
            // sin filtro, como hace la web, en vez de dejar una lista vacía.
            _editorialFiltro = Listado.TodasLasEditoriales;
            OnPropertyChanged(nameof(EditorialFiltro));
            Pagina = 1;
            return true;
        }

        Pagina = pagina.Pagina;

        // Se sincroniza en sitio en vez de vaciar y volver a llenar: el
        // CollectionView conserva el encabezado (y el foco del buscador)
        // cuando cambia el filtro.
        var nuevas = pagina.Series.Select(CrearVista).ToList();
        var comunes = Math.Min(SeriesVisibles.Count, nuevas.Count);
        for (var i = 0; i < comunes; i++)
        {
            var actual = SeriesVisibles[i];
            var nueva = nuevas[i];
            if (actual.Id != nueva.Id || actual.Titulo != nueva.Titulo
                || actual.Editorial != nueva.Editorial || actual.Resumen != nueva.Resumen)
            {
                SeriesVisibles[i] = nueva;
            }
        }

        for (var i = SeriesVisibles.Count - 1; i >= nuevas.Count; i--)
        {
            SeriesVisibles.RemoveAt(i);
        }

        for (var i = comunes; i < nuevas.Count; i++)
        {
            SeriesVisibles.Add(nuevas[i]);
        }

        TextoVacio = string.IsNullOrWhiteSpace(Filtro)
            ? (string.IsNullOrWhiteSpace(Listado.EditorialParaConsulta(EditorialFiltro))
                ? "No hay series todavía."
                : $"Ninguna serie coincide con «{EditorialFiltro}».")
            : $"Ninguna serie coincide con «{Filtro}».";

        ActualizarResumen();
        OnPropertyChanged(nameof(TotalPaginas));
        OnPropertyChanged(nameof(Mostrando));
        OnPropertyChanged(nameof(PaginaTexto));
        OnPropertyChanged(nameof(HayPaginacion));
        OnPropertyChanged(nameof(PuedeIrAnterior));
        OnPropertyChanged(nameof(PuedeIrSiguiente));
        return false;
    }

    private SerieVista CrearVista(SerieDto serie)
    {
        // El listado no dibuja tomos: no se construyen sus vistas hasta el detalle.
        var vista = new SerieVista(serie);
        vista.AbrirDetalleCommand = new ComandoAsync(() => AbrirDetalleAsync(vista));
        return vista;
    }

    private void ActualizarResumen()
    {
        Resumen = $"{_coleccion.TotalSeries} series · {_coleccion.TotalTomos} tomos";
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
