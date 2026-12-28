using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.JSInterop;

namespace Comicteca.Web;

/// <summary>
/// Operaciones de sesión comunes a los dos modos de autenticación de la web:
/// clave local por defecto o Entra ID mediante MSAL.
/// </summary>
public interface ISesionWeb
{
    /// <summary>Indica si la sesión es la clave local de la instalación.</summary>
    bool EsLocal { get; }

    /// <summary>Lleva a la pantalla de acceso del modo activo.</summary>
    void IrAIniciarSesion();

    /// <summary>Cierra la sesión y deja la aplicación sin credencial.</summary>
    Task CerrarSesionAsync();

    /// <summary>Etiqueta y estado de la credencial para el diagnóstico.</summary>
    Task<(string Etiqueta, string Valor)> DescribirCredencialAsync();

    /// <summary>Guarda la clave local; solo existe en el modo local.</summary>
    Task GuardarClaveLocalAsync(string clave);
}

/// <summary>
/// Autenticación de la web por configuración. Sin <c>Autenticacion:Modo</c> se
/// usa la clave local de la instalación; con <c>EntraId</c> se registra MSAL
/// como cliente público. No hay forma de desactivar la autenticación: si falta
/// la configuración del modo elegido, la web no monta la aplicación.
/// </summary>
public static class Autenticacion
{
    public const string ClaveModo = "Autenticacion:Modo";
    public const string ModoLocal = "Local";
    public const string ModoEntraId = "EntraId";

    /// <summary>Cuenta fija de la instalación local, igual que en la API.</summary>
    public const string CuentaLocal = "propietario";

    /// <summary>Clave de localStorage donde se guarda la clave de acceso.</summary>
    public const string ClaveAlmacen = "comicteca.clave";

    /// <summary>Ruta de la pantalla que pide la clave de acceso.</summary>
    public const string RutaAcceso = "acceso";

    /// <summary>Ruta que atiende la vuelta del inicio y del cierre de sesión.</summary>
    public const string RutaSesion = "authentication";

    /// <summary>Claves sin las que la web no puede montar la sesión de Entra ID.</summary>
    public static readonly string[] ClavesDeSesion =
    [
        "Autenticacion:Authority",
        "Autenticacion:ClientId",
        "Autenticacion:ApiScope",
    ];

    /// <summary>Modo activo, validado; sin valor equivale a local.</summary>
    public static string Modo(IConfiguration configuracion)
    {
        var valor = configuracion[ClaveModo]?.Trim();
        if (string.IsNullOrEmpty(valor) || string.Equals(valor, ModoLocal, StringComparison.OrdinalIgnoreCase))
        {
            return ModoLocal;
        }

        if (string.Equals(valor, ModoEntraId, StringComparison.OrdinalIgnoreCase))
        {
            return ModoEntraId;
        }

        throw new InvalidOperationException(
            $"Modo de autenticación desconocido: «{valor}». Usa «{ModoLocal}» o «{ModoEntraId}».");
    }

    /// <summary>
    /// Devuelve las claves de sesión que faltan o están en blanco. La pantalla
    /// de arranque y el registro de MSAL usan esta misma comprobación.
    /// </summary>
    public static IReadOnlyList<string> ClavesQueFaltan(IConfiguration configuracion)
    {
        List<string> faltan = [];

        foreach (var clave in ClavesDeSesion)
        {
            if (string.IsNullOrWhiteSpace(configuracion[clave]))
            {
                faltan.Add(clave);
            }
        }

        return faltan;
    }

    /// <summary>Claves de sesión que impiden montar la aplicación.</summary>
    public sealed record ConfiguracionAusente(IReadOnlyList<string> Claves);

    /// <summary>Registra el modo de autenticación configurado.</summary>
    public static void AgregarAutenticacion(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        if (Modo(configuracion) == ModoEntraId)
        {
            servicios.AgregarSesionDeEntra(configuracion);
        }
        else
        {
            servicios.AgregarSesionLocal();
        }
    }

    /// <summary>Registra el estado de sesión local y el portador del token.</summary>
    public static void AgregarSesionLocal(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddAuthorizationCore();
        servicios.AddScoped<ProveedorDeEstadoLocal>();
        servicios.AddScoped<AuthenticationStateProvider>(
            proveedor => proveedor.GetRequiredService<ProveedorDeEstadoLocal>());
        servicios.AddScoped<ISesionWeb, SesionLocal>();
        servicios.AddScoped<PortadorDeTokenLocal>();
        servicios.AddScoped<DelegatingHandler>(
            serviciosProveedor => serviciosProveedor.GetRequiredService<PortadorDeTokenLocal>());
    }

    /// <summary>
    /// Registra MSAL y el portador del token. Lanza si falta algún valor: en
    /// el navegador no hay variables de entorno que rellenar y una pantalla sin
    /// sesión sería una pantalla sin datos.
    /// </summary>
    public static void AgregarSesionDeEntra(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var faltan = ClavesQueFaltan(configuracion);

        if (faltan.Count > 0)
        {
            throw new InvalidOperationException(
                $"Faltan {string.Join(", ", faltan)}. Sin ellas la web no monta la sesión: " +
                "no hay forma de desactivar la autenticación.");
        }

        var authority = configuracion["Autenticacion:Authority"]!.Trim();
        var cliente = configuracion["Autenticacion:ClientId"]!.Trim();
        var ambito = configuracion["Autenticacion:ApiScope"]!.Trim();

        if (!Uri.TryCreate(authority, UriKind.Absolute, out var emisor)
            || !string.Equals(emisor.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Autenticacion:Authority debe ser una URL HTTPS absoluta, y «{authority}» no lo es.");
        }

        // MSAL valida el emisor contra el descubrimiento de la instancia de
        // Microsoft. Un emisor propio se declara aquí; con el tenant real la
        // lista va vacía y la validación no se relaja. Se comprueba antes de
        // registrar MSAL para que un emisor ajeno falle en el arranque y no a
        // mitad del primer render.
        var conocidas = configuracion
            .GetSection("Autenticacion:AuthoritiesConocidas")
            .Get<string[]>() ?? [];
        var autoridadesConocidas = new List<string>(conocidas.Length);
        foreach (var conocida in conocidas)
        {
            // Solo direcciones locales: la lista existe para la prueba de
            // interfaz y no puede aceptar un emisor público.
            if (!Uri.TryCreate(conocida, UriKind.Absolute, out var emisorLocal) || !emisorLocal.IsLoopback)
            {
                throw new InvalidOperationException(
                    $"Autenticacion:AuthoritiesConocidas solo admite emisores locales, y «{conocida}» " +
                    "no lo es. Es una facilidad de la prueba de interfaz, no una forma de aceptar " +
                    "un emisor ajeno.");
            }

            // MSAL compara las autoridades conocidas con el host y el puerto
            // del entorno del token (sin esquema). Pasar la URL completa deja
            // el emisor local fuera de esa comparación y, al recargar, MSAL
            // encuentra la cuenta pero descarta su credencial: la sesión
            // parecería cerrada aunque siga en sessionStorage.
            autoridadesConocidas.Add(emisorLocal.Authority);
        }

        servicios.AddMsalAuthentication(opciones =>
        {
            opciones.ProviderOptions.Authentication.Authority = authority;
            opciones.ProviderOptions.Authentication.ClientId = cliente;
            opciones.ProviderOptions.DefaultAccessTokenScopes.Add(ambito);
            opciones.ProviderOptions.LoginMode = "redirect";

            if (autoridadesConocidas.Count > 0)
            {
                opciones.ProviderOptions.Authentication.KnownAuthorities = [.. autoridadesConocidas];
            }
        });
        servicios.AddAuthorizationCore();
        servicios.AddScoped<ISesionWeb, SesionEntra>();
        servicios.AddScoped<PortadorDeToken>();
        servicios.AddScoped<DelegatingHandler>(
            serviciosProveedor => serviciosProveedor.GetRequiredService<PortadorDeToken>());
    }
}

/// <summary>Implementación local de las operaciones de sesión de la web.</summary>
public sealed class SesionLocal(
    ProveedorDeEstadoLocal estado,
    NavigationManager navegacion) : ISesionWeb
{
    public bool EsLocal => true;

    public void IrAIniciarSesion() => navegacion.NavigateTo(Autenticacion.RutaAcceso);

    public async Task CerrarSesionAsync()
    {
        await estado.CerrarSesionAsync();
        navegacion.NavigateTo("/", replace: true);
    }

    public async Task<(string Etiqueta, string Valor)> DescribirCredencialAsync()
    {
        var clave = await estado.ObtenerClaveAsync();
        return (
            "Clave local",
            clave is { Length: > 0 }
                ? "guardada en este navegador (sin caducidad)"
                : "sin clave local");
    }

    public Task GuardarClaveLocalAsync(string clave) => estado.IniciarSesionAsync(clave);
}

/// <summary>Implementación de Entra ID de las operaciones de sesión de la web.</summary>
public sealed class SesionEntra(
    NavigationManager navegacion,
    IAccessTokenProvider tokens) : ISesionWeb
{
    public bool EsLocal => false;

    public void IrAIniciarSesion() =>
        navegacion.NavigateToLogin($"{Autenticacion.RutaSesion}/login");

    public Task CerrarSesionAsync()
    {
        navegacion.NavigateToLogout($"{Autenticacion.RutaSesion}/logout");
        return Task.CompletedTask;
    }

    public async Task<(string Etiqueta, string Valor)> DescribirCredencialAsync()
    {
        var resultado = await tokens.RequestAccessToken();
        return (
            "Token",
            resultado.TryGetToken(out var token)
                ? $"caduca el {token.Expires.ToLocalTime():yyyy-MM-dd HH:mm} " +
                  $"(en {Math.Max(0, (token.Expires - DateTimeOffset.UtcNow).TotalMinutes):0} min)"
                : "sin token disponible");
    }

    public Task GuardarClaveLocalAsync(string clave) =>
        throw new InvalidOperationException("La sesión de Entra ID no usa clave local.");
}

/// <summary>
/// Estado de sesión respaldado por la clave guardada en localStorage. La
/// identidad es la cuenta fija local cuando hay clave y anónima cuando no.
/// </summary>
public sealed class ProveedorDeEstadoLocal : AuthenticationStateProvider
{
    private readonly IJSRuntime _js;
    private Task? _lectura;
    private string? _clave;
    private bool _leida;

    public ProveedorDeEstadoLocal(IJSRuntime js)
    {
        _js = js;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await LeerAsync();
        return Estado(_clave);
    }

    /// <summary>Devuelve la clave guardada, o null si no hay sesión.</summary>
    public async Task<string?> ObtenerClaveAsync()
    {
        await LeerAsync();
        return _clave;
    }

    /// <summary>Guarda la clave y notifica el cambio de estado a la interfaz.</summary>
    public async Task IniciarSesionAsync(string clave)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);

        _clave = clave;
        _leida = true;
        await _js.InvokeVoidAsync("localStorage.setItem", Autenticacion.ClaveAlmacen, clave);
        NotifyAuthenticationStateChanged(Task.FromResult(Estado(clave)));
    }

    /// <summary>Borra la clave guardada y notifica el cierre de sesión.</summary>
    public async Task CerrarSesionAsync()
    {
        _clave = null;
        _leida = true;
        await _js.InvokeVoidAsync("localStorage.removeItem", Autenticacion.ClaveAlmacen);
        NotifyAuthenticationStateChanged(Task.FromResult(Estado(null)));
    }

    private Task LeerAsync()
    {
        if (_leida)
        {
            return Task.CompletedTask;
        }

        return _lectura ??= LeerClaveAsync();
    }

    private async Task LeerClaveAsync()
    {
        try
        {
            var valor = await _js.InvokeAsync<string?>("localStorage.getItem", Autenticacion.ClaveAlmacen);
            _clave = string.IsNullOrWhiteSpace(valor) ? null : valor;
        }
        catch (JSException)
        {
            // Sin almacenamiento disponible se comporta como una sesión vacía.
            _clave = null;
        }

        _leida = true;
    }

    private static AuthenticationState Estado(string? clave)
    {
        var identidad = string.IsNullOrWhiteSpace(clave)
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, Autenticacion.CuentaLocal)],
                "TokenLocal");

        return new AuthenticationState(new ClaimsPrincipal(identidad));
    }
}

/// <summary>
/// Pone la clave local como Bearer en cada llamada a la API. Si la petición ya
/// trae Authorization (la pantalla de acceso comprueba la clave candidata) se
/// respeta. Sin clave no se envía la petición.
/// </summary>
public sealed class PortadorDeTokenLocal(ProveedorDeEstadoLocal estado) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is null)
        {
            var clave = await estado.ObtenerClaveAsync();
            if (string.IsNullOrWhiteSpace(clave))
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    RequestMessage = request,
                };
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", clave);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// Pone el token de la sesión de Entra ID en cada llamada a la API. Si MSAL
/// pide pasar por el inicio de sesión, la petición no se envía sin credencial:
/// se corta y se navega al login.
/// </summary>
public sealed class PortadorDeToken(
    IAccessTokenProvider proveedor,
    NavigationManager navegacion) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var resultado = await proveedor.RequestAccessToken();

        if (!resultado.TryGetToken(out _)
            && resultado.Status != AccessTokenResultStatus.RequiresRedirect)
        {
            // La primera petición tras el inicio de sesión puede adelantarse al
            // token; un segundo intento corto lo resuelve sin sacar al usuario.
            await Task.Delay(400, cancellationToken);
            resultado = await proveedor.RequestAccessToken();
        }

        if (resultado.TryGetToken(out var token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
            return await base.SendAsync(request, cancellationToken);
        }

        if (resultado.Status == AccessTokenResultStatus.RequiresRedirect
            && !string.IsNullOrEmpty(resultado.InteractiveRequestUrl))
        {
            navegacion.NavigateTo(resultado.InteractiveRequestUrl);
        }

        return new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            RequestMessage = request,
        };
    }
}
