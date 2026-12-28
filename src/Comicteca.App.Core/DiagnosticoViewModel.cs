using System.Globalization;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>
/// Diagnóstico local: versión, API, salud, latencia, estado de la sesión y
/// conectividad con la API. El texto que se copia no lleva la credencial, la
/// cuenta ni datos de la colección.
/// </summary>
public sealed class DiagnosticoViewModel : INotifyPropertyChanged
{
    private readonly ConfiguracionApp _configuracion;
    private readonly ComprobadorDeSalud _salud;
    private readonly SesionPagina _sesion;
    private readonly IVersionApp _version;
    private readonly TimeProvider _reloj;
    private readonly ILogger<DiagnosticoViewModel> _registro;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private bool _cargando;
    private string _estadoApi = "Sin comprobar";
    private string _latencia = "—";
    private string _conectividad = "Sin comprobar";
    private string _comprobado = "—";

    public DiagnosticoViewModel(
        ConfiguracionApp configuracion,
        ComprobadorDeSalud salud,
        SesionPagina sesion,
        IVersionApp version,
        TimeProvider? reloj = null,
        ILogger<DiagnosticoViewModel>? registro = null)
    {
        _configuracion = configuracion;
        _salud = salud;
        _sesion = sesion;
        _version = version;
        _reloj = reloj ?? TimeProvider.System;
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<DiagnosticoViewModel>.Instance;
        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion)
                or nameof(SesionPagina.NombreCuenta)
                or nameof(SesionPagina.CaducidadToken))
            {
                OnPropertyChanged(nameof(EstadoSesion));
                OnPropertyChanged(nameof(CaducidadToken));
                OnPropertyChanged(nameof(TextoDiagnostico));
            }
        };

        CopiarCommand = new ComandoAsync(CopiarAsync);
        ComprobarCommand = new ComandoAsync(CargarAsync, () => !Cargando);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IInteraccion? Interaccion { get; set; }

    public SesionPagina Sesion { get; }

    public ICommand CopiarCommand { get; }

    public ICommand ComprobarCommand { get; }

    public string Version => $"Comicteca {_version.Version}";

    public string ApiBase => _configuracion.ApiBaseUrl;

    public string EstadoApi
    {
        get => _estadoApi;
        private set
        {
            if (Set(ref _estadoApi, value))
            {
                OnPropertyChanged(nameof(EstadoSano));
                OnPropertyChanged(nameof(EstadoConProblemas));
                OnPropertyChanged(nameof(EstadoSinComprobar));
            }
        }
    }

    public bool EstadoSano => EstadoApi == "Sana";

    public bool EstadoConProblemas => EstadoApi == "Con problemas";

    public bool EstadoSinComprobar => EstadoApi == "Sin comprobar";

    public string Latencia
    {
        get => _latencia;
        private set => Set(ref _latencia, value);
    }

    public string Conectividad
    {
        get => _conectividad;
        private set => Set(ref _conectividad, value);
    }

    public string Comprobado
    {
        get => _comprobado;
        private set => Set(ref _comprobado, value);
    }

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                OnPropertyChanged(nameof(PuedeComprobar));
            }
        }
    }

    public bool PuedeComprobar => !Cargando;

    /// <summary>Caducidad del token de Entra ID; null en el modo local.</summary>
    public DateTimeOffset? CaducidadToken => _sesion.CaducidadToken;

    public string EstadoSesion => !_sesion.HaySesion
        ? "Sin sesión"
        : _sesion.EsEntraId
            ? _sesion.CaducidadToken is { } caduca
                ? $"Token de Entra ID (caduca {caduca.ToLocalTime():yyyy-MM-dd HH:mm})"
                : "Token de Entra ID"
            : "Clave local guardada";

    /// <summary>Texto listo para copiar; se recalcula cada vez que se pide.</summary>
    public string TextoDiagnostico =>
        string.Join(
            Environment.NewLine,
            Version,
            $"API: {ApiBase}",
            $"Estado: {EstadoApi}",
            $"Latencia: {Latencia}",
            $"Conectividad: {Conectividad}",
            $"Sesión: {EstadoSesion}",
            $"Comprobado: {Comprobado}");

    /// <summary>
    /// La fila de sesión depende del estado compartido: mientras el
    /// diagnóstico se ve, se refresca cuando la cabecera entra o sale.
    /// </summary>
    public void Activar()
    {
        if (_suscritoASesion)
        {
            return;
        }

        _suscritoASesion = true;
        Sesion.PropertyChanged += _alCambiarPropiedadSesion;
        OnPropertyChanged(nameof(EstadoSesion));
        OnPropertyChanged(nameof(TextoDiagnostico));
    }

    /// <summary>Deja de escuchar la sesión: la pantalla ya no se ve.</summary>
    public void Desactivar()
    {
        if (!_suscritoASesion)
        {
            return;
        }

        _suscritoASesion = false;
        Sesion.PropertyChanged -= _alCambiarPropiedadSesion;
    }

    public async Task CargarAsync(CancellationToken ct = default)
    {
        Cargando = true;

        try
        {
            var estado = await _salud.ComprobarAsync(ct);
            EstadoApi = estado.Sana ? "Sana" : "Con problemas";
            Latencia = $"{estado.Latencia.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)} ms";
            Conectividad = estado.Sana ? "La API responde" : estado.Detalle;
            Comprobado = _reloj.GetLocalNow().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(TextoDiagnostico));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.SaludFallida(_registro, ex.GetType().Name);
            EstadoApi = "Sin comprobar";
            Conectividad = "No se pudo comprobar la API.";
            OnPropertyChanged(nameof(TextoDiagnostico));
        }
        finally
        {
            Cargando = false;
        }
    }

    public async Task CopiarAsync(CancellationToken ct = default)
    {
        if (Interaccion is null)
        {
            return;
        }

        await Interaccion.CopiarAsync(TextoDiagnostico);
        await Interaccion.AvisarAsync("Diagnóstico", "Diagnóstico copiado. No contiene credenciales ni datos de la colección.");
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
