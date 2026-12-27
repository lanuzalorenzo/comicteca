namespace Comicteca.App.Core;

/// <summary>Almacén cifrado de la clave local. En Android lo implementa SecureStorage.</summary>
public interface IAlmacenSeguro
{
    Task<string?> LeerAsync(string clave, CancellationToken ct = default);

    Task EscribirAsync(string clave, string valor, CancellationToken ct = default);

    void Borrar(string clave);
}

/// <summary>
/// La API ha rechazado la clave local. No se reintenta: se pide introducirla
/// de nuevo.
/// </summary>
public sealed class SesionCaducadaException : Exception
{
    public SesionCaducadaException() : base("La clave local no es válida.") { }
}

/// <summary>
/// Guarda la clave de acceso local en el almacén cifrado y la entrega como
/// token Bearer. La instalación tiene una sola cuenta fija y la clave no
/// caduca: si la API la rechaza, se borra y se vuelve a pedir.
/// </summary>
public sealed class ServicioSesion : IDisposable
{
    public const string ClaveAcceso = "comicteca.clave";
    public const string CuentaLocal = "propietario";

    // Claves de sesiones anteriores: se limpian al arrancar y al cerrar.
    private static readonly string[] ClavesAntiguas =
    [
        "comicteca.token",
        "comicteca.cuenta",
        "comicteca.expira",
    ];

    private readonly IAlmacenSeguro _almacen;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private string? _clave;

    public ServicioSesion(IAlmacenSeguro almacen)
    {
        _almacen = almacen;
    }

    public string? NombreCuenta { get; private set; }

    public bool HaySesion => !string.IsNullOrWhiteSpace(_clave);

    /// <summary>Recupera la clave guardada al arrancar la aplicación.</summary>
    public async Task RestaurarAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        await _candado.WaitAsync(ct);
        try
        {
            _clave = Normalizar(await _almacen.LeerAsync(ClaveAcceso, ct));
            NombreCuenta = _clave is null ? null : CuentaLocal;
            BorrarClavesAntiguas();
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Guarda la clave local introducida por el usuario.</summary>
    public async Task IniciarSesionAsync(string clave, CancellationToken ct = default)
    {
        var normalizada = Normalizar(clave)
            ?? throw new ArgumentException("La clave de acceso no puede estar vacía.", nameof(clave));
        ct.ThrowIfCancellationRequested();

        await _candado.WaitAsync(ct);
        try
        {
            await _almacen.EscribirAsync(ClaveAcceso, normalizada, ct);
            _clave = normalizada;
            NombreCuenta = CuentaLocal;
            BorrarClavesAntiguas();
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Devuelve la clave local utilizable, o null si no hay sesión.</summary>
    public async Task<string?> ObtenerTokenAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct);
        try
        {
            return _clave;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Borra la clave del almacén cifrado y cierra la sesión.</summary>
    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct);
        try
        {
            _clave = null;
            NombreCuenta = null;
            _almacen.Borrar(ClaveAcceso);
            BorrarClavesAntiguas();
        }
        finally
        {
            _candado.Release();
        }
    }

    private void BorrarClavesAntiguas()
    {
        foreach (var antigua in ClavesAntiguas)
        {
            _almacen.Borrar(antigua);
        }
    }

    private static string? Normalizar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    public void Dispose() => _candado.Dispose();
}
