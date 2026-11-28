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

/// <summary>Almacén cifrado del token. En Android lo implementa SecureStorage.</summary>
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
/// La API ha rechazado el token. No se reintenta: se pide volver a entrar.
/// </summary>
public sealed class SesionCaducadaException : Exception
{
    public SesionCaducadaException() : base("La sesión ha caducado.") { }
}

/// <summary>
/// Guarda el token en el almacén cifrado y lo renueva en silencio antes de que
/// caduque. La caché de MSAL no es la única copia: el requisito es que el token
/// viva en SecureStorage y que el cierre de sesión lo borre de los dos sitios.
/// </summary>
public sealed class ServicioSesion : IDisposable
{
    public const string ClaveToken = "comicteca.token";
    public const string ClaveCuenta = "comicteca.cuenta";
    public const string ClaveExpira = "comicteca.expira";

    private static readonly TimeSpan Margen = TimeSpan.FromMinutes(2);

    private readonly IAutenticacion _autenticacion;
    private readonly IAlmacenSeguro _almacen;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);

    private string? _token;
    private DateTimeOffset? _expira;

    public ServicioSesion(IAutenticacion autenticacion, IAlmacenSeguro almacen, TimeProvider? reloj = null)
    {
        _autenticacion = autenticacion;
        _almacen = almacen;
        _reloj = reloj ?? TimeProvider.System;
    }

    public string? NombreCuenta { get; private set; }

    /// <summary>Caducidad del token, sin exponer el token. La usa el diagnóstico.</summary>
    public DateTimeOffset? CaducidadToken => _expira;

    public bool HaySesion => !string.IsNullOrWhiteSpace(NombreCuenta);

    /// <summary>Recupera la sesión guardada al arrancar la aplicación.</summary>
    public async Task RestaurarAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        _token = await _almacen.LeerAsync(ClaveToken, ct);
        NombreCuenta = await _almacen.LeerAsync(ClaveCuenta, ct);

        var expira = await _almacen.LeerAsync(ClaveExpira, ct);
        _expira = DateTimeOffset.TryParse(
            expira,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out var cuando)
            ? cuando
            : null;

        if (string.IsNullOrWhiteSpace(_token))
        {
            _expira = null;
        }
    }

    /// <summary>Abre el navegador del sistema y guarda el token que devuelve.</summary>
    public async Task IniciarSesionAsync(CancellationToken ct = default)
    {
        var resultado = await _autenticacion.IniciarSesionAsync(ct);
        await GuardarAsync(resultado, ct);
    }

    /// <summary>
    /// Devuelve un token utilizable, renovándolo en silencio si hace falta.
    /// Null significa que hay que volver a iniciar sesión.
    /// </summary>
    public async Task<string?> ObtenerTokenAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct);
        try
        {
            if (_token is not null && _expira is { } expira && expira - Margen > _reloj.GetUtcNow())
            {
                return _token;
            }

            var renovado = await _autenticacion.RenovarAsync(ct);
            if (renovado is null)
            {
                await LimpiarAsync();
                return null;
            }

            await GuardarAsync(renovado, ct);
            return renovado.Token;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Cierra la sesión en MSAL y borra el token del almacén cifrado.</summary>
    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        try
        {
            await _autenticacion.CerrarSesionAsync(ct);
        }
        finally
        {
            await LimpiarAsync();
        }
    }

    private async Task GuardarAsync(TokenAcceso resultado, CancellationToken ct)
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
    }

    private Task LimpiarAsync()
    {
        _token = null;
        _expira = null;
        NombreCuenta = null;

        _almacen.Borrar(ClaveToken);
        _almacen.Borrar(ClaveCuenta);
        _almacen.Borrar(ClaveExpira);

        return Task.CompletedTask;
    }

    public void Dispose() => _candado.Dispose();
}
