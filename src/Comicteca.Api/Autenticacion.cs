using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using LL.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Comicteca.Api;

/// <summary>
/// Autenticación por configuración: clave local para la instalación de casa o
/// Entra ID con una sola cuenta permitida. El modo se elige con
/// <c>Autenticacion:Modo</c>; sin valor se usa <c>Local</c>. No hay forma de
/// desactivar la autenticación: si falta la configuración del modo elegido, la
/// API no arranca.
/// </summary>
public static class Autenticacion
{
    public const string ClaveModo = "Autenticacion:Modo";
    public const string ModoLocal = "Local";
    public const string ModoEntraId = "EntraId";

    public const string EsquemaLocal = "TokenLocal";

    /// <summary>Claim con la cuenta local que firma las escrituras.</summary>
    public const string ClaimCuentaLocal = "cuenta";

    /// <summary>Claim de Entra ID que identifica la cuenta (object id).</summary>
    public const string ClaimCuentaEntraId = "oid";

    /// <summary>Claim de Entra ID con la aplicación que pidió el token (authorized party).</summary>
    public const string ClaimCliente = "azp";

    /// <summary>Cuenta única de la instancia local.</summary>
    public const string CuentaLocal = "propietario";

    public const string ClaveConfiguracion = "Autenticacion:TokenLocal";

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

    /// <summary>Cuenta que firma la siembra y las escrituras en el modo activo.</summary>
    public static string CuentaActiva(IConfiguration configuracion)
    {
        if (Modo(configuracion) != ModoEntraId)
        {
            return CuentaLocal;
        }

        var cuenta = configuracion["Autenticacion:CuentaPermitida"]?.Trim();
        if (string.IsNullOrEmpty(cuenta))
        {
            throw new InvalidOperationException(
                "Falta Autenticacion:CuentaPermitida. Sin la cuenta permitida la API no arranca.");
        }

        return NormalizarGuid(cuenta, "Autenticacion:CuentaPermitida");
    }

    private static string NormalizarGuid(string valor, string clave)
    {
        if (!Guid.TryParse(valor, out var guid) || guid == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"{clave} debe ser un GUID válido distinto de vacío: la cuenta y los clientes de Entra ID se identifican por object id y client id GUID.");
        }

        return guid.ToString();
    }

    /// <summary>Registra el modo configurado y la política por defecto.</summary>
    public static void AgregarAutenticacion(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        if (Modo(configuracion) == ModoEntraId)
        {
            servicios.AgregarAutenticacionDeUnaCuenta(configuracion);
        }
        else
        {
            servicios.AgregarAutenticacionLocal(configuracion);
        }
    }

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
        servicios.AddAuthentication(EsquemaLocal)
            .AddScheme<AuthenticationSchemeOptions, ManejadorTokenLocal>(EsquemaLocal, _ => { });

        var politica = new AuthorizationPolicyBuilder()
            .AddAuthenticationSchemes(EsquemaLocal)
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimCuentaLocal, CuentaLocal);
        servicios.AddAuthorizationBuilder().SetFallbackPolicy(politica.Build());
    }

    /// <summary>
    /// Entra ID con una sola cuenta permitida. No hay forma de desactivarlo: sin
    /// emisor, audiencia y cuenta la API no arranca. El desarrollo tampoco tiene
    /// una puerta propia; solo cambia el emisor al que se apunta.
    /// </summary>
    public static void AgregarAutenticacionDeUnaCuenta(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        var authority = configuracion["Autenticacion:Authority"]?.Trim();
        var audience = configuracion["Autenticacion:Audience"]?.Trim();
        var cuenta = configuracion["Autenticacion:CuentaPermitida"]?.Trim();
        var clientesAntiguos = configuracion["Autenticacion:ClientePermitido"];
        var seccionClientes = configuracion.GetSection("Autenticacion:ClientesPermitidos");
        string[] clientes;

        if (!string.IsNullOrWhiteSpace(clientesAntiguos))
        {
            throw new InvalidOperationException(
                "Autenticacion:ClientePermitido ya no se usa. Configure " +
                "Autenticacion:ClientesPermitidos:0 y :1 con los client IDs permitidos.");
        }

        if (seccionClientes.Exists())
        {
            var opciones = seccionClientes.GetChildren().ToArray();
            if (opciones.Length == 0)
            {
                if (!string.IsNullOrWhiteSpace(seccionClientes.Value))
                {
                    throw new InvalidOperationException(
                        "Autenticacion:ClientesPermitidos debe declararse como lista " +
                        "(ClientesPermitidos:0, ClientesPermitidos:1, ...), no como un valor único.");
                }

                throw new InvalidOperationException(
                    "Autenticacion:ClientesPermitidos está presente pero vacía. Si se configura, " +
                    "debe contener al menos un client ID.");
            }

            if (opciones.Any(opcion => string.IsNullOrWhiteSpace(opcion.Value)))
            {
                throw new InvalidOperationException(
                    "Autenticacion:ClientesPermitidos está presente pero vacía o tiene " +
                    "entradas en blanco. Si se configura, debe contener al menos un client ID.");
            }

            clientes = opciones
                .Select(opcion => NormalizarGuid(opcion.Value!.Trim(), $"Autenticacion:ClientesPermitidos:{opcion.Key}"))
                .ToArray();
        }
        else
        {
            clientes = [];
        }

        if (string.IsNullOrWhiteSpace(authority)
            || string.IsNullOrWhiteSpace(audience)
            || string.IsNullOrWhiteSpace(cuenta))
        {
            throw new InvalidOperationException(
                "Faltan Autenticacion:Authority, Autenticacion:Audience o " +
                "Autenticacion:CuentaPermitida. Sin ellas la API no arranca: " +
                "no hay forma de desactivar la autenticación.");
        }

        if (!Uri.TryCreate(authority, UriKind.Absolute, out var autoridad)
            || autoridad.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "Autenticacion:Authority debe ser una URL https absoluta.");
        }

        var cuentaPermitida = NormalizarGuid(cuenta, "Autenticacion:CuentaPermitida");

        servicios.AddHardenedJwtBearer(opciones =>
        {
            opciones.Authority = authority;
            opciones.Audience = audience;
        });

        // Entra ID emite "oid"; sin el mapeo automático la claim conserva su nombre.
        // Los detalles de error del reto no se exponen al cliente.
        servicios.PostConfigure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme,
            opciones =>
            {
                opciones.MapInboundClaims = false;
                opciones.IncludeErrorDetails = false;
            });

        var politica = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimCuentaEntraId, cuentaPermitida);

        // Opcional: si la lista tiene clientes, un token emitido a otra
        // aplicación del mismo tenant no sirve aunque lleve el oid permitido.
        // Cada cliente (Web, Android) pide su propio token con su azp. Si la
        // lista no está configurada, la puerta sigue cerrada por la cuenta;
        // si está presente pero mal formada, el arranque falla en vez de
        // omitir la comprobación de azp.
        if (clientes.Length > 0)
        {
            politica.RequireClaim(ClaimCliente, clientes);
        }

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
            [new Claim(Autenticacion.ClaimCuentaLocal, Autenticacion.CuentaLocal)],
            Autenticacion.EsquemaLocal);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identidad), Autenticacion.EsquemaLocal);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
