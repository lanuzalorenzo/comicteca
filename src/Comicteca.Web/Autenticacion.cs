using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Comicteca.Web;

/// <summary>
/// Sesión local: la web pide la clave de acceso de la instalación, la guarda
/// en el almacenamiento del navegador y la envía como Bearer a la API. No hay
/// proveedor externo ni redirecciones a terceros.
/// </summary>
public static class Autenticacion
{
    /// <summary>Cuenta fija de la instalación local, igual que en la API.</summary>
    public const string CuentaLocal = "propietario";

    /// <summary>Clave de localStorage donde se guarda la clave de acceso.</summary>
    public const string ClaveAlmacen = "comicteca.clave";

    /// <summary>Ruta de la pantalla que pide la clave de acceso.</summary>
    public const string RutaAcceso = "acceso";

    /// <summary>Registra el estado de sesión local y el portador del token.</summary>
    public static void AgregarSesionLocal(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddAuthorizationCore();
        servicios.AddScoped<ProveedorDeEstadoLocal>();
        servicios.AddScoped<AuthenticationStateProvider>(
            proveedor => proveedor.GetRequiredService<ProveedorDeEstadoLocal>());
        servicios.AddScoped<PortadorDeTokenLocal>();
    }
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
