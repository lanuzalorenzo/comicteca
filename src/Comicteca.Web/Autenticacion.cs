using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;

namespace Comicteca.Web;

/// <summary>
/// Entra ID como cliente público en el navegador: PKCE y sin secreto, porque
/// en WebAssembly no hay dónde guardarlo. Los valores del registro no se
/// versionan; el repositorio no los lleva y llegan por un appsettings que Git
/// ignora. Sin valores la web no monta la sesión, igual que la API no
/// arranca: no hay sesión opcional.
/// </summary>
public static class Autenticacion
{
    /// <summary>Ruta que atiende la vuelta del inicio y del cierre de sesión.</summary>
    public const string RutaSesion = "authentication";

    /// <summary>Claves sin las que la web no puede montar la sesión.</summary>
    public static readonly string[] ClavesDeSesion =
    [
        "Autenticacion:Authority",
        "Autenticacion:ClientId",
        "Autenticacion:ApiScope",
    ];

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

    /// <summary>
    /// Registra MSAL y el portador del token. Lanza si falta algún valor: en
    /// el navegador no hay variables de entorno que rellenar y una pantalla sin
    /// sesión sería una pantalla sin datos.
    /// </summary>
    public static void AgregarSesionDeEntra(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        var faltan = ClavesQueFaltan(configuracion);

        if (faltan.Count > 0)
        {
            throw new InvalidOperationException(
                $"Faltan {string.Join(", ", faltan)}. Sin ellas la web no monta la sesión: " +
                "no hay forma de desactivar la autenticación.");
        }

        var authority = configuracion["Autenticacion:Authority"]!;
        var cliente = configuracion["Autenticacion:ClientId"]!;
        var ambito = configuracion["Autenticacion:ApiScope"]!;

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
        servicios.AddScoped<PortadorDeToken>();
    }
}

/// <summary>
/// Pone el token de la sesión en cada llamada a la API. Si MSAL pide pasar por
/// el inicio de sesión, la petición no se envía sin credencial: se corta y se
/// navega al login.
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
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.Value);

            return await base.SendAsync(request, cancellationToken);
        }

        if (resultado.Status == AccessTokenResultStatus.RequiresRedirect
            && !string.IsNullOrEmpty(resultado.InteractiveRequestUrl))
        {
            navegacion.NavigateTo(resultado.InteractiveRequestUrl);
        }

        return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized)
        {
            RequestMessage = request,
        };
    }
}
