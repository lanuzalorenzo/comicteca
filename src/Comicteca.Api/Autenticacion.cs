using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Comicteca.Api;

/// <summary>
/// Acceso local con una sola clave compartida. No hay forma de desactivarlo:
/// sin <c>Autenticacion:TokenLocal</c> la API no arranca. La cuenta de
/// escritura es fija y no depende de ningún proveedor externo.
/// </summary>
public static class Autenticacion
{
    public const string Esquema = "TokenLocal";

    /// <summary>Claim con la cuenta local que firma las escrituras.</summary>
    public const string ClaimCuenta = "cuenta";

    /// <summary>Cuenta única de la instancia local.</summary>
    public const string CuentaLocal = "propietario";

    public const string ClaveConfiguracion = "Autenticacion:TokenLocal";

    /// <summary>
    /// Registra la autenticación por token local y una política por defecto que
    /// exige la cuenta local. Lanza si falta la clave: un arranque incompleto
    /// falla en vez de quedarse abierto.
    /// </summary>
    public static void AgregarAutenticacionLocal(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        var token = configuracion[ClaveConfiguracion];
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException(
                $"Falta {ClaveConfiguracion}. Sin la clave de acceso local la API no arranca: " +
                "no hay forma de desactivar la autenticación.");
        }

        servicios.AddSingleton(new ClaveDeAccesoLocal(token.Trim()));
        servicios.AddAuthentication(Esquema)
            .AddScheme<AuthenticationSchemeOptions, ManejadorTokenLocal>(Esquema, _ => { });

        var politica = new AuthorizationPolicyBuilder()
            .AddAuthenticationSchemes(Esquema)
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimCuenta, CuentaLocal);
        servicios.AddAuthorizationBuilder().SetFallbackPolicy(politica.Build());
    }
}

/// <summary>Compara la clave presentada con la configurada en tiempo constante.</summary>
public sealed class ClaveDeAccesoLocal
{
    private readonly byte[] _huella;

    public ClaveDeAccesoLocal(string token) =>
        _huella = SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public bool Coincide(string? candidato)
    {
        if (string.IsNullOrEmpty(candidato))
        {
            return false;
        }

        var huella = SHA256.HashData(Encoding.UTF8.GetBytes(candidato));
        return CryptographicOperations.FixedTimeEquals(_huella, huella);
    }
}

/// <summary>Valida la cabecera <c>Authorization: Bearer</c> contra la clave local.</summary>
public sealed class ManejadorTokenLocal(
    IOptionsMonitor<AuthenticationSchemeOptions> opciones,
    ILoggerFactory fabrica,
    UrlEncoder codificador,
    ClaveDeAccesoLocal clave) : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, fabrica, codificador)
{
    private const string Prefijo = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var cabecera))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var texto = cabecera.ToString();
        if (!texto.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.Fail("Esquema de autorización no admitido."));
        }

        var presentado = texto[Prefijo.Length..].Trim();
        if (!clave.Coincide(presentado))
        {
            return Task.FromResult(AuthenticateResult.Fail("Clave de acceso no válida."));
        }

        var identidad = new ClaimsIdentity(
            [new Claim(Autenticacion.ClaimCuenta, Autenticacion.CuentaLocal)],
            Autenticacion.Esquema);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identidad), Autenticacion.Esquema);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
