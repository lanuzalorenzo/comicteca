using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Core;

/// <summary>
/// Estado de sesión que comparten la cabecera de todas las pantallas y el
/// ViewModel de cada página. La cabecera se enlaza a esta instancia.
/// </summary>
public sealed class SesionPagina : INotifyPropertyChanged
{
    private readonly ServicioSesion _sesion;
    private readonly ILogger<SesionPagina> _registro;

    private bool _haySesion;
    private bool _operando;
    private bool _menuAbierto;
    private string? _nombreCuenta;
    private string? _errorSesion;
    private string? _avisoSesion;

    public SesionPagina(ServicioSesion sesion, ILogger<SesionPagina>? registro = null)
    {
        _sesion = sesion;
        _registro = registro ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SesionPagina>.Instance;

        AlternarSesionCommand = new ComandoAsync(AlternarSesionAsync, () => !Operando);

        // La pantalla puede crearse después de restaurar la sesión (el
        // diagnóstico se abre desde el listado), así que arranca en sintonía
        // con lo que el servicio ya sabe.
        Actualizar();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Se ejecuta después de entrar o salir; la página recarga o limpia.</summary>
    public event Func<bool, Task>? SesionCambiada;

    public ICommand AlternarSesionCommand { get; }

    public bool HaySesion
    {
        get => _haySesion;
        private set
        {
            if (Set(ref _haySesion, value))
            {
                OnPropertyChanged(nameof(SinSesion));
                OnPropertyChanged(nameof(TextoBotonSesion));
                if (!value)
                {
                    MenuAbierto = false;
                }
            }
        }
    }

    public bool SinSesion => !HaySesion;

    /// <summary>Panel de cuenta superpuesto en Android; se cierra al salir.</summary>
    public bool MenuAbierto
    {
        get => _menuAbierto;
        private set => Set(ref _menuAbierto, value);
    }

    /// <summary>Caducidad del token en vigor; el diagnóstico la muestra.</summary>
    public DateTimeOffset? CaducidadToken => _sesion.CaducidadToken;

    public bool Operando
    {
        get => _operando;
        private set
        {
            if (Set(ref _operando, value))
            {
                OnPropertyChanged(nameof(PuedeAlternarSesion));
            }
        }
    }

    public string? NombreCuenta
    {
        get => _nombreCuenta;
        private set
        {
            if (Set(ref _nombreCuenta, value))
            {
                OnPropertyChanged(nameof(DescripcionCuenta));
            }
        }
    }

    /// <summary>Nombre accesible del botón de cuenta de la cabecera.</summary>
    public string DescripcionCuenta => string.IsNullOrWhiteSpace(NombreCuenta)
        ? "Cuenta"
        : $"Cuenta de {NombreCuenta}";

    public void AbrirMenu() => MenuAbierto = true;

    public void CerrarMenu() => MenuAbierto = false;

    public string? ErrorSesion
    {
        get => _errorSesion;
        private set
        {
            if (Set(ref _errorSesion, value))
            {
                OnPropertyChanged(nameof(HayErrorSesion));
            }
        }
    }

    public string? AvisoSesion
    {
        get => _avisoSesion;
        private set
        {
            if (Set(ref _avisoSesion, value))
            {
                OnPropertyChanged(nameof(HayAvisoSesion));
            }
        }
    }

    public bool HayErrorSesion => !string.IsNullOrWhiteSpace(ErrorSesion);

    public bool HayAvisoSesion => !string.IsNullOrWhiteSpace(AvisoSesion);

    public bool PuedeAlternarSesion => !Operando;

    public string TextoBotonSesion => HaySesion ? "Cerrar sesión" : "Iniciar sesión";

    public async Task RestaurarAsync(CancellationToken ct = default)
    {
        await _sesion.RestaurarAsync(ct);
        Actualizar();
    }

    public async Task AlternarSesionAsync(CancellationToken ct = default)
    {
        if (HaySesion)
        {
            await CerrarSesionAsync(ct);
        }
        else
        {
            await IniciarSesionAsync(ct);
        }
    }

    public async Task IniciarSesionAsync(CancellationToken ct = default)
    {
        Operando = true;
        ErrorSesion = null;
        AvisoSesion = null;

        try
        {
            await _sesion.IniciarSesionAsync(ct);
            Actualizar();
            await NotificarAsync();
        }
        catch (SesionCanceladaException)
        {
            AvisoSesion = "Inicio de sesión cancelado.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.InicioSesionPaginaFallido(_registro, ex.GetType().Name);
            ErrorSesion = $"No se pudo iniciar sesión: {ex.Message}";
        }
        finally
        {
            Operando = false;
        }
    }

    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        Operando = true;

        try
        {
            await _sesion.CerrarSesionAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RegistroEventos.CierreSesionFallido(_registro, ex.GetType().Name);
        }
        finally
        {
            Actualizar();
            await NotificarAsync();
            Operando = false;
        }
    }

    /// <summary>La API ha rechazado el token: se limpia sin diálogo y se avisa.</summary>
    public async Task CaducarAsync(CancellationToken ct = default)
    {
        try
        {
            await _sesion.CerrarSesionAsync(ct);
        }
        catch (Exception ex)
        {
            RegistroEventos.LimpiezaSesionFallida(_registro, ex.GetType().Name);
        }

        Actualizar();
        ErrorSesion = "La sesión ha caducado. Vuelve a iniciar sesión.";
        await NotificarAsync();
    }

    /// <summary>
    /// Avisa a todas las pantallas suscritas y espera a cada una: con una sola
    /// instancia compartida, quedarse con la última dejaba las demás a medias.
    /// </summary>
    private async Task NotificarAsync()
    {
        if (SesionCambiada is null)
        {
            return;
        }

        foreach (var manejador in SesionCambiada.GetInvocationList())
        {
            try
            {
                await ((Func<bool, Task>)manejador)(HaySesion);
            }
            catch (Exception ex)
            {
                // Una pantalla que falla al navegar no puede dejar la sesión
                // a medias para las demás.
                RegistroEventos.AvisoSesionFallido(_registro, ex.GetType().Name);
            }
        }
    }

    private void Actualizar()
    {
        NombreCuenta = _sesion.NombreCuenta;
        HaySesion = _sesion.HaySesion;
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
