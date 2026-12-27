namespace Comicteca.App.Core;

/// <summary>
/// Lo que el ViewModel necesita de la pantalla: confirmar, pedir los datos de
/// un tomo, copiar el diagnóstico y avisar. En los tests se sustituye por un
/// doble, así que la lógica no depende de MAUI.
/// </summary>
public interface IInteraccion
{
    Task<bool> ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar);

    Task AbrirObraAsync(Guid obraId, string editorial);

    Task VolverAsync();

    Task CopiarAsync(string texto);

    Task AvisarAsync(string titulo, string mensaje);

    /// <summary>
    /// Abre la Biblioteca, opcionalmente en una ficha concreta, con un código
    /// filtrado o directamente en el formulario de alta con ese código.
    /// Tiene implementación por defecto para no romper pantallas que no navegan.
    /// </summary>
    Task AbrirBibliotecaAsync(Guid? fichaId = null, string? codigo = null, bool nueva = false) =>
        Task.CompletedTask;
}

/// <summary>Versión instalada, para la pantalla de diagnóstico.</summary>
public interface IVersionApp
{
    string Version { get; }
}

/// <summary>Comando asíncrono con CanExecute, sin depender de MAUI.</summary>
public sealed class ComandoAsync : System.Windows.Input.ICommand, IDisposable
{
    private readonly Func<CancellationToken, Task> _ejecutar;
    private readonly Func<bool>? _puede;
    private readonly Action<Exception>? _alFallo;
    private CancellationTokenSource _cancelacion = new();
    private bool _ejecutando;

    public ComandoAsync(
        Func<Task> ejecutar,
        Func<bool>? puede = null,
        Action<Exception>? alFallo = null)
        : this(_ => ejecutar(), puede, alFallo)
    {
    }

    public ComandoAsync(
        Func<CancellationToken, Task> ejecutar,
        Func<bool>? puede = null,
        Action<Exception>? alFallo = null)
    {
        _ejecutar = ejecutar;
        _puede = puede;
        _alFallo = alFallo;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_ejecutando && (_puede?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        try
        {
            await EjecutarAsync();
        }
        catch (Exception ex)
        {
            _alFallo?.Invoke(ex);
        }
    }

    /// <summary>Ruta awaitable para los tests y para quien no use el ICommand.</summary>
    public async Task EjecutarAsync()
    {
        if (!CanExecute(null))
        {
            return;
        }

        _ejecutando = true;
        Elevar();
        try
        {
            _cancelacion.Dispose();
            _cancelacion = new CancellationTokenSource();
            await _ejecutar(_cancelacion.Token);
        }
        finally
        {
            _ejecutando = false;
            Elevar();
        }
    }

    public void Elevar() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose() => _cancelacion.Dispose();
}
