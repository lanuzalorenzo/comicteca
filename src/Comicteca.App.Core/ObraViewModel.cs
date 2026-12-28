using System.ComponentModel;
using System.Net;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>Una ficha de la obra con sus estados «Tengo» y «Leído» de la cuenta.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1822:Mark members as static",
    Justification = "Propiedades enlazadas desde XAML.")]
public sealed class FichaObraVista : INotifyPropertyChanged
{
    private readonly ObraViewModel _vm;
    private bool _tengo;
    private bool _leido;

    public FichaObraVista(FichaConEstadoDto ficha, ObraViewModel vm)
    {
        _vm = vm;
        Id = ficha.Id;
        Etiqueta = MiColeccion.EtiquetaFicha(ficha);
        Codigo = MiColeccion.Codigo(ficha);
        _tengo = ficha.Tengo;
        _leido = ficha.Leido;

        CambiarTengoCommand = new ComandoAsync(CambiarTengoAsync, () => _vm.PuedeOperar);
        CambiarLeidoCommand = new ComandoAsync(CambiarLeidoAsync, () => _vm.PuedeOperar);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; }

    public string Etiqueta { get; }

    public string Codigo { get; }

    public bool Tengo
    {
        get => _tengo;
        private set
        {
            if (_tengo != value)
            {
                _tengo = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DescripcionTengo));
            }
        }
    }

    public bool Leido
    {
        get => _leido;
        private set
        {
            if (_leido != value)
            {
                _leido = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DescripcionLeido));
            }
        }
    }

    public string TextoTengo => MiColeccion.Tengo;

    public string TextoLeido => MiColeccion.Leido;

    public string DescripcionTengo => $"{MiColeccion.Tengo}: {Etiqueta}";

    public string DescripcionLeido => $"{MiColeccion.Leido}: {Etiqueta}";

    public ICommand CambiarTengoCommand { get; }

    public ICommand CambiarLeidoCommand { get; }

    internal void AplicarEstado(bool tengo, bool leido)
    {
        Tengo = tengo;
        Leido = leido;
    }

    internal void Elevar()
    {
        (CambiarTengoCommand as ComandoAsync)?.Elevar();
        (CambiarLeidoCommand as ComandoAsync)?.Elevar();
    }

    private Task CambiarTengoAsync() => _vm.CambiarEstadoAsync(this, !Tengo, Leido);

    private Task CambiarLeidoAsync() => _vm.CambiarEstadoAsync(this, Tengo, !Leido);

    private void OnPropertyChanged([CallerMemberName] string? propiedad = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
}

/// <summary>
/// Detalle de una obra y editorial: todas sus fichas del catálogo con los
/// estados de la cuenta. Cambiar «Tengo» o «Leído» nunca elimina la otra marca;
/// quitar las dos retira la ficha de «Mi colección».
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1822:Mark members as static",
    Justification = "Propiedades enlazadas desde XAML.")]
public sealed class ObraViewModel : INotifyPropertyChanged
{
    private readonly ClienteApi _api;
    private readonly ILogger<ObraViewModel> _registro;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private Guid _obraId;
    private string _editorial = string.Empty;
    private bool _iniciado;
    private bool _cargando = true;
    private bool _operando;
    private bool _noExiste;
    private string? _error;
    private string? _mensaje;
    private string? _errorAccion;
    private ObraMiColeccionDto? _actual;

    public ObraViewModel(
        ClienteApi api,
        SesionPagina sesion,
        ILogger<ObraViewModel>? registro = null)
    {
        _api = api;
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ObraViewModel>.Instance;

        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion) or nameof(SesionPagina.NombreCuenta))
            {
                OnPropertyChanged(nameof(SinSesion));
            }
        };

        ReintentarCommand = new ComandoAsync(CargarAsync);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand ReintentarCommand { get; }

    public Guid ObraId => _obraId;

    public string Editorial => _editorial;

    public System.Collections.ObjectModel.ObservableCollection<FichaObraVista> Fichas { get; } = [];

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

    public string Titulo => _actual?.Titulo ?? string.Empty;

    public string Resumen
    {
        get
        {
            if (_actual is null)
            {
                return string.Empty;
            }

            var linea = $"{_actual.Editorial} · {_actual.Coleccion} · {Fichas.Count} {(Fichas.Count == 1 ? "ficha" : "fichas")}";
            if (_actual.Fichas is [{ Numero: null, Edicion: { } edicion }] && !string.IsNullOrWhiteSpace(edicion))
            {
                linea += $" · {edicion}";
            }

            return linea;
        }
    }

    public int TotalTengo => Fichas.Count(ficha => ficha.Tengo);

    public int TotalLeido => Fichas.Count(ficha => ficha.Leido);

    public string RecuentoTengo => MiColeccion.EtiquetaTengo(TotalTengo);

    public string RecuentoLeido => MiColeccion.EtiquetaLeido(TotalLeido);

    public string RecuentoTotal => $"Total {Fichas.Count}";

    public bool HayObra => _actual is not null;

    public bool SinFichas => _actual is not null && Fichas.Count == 0;

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool HayMensaje => !string.IsNullOrWhiteSpace(Mensaje);

    public bool HayErrorAccion => !string.IsNullOrWhiteSpace(ErrorAccion);

    public bool MostrarDetalle => HayObra && !Cargando && !HayError;

    public bool HayNoExiste => NoExiste && !Cargando;

    public bool PuedeOperar => !Operando && !Cargando;

    public string TextoTengo => MiColeccion.Tengo;

    public string TextoLeido => MiColeccion.Leido;

    public string TextoNoExiste => MiColeccion.ObraNoExiste;

    public string TextoCargando => MiColeccion.CargandoObra;

    public string TextoVolver => MiColeccion.Volver;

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

    public async Task IniciarAsync(Guid obraId, string editorial, CancellationToken ct = default)
    {
        var editorialLimpia = editorial?.Trim() ?? string.Empty;
        if (_iniciado && _obraId == obraId && string.Equals(_editorial, editorialLimpia, StringComparison.Ordinal))
        {
            return;
        }

        _obraId = obraId;
        _editorial = editorialLimpia;
        _iniciado = true;
        Cargando = true;

        try
        {
            await Sesion.RestaurarAsync(ct);

            if (Sesion.HaySesion)
            {
                if (string.IsNullOrWhiteSpace(_editorial))
                {
                    _actual = null;
                    Fichas.Clear();
                    NoExiste = false;
                    Error = MiColeccion.FaltaEditorial;
                    NotificarActual();
                }
                else
                {
                    await CargarInternoAsync(ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaObraFallida(_registro, ex.GetType().Name);
            Error = MiColeccion.ErrorObra;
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

    public async Task CambiarEstadoAsync(
        FichaObraVista ficha,
        bool tengo,
        bool leido,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        if (Operando || _actual is null || !Sesion.HaySesion)
        {
            return;
        }

        Operando = true;
        Mensaje = null;
        ErrorAccion = null;

        try
        {
            var estado = await _api.GuardarEstadoCuentaAsync(ficha.Id, tengo, leido, ct);
            ficha.AplicarEstado(estado.Tengo, estado.Leido);
            _actual = _actual with
            {
                Fichas = [.. _actual.Fichas.Select(candidata =>
                    candidata.Id == ficha.Id
                        ? candidata with { Tengo = estado.Tengo, Leido = estado.Leido }
                        : candidata)],
            };
            NotificarRecuentos();
            Mensaje = MiColeccion.Guardado;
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
            ErrorAccion = MiColeccion.MensajeErrorEstado((HttpStatusCode)ex.Estado);
        }
        catch (Exception ex)
        {
            RegistroEventos.GuardarEstadoFallido(_registro, ex.GetType().Name);
            ErrorAccion = MiColeccion.ErrorEstado;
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
        Fichas.Clear();
        Mensaje = null;
        ErrorAccion = null;
        NoExiste = false;
        NotificarActual();

        // Cerrar sesión desde el detalle devuelve al listado: la pantalla ya no
        // tiene nada que enseñar y sus botones no pueden funcionar sin token.
        if (Interaccion is not null)
        {
            await Interaccion.VolverAsync();
        }
    }

    private async Task CargarInternoAsync(CancellationToken ct)
    {
        try
        {
            var obra = await _api.ObtenerObraMiColeccionAsync(_obraId, _editorial, ct);
            _actual = obra;
            NoExiste = obra is null;
            Error = null;
            if (obra is null)
            {
                Fichas.Clear();
            }
            else
            {
                Fichas.Clear();
                foreach (var ficha in obra.Fichas)
                {
                    Fichas.Add(new FichaObraVista(ficha, this));
                }
            }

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
            RegistroEventos.CargaObraFallida(_registro, ex.GetType().Name);
            Error = ex.Estado == 400 && !string.IsNullOrWhiteSpace(ex.Message)
                ? ex.Message
                : MiColeccion.ErrorObra;
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaObraFallida(_registro, ex.GetType().Name);
            Error = MiColeccion.ErrorObra;
        }
    }

    private void NotificarActual()
    {
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(Resumen));
        NotificarRecuentos();
        OnPropertyChanged(nameof(HayObra));
        OnPropertyChanged(nameof(SinFichas));
        OnPropertyChanged(nameof(MostrarDetalle));
        OnPropertyChanged(nameof(HayNoExiste));
        NotificarPermisos();
    }

    private void NotificarRecuentos()
    {
        OnPropertyChanged(nameof(TotalTengo));
        OnPropertyChanged(nameof(TotalLeido));
        OnPropertyChanged(nameof(RecuentoTengo));
        OnPropertyChanged(nameof(RecuentoLeido));
        OnPropertyChanged(nameof(RecuentoTotal));
    }

    private void NotificarPermisos()
    {
        OnPropertyChanged(nameof(PuedeOperar));
        foreach (var ficha in Fichas)
        {
            ficha.Elevar();
        }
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
