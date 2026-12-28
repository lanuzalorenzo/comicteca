using Comicteca.App.Core;
using Microsoft.Identity.Client;
using Microsoft.Maui.ApplicationModel;

namespace Comicteca.App.Servicios;

/// <summary>
/// Cliente público de Entra ID con navegador del sistema y PKCE. No hay
/// secreto: el registro de Android no lleva ninguna clave.
/// </summary>
public sealed class AutenticacionMsal : IAutenticacion
{
    private readonly IPublicClientApplication _aplicacion;
    private readonly string[] _escenarios;

    public AutenticacionMsal(ConfiguracionApp configuracion)
    {
        _escenarios = [configuracion.ApiScope];

        var constructor = PublicClientApplicationBuilder
            .Create(configuracion.ClientId)
            .WithAuthority(configuracion.Authority, configuracion.ValidarAuthority)
            .WithRedirectUri(configuracion.Redireccion);

        if (!configuracion.ValidarAuthority)
        {
            constructor = constructor.WithInstanceDiscovery(false);
        }

        _aplicacion = constructor.Build();
    }

    public async Task<TokenAcceso> IniciarSesionAsync(CancellationToken ct = default)
    {
        var actividad = Platform.CurrentActivity
            ?? throw new InvalidOperationException("No hay una actividad de Android para abrir el navegador.");

        try
        {
            var resultado = await _aplicacion
                .AcquireTokenInteractive(_escenarios)
                .WithParentActivityOrWindow(actividad)
                .WithUseEmbeddedWebView(false)
                .ExecuteAsync(ct);

            return new TokenAcceso(resultado.AccessToken, resultado.ExpiresOn, resultado.Account?.Username);
        }
        catch (MsalClientException ex) when (ex.ErrorCode == MsalError.AuthenticationCanceledError)
        {
            throw new SesionCanceladaException();
        }
    }

    public async Task<TokenAcceso?> RenovarAsync(CancellationToken ct = default)
    {
        var cuenta = (await _aplicacion.GetAccountsAsync()).FirstOrDefault();
        if (cuenta is null)
        {
            return null;
        }

        try
        {
            var resultado = await _aplicacion
                .AcquireTokenSilent(_escenarios, cuenta)
                .ExecuteAsync(ct);

            return new TokenAcceso(resultado.AccessToken, resultado.ExpiresOn, resultado.Account?.Username);
        }
        catch (MsalUiRequiredException)
        {
            return null;
        }
        catch (MsalException)
        {
            return null;
        }
    }

    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        foreach (var cuenta in await _aplicacion.GetAccountsAsync())
        {
            await _aplicacion.RemoveAsync(cuenta);
        }
    }
}
