namespace Comicteca.App.Core;

/// <summary>Token ya adquirido, con su caducidad y la cuenta que lo obtuvo.</summary>
public sealed record TokenAcceso(string Token, DateTimeOffset Expira, string? Cuenta);

/// <summary>
/// Lo que el cliente necesita de MSAL. El núcleo no referencia MAUI ni MSAL:
/// el adaptador de Android implementa esta interfaz y los tests usan un doble.
/// </summary>
public interface IAutenticacion
{
    Task<TokenAcceso> IniciarSesionAsync(CancellationToken ct = default);

    /// <summary>Renueva sin interfaz. Devuelve null cuando hace falta volver a entrar.</summary>
    Task<TokenAcceso?> RenovarAsync(CancellationToken ct = default);

    Task CerrarSesionAsync(CancellationToken ct = default);
}

/// <summary>Almacén cifrado de la credencial. En Android lo implementa SecureStorage.</summary>
public interface IAlmacenSeguro
{
    Task<string?> LeerAsync(string clave, CancellationToken ct = default);

    Task EscribirAsync(string clave, string valor, CancellationToken ct = default);

    void Borrar(string clave);
}

/// <summary>El usuario ha cerrado el navegador de la sesión sin completarla.</summary>
public sealed class SesionCanceladaException : Exception
{
    public SesionCanceladaException() : base("Inicio de sesión cancelado.") { }
}

/// <summary>
/// La API ha rechazado la credencial. No se reintenta: se pide volver a entrar.
/// </summary>
public sealed class SesionCaducadaException : Exception
{
    public SesionCaducadaException() : base("La sesión ha caducado.") { }
}

/// <summary>
/// Guarda la credencial en el almacén cifrado y la entrega como token Bearer.
/// En modo local guarda la clave de acceso de la instalación, que no caduca.
/// En modo Entra ID guarda el token de MSAL, lo renueva en silencio antes de
/// que caduque y lo borra junto con la caché de MSAL al cerrar sesión.
/// </summary>
public sealed class ServicioSesion : IDisposable
{
    public const string ClaveAcceso = "comicteca.clave";
    public const string ClaveToken = "comicteca.token";
    public const string ClaveCuenta = "comicteca.cuenta";
    public const string ClaveExpira = "comicteca.expira";
    public const string CuentaLocal = "propietario";

    private static readonly TimeSpan Margen = TimeSpan.FromMinutes(2);

    private static readonly string[] ClavesDeEntra =
    [
        ClaveToken,
        ClaveCuenta,
        ClaveExpira,
    ];

    private readonly IAutenticacion? _autenticacion;
    private readonly IAlmacenSeguro _almacen;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);

    private string? _clave;
    private string? _token;
    private DateTimeOffset? _expira;

    /// <summary>Modo local: la clave se pide en la aplicación y no caduca.</summary>
    public ServicioSesion(IAlmacenSeguro almacen)
    {
        _almacen = almacen;
        _reloj = TimeProvider.System;
    }

    /// <summary>Modo Entra ID: MSAL obtiene y renueva el token.</summary>
    public ServicioSesion(IAutenticacion autenticacion, IAlmacenSeguro almacen, TimeProvider? reloj = null)
    {
        _autenticacion = autenticacion;
        _almacen = almacen;
        _reloj = reloj ?? TimeProvider.System;
    }

    public bool EsEntraId => _autenticacion is not null;

    public string Modo => EsEntraId ? ConfiguracionApp.ModoEntraId : ConfiguracionApp.ModoLocal;

    public string? NombreCuenta { get; private set; }

    /// <summary>Caducidad del token de Entra ID, sin exponer el token.</summary>
    public DateTimeOffset? CaducidadToken => _expira;

    public bool HaySesion => EsEntraId
        ? !string.IsNullOrWhiteSpace(_token)
        : !string.IsNullOrWhiteSpace(_clave);

    /// <summary>Recupera la sesión guardada al arrancar la aplicación.</summary>
    public async Task RestaurarAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        await _candado.WaitAsync(ct);
        try
        {
            if (EsEntraId)
            {
                _clave = null;
                _token = Normalizar(await _almacen.LeerAsync(ClaveToken, ct));
                NombreCuenta = Normalizar(await _almacen.LeerAsync(ClaveCuenta, ct));

                var expira = await _almacen.LeerAsync(ClaveExpira, ct);
                _expira = DateTimeOffset.TryParse(
                    expira,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out var cuando)
                    ? cuando
                    : null;

                if (_token is null)
                {
                    _expira = null;
                    NombreCuenta = null;
                }
                else if (_expira is null)
                {
                    // Una caducidad ilegible obliga a renovar antes de usar el token.
                    _expira = DateTimeOffset.MinValue;
                }

                _almacen.Borrar(ClaveAcceso);
            }
            else
            {
                _token = null;
                _expira = null;
                _clave = Normalizar(await _almacen.LeerAsync(ClaveAcceso, ct));
                NombreCuenta = _clave is null ? null : CuentaLocal;
                BorrarClavesDeEntra();
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Guarda la clave local introducida por el usuario.</summary>
    public async Task IniciarSesionAsync(string clave, CancellationToken ct = default)
    {
        if (EsEntraId)
        {
            throw new InvalidOperationException("La sesión de Entra ID no usa clave local.");
        }

        var normalizada = Normalizar(clave)
            ?? throw new ArgumentException("La clave de acceso no puede estar vacía.", nameof(clave));
        ct.ThrowIfCancellationRequested();

        await _candado.WaitAsync(ct);
        try
        {
            await _almacen.EscribirAsync(ClaveAcceso, normalizada, ct);
            _clave = normalizada;
            _token = null;
            _expira = null;
            NombreCuenta = CuentaLocal;
            BorrarClavesDeEntra();
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Abre el navegador del sistema con MSAL y guarda el token.</summary>
    public async Task IniciarSesionAsync(CancellationToken ct = default)
    {
        if (_autenticacion is null)
        {
            throw new InvalidOperationException("La sesión local no usa MSAL.");
        }

        ct.ThrowIfCancellationRequested();
        var resultado = await _autenticacion.IniciarSesionAsync(ct);

        if (string.IsNullOrWhiteSpace(resultado.Token))
        {
            throw new InvalidOperationException("MSAL no devolvió un token de acceso.");
        }

        await _candado.WaitAsync(ct);
        try
        {
            await GuardarTokenAsync(resultado, ct);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Devuelve la credencial utilizable, o null si no hay sesión.</summary>
    public async Task<string?> ObtenerTokenAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct);
        try
        {
            if (!EsEntraId)
            {
                return _clave;
            }

            if (_token is not null && _expira is { } expira && expira - _reloj.GetUtcNow() > Margen)
            {
                return _token;
            }

            var renovado = await _autenticacion!.RenovarAsync(ct);
            if (renovado is null || string.IsNullOrWhiteSpace(renovado.Token))
            {
                LimpiarCredencial();
                return null;
            }

            await GuardarTokenAsync(renovado, ct);
            return renovado.Token;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Borra la credencial del almacén cifrado y cierra la sesión.</summary>
    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct);
        try
        {
            if (EsEntraId)
            {
                try
                {
                    await _autenticacion!.CerrarSesionAsync(ct);
                }
                finally
                {
                    LimpiarCredencial();
                }
            }
            else
            {
                _clave = null;
                _token = null;
                _expira = null;
                NombreCuenta = null;
                _almacen.Borrar(ClaveAcceso);
                BorrarClavesDeEntra();
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task GuardarTokenAsync(TokenAcceso resultado, CancellationToken ct)
    {
        _token = resultado.Token;
        _expira = resultado.Expira;

        if (!string.IsNullOrWhiteSpace(resultado.Cuenta))
        {
            NombreCuenta = resultado.Cuenta;
        }

        await _almacen.EscribirAsync(ClaveToken, resultado.Token, ct);
        await _almacen.EscribirAsync(ClaveExpira, resultado.Expira.ToString("O"), ct);

        if (!string.IsNullOrWhiteSpace(NombreCuenta))
        {
            await _almacen.EscribirAsync(ClaveCuenta, NombreCuenta, ct);
        }

        _almacen.Borrar(ClaveAcceso);
    }

    private void LimpiarCredencial()
    {
        _clave = null;
        _token = null;
        _expira = null;
        NombreCuenta = null;

        _almacen.Borrar(ClaveToken);
        _almacen.Borrar(ClaveCuenta);
        _almacen.Borrar(ClaveExpira);
        _almacen.Borrar(ClaveAcceso);
    }

    private void BorrarClavesDeEntra()
    {
        foreach (var clave in ClavesDeEntra)
        {
            _almacen.Borrar(clave);
        }
    }

    private static string? Normalizar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    public void Dispose() => _candado.Dispose();
}
