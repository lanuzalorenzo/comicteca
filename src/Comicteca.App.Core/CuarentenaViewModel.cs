using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>Fila de cuarentena preparada para la pantalla, sin acciones.</summary>
public sealed class FilaCuarentenaVista(FilaCuarentenaDto fila)
{
    public Guid Id { get; } = fila.Id;

    public string Marca { get; } = Cuarentena.Marca(fila);

    public string Titulo { get; } = fila.Serie;

    public string Detalle { get; } = Cuarentena.Detalle(fila);

    public string Codigo { get; } = Cuarentena.Codigo(fila);

    public bool HayCodigo => Codigo.Length > 0;
}

/// <summary>
/// Cuarentena de solo lectura: muestra las filas «sin conciliar» separadas de
/// la colección y de la Biblioteca, sin editar, borrar, crear ni enlazar.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1822:Mark members as static",
    Justification = "Las propiedades de enlace de la vista se leen desde la instancia del ViewModel.")]
public sealed class CuarentenaViewModel : INotifyPropertyChanged
{
    private readonly ClienteApi _api;
    private readonly ILogger<CuarentenaViewModel> _registro;
    private readonly PropertyChangedEventHandler _alCambiarPropiedadSesion;
    private bool _suscritoASesion;

    private bool _iniciado;
    private bool _cargando = true;
    private string? _error;

    public CuarentenaViewModel(
        ClienteApi api,
        SesionPagina sesion,
        ILogger<CuarentenaViewModel>? registro = null)
    {
        _api = api;
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<CuarentenaViewModel>.Instance;

        Sesion = sesion;
        _alCambiarPropiedadSesion = (_, evento) =>
        {
            if (evento.PropertyName is nameof(SesionPagina.HaySesion) or nameof(SesionPagina.NombreCuenta))
            {
                NotificarSesion();
            }
        };

        ReintentarCommand = new ComandoAsync(CargarAsync);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SesionPagina Sesion { get; }

    public ICommand ReintentarCommand { get; }

    public ObservableCollection<FilaCuarentenaVista> Filas { get; } = [];

    public bool HaySesion => Sesion.HaySesion;

    public bool SinSesion => Sesion.SinSesion;

    public bool Cargando
    {
        get => _cargando;
        private set
        {
            if (Set(ref _cargando, value))
            {
                OnPropertyChanged(nameof(MostrarLista));
                OnPropertyChanged(nameof(MostrarVacio));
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
                OnPropertyChanged(nameof(MostrarVacio));
            }
        }
    }

    public bool HayError => !string.IsNullOrWhiteSpace(Error);

    public bool MostrarLista => HaySesion && !Cargando && !HayError;

    public bool HayFilas => Filas.Count > 0;

    public bool MostrarVacio => MostrarLista && !HayFilas;

    public string Resumen => Cuarentena.Resumen(Filas.Count);

    public string Titulo => Cuarentena.Titulo;

    public string Subtitulo => Cuarentena.Subtitulo;

    public string Ayuda => Cuarentena.Ayuda;

    public string TextoCargando => Cuarentena.Cargando;

    public string TextoSinSesion => Cuarentena.SinSesion;

    public string TextoError => Cuarentena.Error;

    public string TextoReintentar => Cuarentena.Reintentar;

    public string TextoVacio => Cuarentena.TextoVacio;

    public string TextoVolver => Cuarentena.VolverColeccion;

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
                Limpiar();
            }

            return;
        }

        _iniciado = true;
        Cargando = true;

        try
        {
            await Sesion.RestaurarAsync(ct);
            if (HaySesion)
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
            RegistroEventos.CargaCuarentenaFallida(_registro, ex.GetType().Name);
            Error = Cuarentena.Error;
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

    private async Task AlCambiarSesionAsync(bool haySesion)
    {
        if (!haySesion)
        {
            Limpiar();
            return;
        }

        Cargando = true;
        try
        {
            await CargarInternoAsync(CancellationToken.None);
        }
        finally
        {
            Cargando = false;
        }
    }

    private async Task CargarInternoAsync(CancellationToken ct)
    {
        try
        {
            var filas = await _api.ListarCuarentenaAsync(ct);
            Filas.Clear();
            foreach (var fila in filas)
            {
                Filas.Add(new FilaCuarentenaVista(fila));
            }

            Error = null;
            OnPropertyChanged(nameof(HayFilas));
            OnPropertyChanged(nameof(Resumen));
            OnPropertyChanged(nameof(MostrarVacio));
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
            RegistroEventos.CargaCuarentenaFallida(_registro, ex.GetType().Name);
            Error = Cuarentena.Error;
        }
        catch (Exception ex)
        {
            RegistroEventos.CargaCuarentenaFallida(_registro, ex.GetType().Name);
            Error = Cuarentena.Error;
        }
    }

    private void Limpiar()
    {
        Filas.Clear();
        Error = null;
        OnPropertyChanged(nameof(HayFilas));
        OnPropertyChanged(nameof(Resumen));
        OnPropertyChanged(nameof(MostrarVacio));
    }

    private void NotificarSesion()
    {
        OnPropertyChanged(nameof(HaySesion));
        OnPropertyChanged(nameof(SinSesion));
        OnPropertyChanged(nameof(MostrarLista));
        OnPropertyChanged(nameof(MostrarVacio));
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
