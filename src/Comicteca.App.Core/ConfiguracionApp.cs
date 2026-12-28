using Microsoft.Extensions.Configuration;

namespace Comicteca.App.Core;

/// <summary>Configuración que falta o no es válida.</summary>
public sealed class ConfiguracionInvalidaException(string mensaje) : Exception(mensaje);

/// <summary>
/// Claves obligatorias que faltan o motivo por el que la configuración no es
/// válida; lo usa la pantalla de arranque para no mezclar ambos casos.
/// </summary>
public sealed record ConfiguracionAusente(IReadOnlyList<string> Claves, string? Motivo = null);

/// <summary>Resultado de leer los appsettings, con las claves que faltan.</summary>
public sealed record ConfiguracionCargada(IConfiguration Configuracion, IReadOnlyList<string> Faltan);

/// <summary>
/// Valores del cliente validados. El archivo versionado lleva la dirección de
/// la API vacía y el local, que Git ignora, apunta al equipo de la red de casa.
/// La clave local no se configura: se pide en la aplicación y se guarda cifrada.
/// </summary>
public sealed class ConfiguracionApp
{
    public const string ClaveModo = "Autenticacion:Modo";
    public const string ModoLocal = "Local";
    public const string ModoEntraId = "EntraId";
    public const string ClaveAuthority = "Autenticacion:Authority";
    public const string ClaveClientId = "Autenticacion:ClientId";
    public const string ClaveApiScope = "Autenticacion:ApiScope";
    public const string ClaveValidarAuthority = "Autenticacion:ValidarAuthority";
    public const string ClaveApiBase = "Api:BaseUrl";
    public const string ClaveOtlp = "Telemetria:OtlpEndpoint";

    /// <summary>Claves del modo local: solo la dirección de la API.</summary>
    public static readonly string[] ClavesObligatorias =
    [
        ClaveApiBase,
    ];

    /// <summary>Claves del modo Entra ID: autoridad, cliente, ámbito y API.</summary>
    public static readonly string[] ClavesObligatoriasEntraId =
    [
        ClaveAuthority,
        ClaveClientId,
        ClaveApiScope,
        ClaveApiBase,
    ];

    /// <summary>Modo activo: <see cref="ModoLocal"/> o <see cref="ModoEntraId"/>.</summary>
    public string Modo { get; init; } = ModoLocal;

    public bool EsEntraId => string.Equals(Modo, ModoEntraId, StringComparison.Ordinal);

    /// <summary>Autoridad de Entra ID; vacía en el modo local.</summary>
    public string Authority { get; init; } = string.Empty;

    /// <summary>Client ID público del registro de la aplicación Android.</summary>
    public string ClientId { get; init; } = string.Empty;

    /// <summary>Ámbito de la API que pide MSAL.</summary>
    public string ApiScope { get; init; } = string.Empty;

    /// <summary>
    /// MSAL valida la autoridad contra la instancia conocida. Solo la prueba
    /// con emisor local lo desactiva; con el valor por defecto sigue activo.
    /// </summary>
    public bool ValidarAuthority { get; init; } = true;

    public required string ApiBaseUrl { get; init; }

    /// <summary>Endpoint OTLP opcional. Vacío significa que no se exporta nada.</summary>
    public string? OtlpEndpoint { get; init; }

    /// <summary>URI de vuelta del cliente público: el esquema lleva el client ID.</summary>
    public string Redireccion => $"msal{ClientId}://auth";

    /// <summary>Base con barra final, para que las rutas relativas resuelvan bien.</summary>
    public string ApiBaseUrlConBarra => $"{ApiBaseUrl.TrimEnd('/')}/";

    /// <summary>Lee el género de modo; sin valor equivale a local.</summary>
    public static string LeerModo(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var valor = configuracion[ClaveModo]?.Trim();
        if (string.IsNullOrEmpty(valor) || string.Equals(valor, ModoLocal, StringComparison.OrdinalIgnoreCase))
        {
            return ModoLocal;
        }

        if (string.Equals(valor, ModoEntraId, StringComparison.OrdinalIgnoreCase))
        {
            return ModoEntraId;
        }

        throw new ConfiguracionInvalidaException(
            $"Modo de autenticación desconocido: «{valor}». Usa «{ModoLocal}» o «{ModoEntraId}».");
    }

    /// <summary>Lee el JSON versionado y, si existe, el local que lo sobrescribe.</summary>
    public static ConfiguracionCargada Cargar(Stream baseJson, Stream? localJson = null)
    {
        ArgumentNullException.ThrowIfNull(baseJson);

        var constructor = new ConfigurationBuilder();
        constructor.AddJsonStream(baseJson);

        if (localJson is not null)
        {
            constructor.AddJsonStream(localJson);
        }

        var configuracion = constructor.Build();
        return new ConfiguracionCargada(configuracion, ClavesQueFaltan(configuracion));
    }

    /// <summary>Claves obligatorias vacías o ausentes según el modo activo.</summary>
    public static IReadOnlyList<string> ClavesQueFaltan(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var modo = LeerModo(configuracion);
        var obligatorias = modo == ModoEntraId ? ClavesObligatoriasEntraId : ClavesObligatorias;

        return obligatorias
            .Where(clave => string.IsNullOrWhiteSpace(configuracion[clave]))
            .ToArray();
    }

    /// <summary>Valida y convierte la configuración; lanza si algo no sirve.</summary>
    public static ConfiguracionApp Desde(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var modo = LeerModo(configuracion);
        var faltan = ClavesQueFaltan(configuracion);
        if (faltan.Count > 0)
        {
            throw new ConfiguracionInvalidaException(
                $"Faltan {string.Join(", ", faltan)}. Sin la configuración del modo «{modo}» el cliente no puede iniciar sesión ni llamar a la API.");
        }

        var apiBase = configuracion[ClaveApiBase]!.Trim();
        var authority = string.Empty;
        var clientId = string.Empty;
        var apiScope = string.Empty;
        var validarAuthority = true;

        if (modo == ModoEntraId)
        {
            authority = configuracion[ClaveAuthority]!.Trim();
            if (!Uri.TryCreate(authority, UriKind.Absolute, out var autoridad) ||
                autoridad.Scheme != Uri.UriSchemeHttps)
            {
                throw new ConfiguracionInvalidaException(
                    $"{ClaveAuthority} debe ser una dirección https absoluta.");
            }

            clientId = configuracion[ClaveClientId]!.Trim();
            if (!Guid.TryParse(clientId, out var guid) || guid == Guid.Empty)
            {
                throw new ConfiguracionInvalidaException(
                    $"{ClaveClientId} debe ser el GUID del registro del cliente Android.");
            }

            var valorValidar = configuracion[ClaveValidarAuthority]?.Trim();
            if (!string.IsNullOrEmpty(valorValidar) && !bool.TryParse(valorValidar, out validarAuthority))
            {
                throw new ConfiguracionInvalidaException(
                    $"{ClaveValidarAuthority} debe ser true o false.");
            }

            if (!validarAuthority && !autoridad.IsLoopback)
            {
                throw new ConfiguracionInvalidaException(
                    $"{ClaveValidarAuthority} solo se puede desactivar para una autoridad local.");
            }

            apiScope = configuracion[ClaveApiScope]!.Trim();
            if (apiScope.Any(char.IsWhiteSpace))
            {
                throw new ConfiguracionInvalidaException($"{ClaveApiScope} no puede contener espacios.");
            }

            if (!Uri.TryCreate(apiBase, UriKind.Absolute, out var baseUriEntra) ||
                !EsBaseSeguraEntraId(baseUriEntra))
            {
                throw new ConfiguracionInvalidaException(
                    $"{ClaveApiBase} debe ser una dirección https; solo se admite http en loopback o en el alias del emulador.");
            }
        }
        else if (!Uri.TryCreate(apiBase, UriKind.Absolute, out var baseUri) || !EsBaseSegura(baseUri))
        {
            throw new ConfiguracionInvalidaException(
                $"{ClaveApiBase} debe ser una dirección http o https absoluta del equipo de la red de casa.");
        }

        var otlp = configuracion[ClaveOtlp]?.Trim();
        if (!string.IsNullOrEmpty(otlp) &&
            (!Uri.TryCreate(otlp, UriKind.Absolute, out var otlpUri) ||
             (otlpUri.Scheme != Uri.UriSchemeHttp && otlpUri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new ConfiguracionInvalidaException(
                $"{ClaveOtlp} debe ser una dirección http o https absoluta, o quedar vacío.");
        }

        return new ConfiguracionApp
        {
            Modo = modo,
            Authority = authority,
            ClientId = clientId,
            ApiScope = apiScope,
            ValidarAuthority = validarAuthority,
            ApiBaseUrl = apiBase,
            OtlpEndpoint = string.IsNullOrEmpty(otlp) ? null : otlp,
        };
    }

    /// <summary>
    /// Solo http o https absolutas. La instalación vive en la red de casa y la
    /// pila local sirve por HTTP en LAN, así que no se exige TLS.
    /// </summary>
    public static bool EsBaseSegura(Uri uri) =>
        uri.IsAbsoluteUri &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
        !string.IsNullOrWhiteSpace(uri.Host);

    /// <summary>https en cualquier sitio; http solo para el desarrollo local.</summary>
    public static bool EsBaseSeguraEntraId(Uri uri) =>
        uri.IsAbsoluteUri &&
        (uri.Scheme == Uri.UriSchemeHttps ||
         (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host == "10.0.2.2")));
}
