using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>
/// Detalle de una serie: tomos, alta de tomo y bajas. Las acciones
/// destructivas piden confirmación y no viven en el listado.
/// </summary>
public sealed class SerieViewModel : INotifyPropertyChanged
{
    private readonly ClienteApi _api;
    private readonly ILogger<SerieViewModel> _registro;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private Guid _id;
    private bool _iniciado;
    private bool _cargando = true;
    private bool _operando;
    private bool _guardandoTomo;
    private bool _noExiste;
    private string? _error;
    private string? _mensaje;
    private string? _errorAccion;
    private string? _errorTomo;
    private string _numeroTomo = string.Empty;
    private string _edicionTomo = string.Empty;
    private SerieVista? _actual;

    public SerieViewModel(
        ClienteApi api,
        SesionPagina sesion,
        ILogger<SerieViewModel>? registro = null)
    {
        _api = api;
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SerieViewModel>.Instance;

        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion) or nameof(SesionPagina.NombreCuenta))
            {
                OnPropertyChanged(nameof(SinSesion));
            }
        };

        AgregarTomoCommand = new ComandoAsync(AgregarTomoAsync, () => PuedeGuardarTomo);
        BorrarSerieCommand = new ComandoAsync(BorrarSerieAsync, () => PuedeOperar);
        ReintentarCommand = new ComandoAsync(CargarAsync);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand AgregarTomoCommand { get; }

    public ICommand BorrarSerieCommand { get; }

    public ICommand ReintentarCommand { get; }

    public Guid Id => _id;

    public bool SinSesion => Sesion.SinSesion;

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                OnPropertyChanged(nameof(MostrarDetalle));
                OnPropertyChanged(nameof(HayNoExiste));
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
                OnPropertyChanged(nameof(PuedeOperar));
                OnPropertyChanged(nameof(PuedeGuardarTomo));
            }
        }
    }

    public bool GuardandoTomo
    {
        get => _guardandoTomo;
        private set
        {
            if (Set(ref _guardandoTomo, value))
            {
                OnPropertyChanged(nameof(PuedeGuardarTomo));
            }
        }
    }

    public bool NoExiste
    {
        get => _noExiste;
        private set
        {
            if (Set(ref _noExiste, value))
            {
                OnPropertyChanged(nameof(HayNoExiste));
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
                OnPropertyChanged(nameof(MostrarDetalle));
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

    public string? ErrorTomo
    {
        get => _errorTomo;
        private set
        {
            if (Set(ref _errorTomo, value))
            {
                OnPropertyChanged(nameof(HayErrorTomo));
            }
        }
    }

    public string NumeroTomo
    {
        get => _numeroTomo;
        set => Set(ref _numeroTomo, value);
    }

    public string EdicionTomo
    {
        get => _edicionTomo;
        set => Set(ref _edicionTomo, value);
    }

    public string Titulo => _actual?.Titulo ?? string.Empty;

    public string Editorial => _actual?.Editorial ?? string.Empty;

    public string Resumen => _actual?.Resumen ?? string.Empty;

    public IReadOnlyList<TomoVista> Tomos => _actual?.Tomos ?? [];

    public bool HaySerie => _actual is not null;

    public bool SinTomos => _actual is not null && _actual.Tomos.Count == 0;

    public TomoVista? TomoUnico =>
        Tomos is { Count: 1 } && Tomos[0].Numero is null ? Tomos[0] : null;

    public bool HayTomoUnico => TomoUnico is not null;

    public bool MostrarListaTomos => TomoUnico is null;

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool HayMensaje => !string.IsNullOrWhiteSpace(Mensaje);

    public bool HayErrorAccion => !string.IsNullOrWhiteSpace(ErrorAccion);

    public bool HayErrorTomo => !string.IsNullOrWhiteSpace(ErrorTomo);

    public bool MostrarDetalle => HaySerie && !Cargando && !HayError;

    public bool HayNoExiste => NoExiste && !Cargando;

    public bool PuedeOperar => !Operando && !Cargando;

    public bool PuedeGuardarTomo => !GuardandoTomo && !Operando;

    /// <summary>
    /// Se suscribe al estado de sesión mientras la pantalla se ve: el detalle es
    /// transitorio y no debe quedar retenido por la sesión compartida.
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

    public async Task IniciarAsync(Guid id, CancellationToken ct = default)
    {
        if (_iniciado && _id == id)
        {
            return;
        }

        _id = id;
        _iniciado = true;
        Cargando = true;

        try
        {
            await Sesion.RestaurarAsync(ct);

            if (Sesion.HaySesion)
            {
                await CargarInternoAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaFallida(_registro, ex.GetType().Name);
            Error = $"No se pudo cargar la serie: {ex.Message}";
        }
        finally
        {
            Cargando = false;
        }
    }

    public async Task CargarAsync(CancellationToken ct = default)
    {
        Cargando = true;
        try
        {
            await CargarInternoAsync(ct);
        }
        finally
        {
            Cargando = false;
        }
    }

    public async Task AgregarTomoAsync(CancellationToken ct = default)
    {
        ErrorTomo = Validacion.LeerNumero(NumeroTomo, out var numero);
        if (ErrorTomo is null)
        {
            ErrorTomo = Validacion.ValidarTomo(numero, EdicionTomo);
        }

        if (ErrorTomo is not null)
        {
            return;
        }

        GuardandoTomo = true;
        Mensaje = null;
        ErrorAccion = null;

        try
        {
            await _api.AgregarTomoAsync(_id, numero, EdicionTomo, ct);
            Mensaje = numero is null ? "Tomo único añadido." : $"Tomo {numero} añadido.";
            NumeroTomo = string.Empty;
            EdicionTomo = string.Empty;
            Cargando = true;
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
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            ErrorTomo = "La serie ya no existe. Vuelve a la colección.";
        }
        catch (ErrorApiException ex)
        {
            ErrorTomo = $"No se pudo añadir el tomo: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.AltaTomoFallida(_registro, ex.GetType().Name);
            ErrorTomo = $"No se pudo añadir el tomo: {ex.Message}";
        }
        finally
        {
            Cargando = false;
            GuardandoTomo = false;
        }
    }

    public async Task BorrarTomoAsync(TomoVista tomo, CancellationToken ct = default)
    {
        if (Interaccion is null)
        {
            return;
        }

        if (!await Interaccion.ConfirmarAsync(
                "Borrar tomo",
                $"¿Borrar {tomo.Etiqueta}?",
                "Sí, borrar",
                "Cancelar"))
        {
            return;
        }

        Operando = true;
        Mensaje = null;
        ErrorAccion = null;

        try
        {
            await _api.BorrarTomoAsync(_id, tomo.Id, ct);
            Mensaje = $"{tomo.Etiqueta} borrado.";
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
            ErrorAccion = "El tomo ya no existe. Se ha actualizado la serie.";
        }
        catch (ErrorApiException ex)
        {
            ErrorAccion = $"No se pudo borrar el tomo: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.BajaTomoFallida(_registro, ex.GetType().Name);
            ErrorAccion = $"No se pudo borrar el tomo: {ex.Message}";
        }
        finally
        {
            Operando = false;
        }

        if (Sesion.HaySesion)
        {
            await CargarAsync(ct);
        }
    }

    public async Task BorrarSerieAsync(CancellationToken ct = default)
    {
        if (Interaccion is null)
        {
            return;
        }

        if (!await Interaccion.ConfirmarAsync(
                "Borrar serie",
                "¿Borrar la serie y sus tomos?",
                "Sí, borrar",
                "Cancelar"))
        {
            return;
        }

        Operando = true;
        Mensaje = null;
        ErrorAccion = null;

        try
        {
            await _api.BorrarSerieAsync(_id, ct);
            await Interaccion.VolverAsync();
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
            ErrorAccion = "La serie ya no existe.";
        }
        catch (ErrorApiException ex)
        {
            ErrorAccion = $"No se pudo borrar la serie: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.BajaSerieFallida(_registro, ex.GetType().Name);
            ErrorAccion = $"No se pudo borrar la serie: {ex.Message}";
        }
        finally
        {
            Operando = false;
        }
    }

    private async Task AlCambiarSesionAsync(bool haySesion)
    {
        if (haySesion)
        {
            await CargarAsync();
            return;
        }

        _actual = null;
        Mensaje = null;
        ErrorAccion = null;
        NotificarActual();

        // Cerrar sesión desde el detalle devuelve al listado: la pantalla ya no
        // tiene nada que enseñar y sus botones no pueden funcionar sin token.
        if (Interaccion is not null)
        {
            await Interaccion.VolverAsync();
        }
    }

    private void OnPropertyChanged(string? propiedad) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));

    private async Task CargarInternoAsync(CancellationToken ct)
    {
        try
        {
            var series = await _api.ListarAsync(ct);
            var serie = series.FirstOrDefault(candidata => candidata.Id == _id);

            _actual = serie is null ? null : CrearVista(serie);
            NoExiste = serie is null;
            Error = null;
            NotificarActual();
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
            Error = $"No se pudo cargar la serie: {ex.Message}";
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaFallida(_registro, ex.GetType().Name);
            Error = $"No se pudo cargar la serie: {ex.Message}";
        }
    }

    private SerieVista CrearVista(SerieDto serie)
    {
        var tomos = new List<TomoVista>();
        foreach (var tomo in serie.Tomos)
        {
            var vistaTomo = new TomoVista(tomo, serie.Titulo);
            vistaTomo.BorrarCommand = new ComandoAsync(() => BorrarTomoAsync(vistaTomo));
            tomos.Add(vistaTomo);
        }

        var vista = new SerieVista(serie, tomos);
        vista.BorrarCommand = BorrarSerieCommand;
        return vista;
    }

    private void NotificarActual()
    {
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(Editorial));
        OnPropertyChanged(nameof(Resumen));
        OnPropertyChanged(nameof(Tomos));
        OnPropertyChanged(nameof(HaySerie));
        OnPropertyChanged(nameof(SinTomos));
        OnPropertyChanged(nameof(TomoUnico));
        OnPropertyChanged(nameof(HayTomoUnico));
        OnPropertyChanged(nameof(MostrarListaTomos));
        OnPropertyChanged(nameof(MostrarDetalle));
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
}
