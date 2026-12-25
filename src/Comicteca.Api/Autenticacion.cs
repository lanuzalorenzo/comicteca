using LL.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace Comicteca.Api;

/// <summary>
/// Entra ID con una sola cuenta permitida. No hay forma de desactivarlo: sin
/// emisor, audiencia y cuenta la API no arranca. El desarrollo tampoco tiene
/// una puerta propia; solo cambia el emisor al que se apunta.
/// </summary>
public static class Autenticacion
{
    /// <summary>Claim de Entra ID que identifica la cuenta (object id).</summary>
    public const string ClaimCuenta = "oid";

    /// <summary>Claim de Entra ID con la aplicación que pidió el token (authorized party).</summary>
    public const string ClaimCliente = "azp";

    /// <summary>
    /// Registra JWT con firma, emisor, audiencia y vigencia, y una política por
    /// defecto que exige la cuenta permitida. Lanza si falta algún valor: un
    /// arranque incompleto falla en vez de quedarse abierto.
    /// </summary>
    public static void AgregarAutenticacionDeUnaCuenta(
        this IServiceCollection servicios,
        IConfiguration configuracion)
    {
        var authority = configuracion["Autenticacion:Authority"];
        var audience = configuracion["Autenticacion:Audience"];
        var cuenta = configuracion["Autenticacion:CuentaPermitida"];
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
                throw new InvalidOperationException(
                    "Autenticacion:ClientesPermitidos debe declararse como lista " +
                    "(ClientesPermitidos:0, ClientesPermitidos:1, ...), no como un valor único.");
            }

            if (opciones.Any(opcion => string.IsNullOrWhiteSpace(opcion.Value)))
            {
                throw new InvalidOperationException(
                    "Autenticacion:ClientesPermitidos está presente pero vacía o tiene " +
                    "entradas en blanco. Si se configura, debe contener al menos un client ID.");
            }

            clientes = opciones.Select(opcion => opcion.Value!.Trim()).ToArray();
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

        servicios.AddHardenedJwtBearer(opciones =>
        {
            opciones.Authority = authority;
            opciones.Audience = audience;
        });

        // Entra ID emite "oid"; sin el mapeo automático la claim conserva su nombre.
        servicios.PostConfigure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme,
            opciones => opciones.MapInboundClaims = false);

        var politica = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(ClaimCuenta, cuenta);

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
