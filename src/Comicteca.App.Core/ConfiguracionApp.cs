using Microsoft.Extensions.Configuration;

namespace Comicteca.App.Core;

/// <summary>Configuración que falta o no es válida.</summary>
public sealed class ConfiguracionInvalidaException(string mensaje) : Exception(mensaje);

/// <summary>Claves obligatorias que faltan; las usa la pantalla de arranque.</summary>
public sealed record ConfiguracionAusente(IReadOnlyList<string> Claves);

/// <summary>Resultado de leer los appsettings, con las claves que faltan.</summary>
public sealed record ConfiguracionCargada(IConfiguration Configuracion, IReadOnlyList<string> Faltan);

/// <summary>
/// Valores del cliente validados. Ningún identificador real vive en el
/// repositorio: el archivo versionado lleva marcadores vacíos y el local, que
/// Git ignora, es el que trae los del tenant.
/// </summary>
public sealed class ConfiguracionApp
{
    public const string ClaveAuthority = "Autenticacion:Authority";
    public const string ClaveClientId = "Autenticacion:ClientId";
    public const string ClaveApiScope = "Autenticacion:ApiScope";
    public const string ClaveValidarAuthority = "Autenticacion:ValidarAuthority";
    public const string ClaveApiBase = "Api:BaseUrl";
    public const string ClaveOtlp = "Telemetria:OtlpEndpoint";

    public static readonly string[] ClavesObligatorias =
    [
        ClaveAuthority,
        ClaveClientId,
        ClaveApiScope,
        ClaveApiBase,
    ];

    public required string Authority { get; init; }

    public required string ClientId { get; init; }

    public required string ApiScope { get; init; }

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

    /// <summary>Claves obligatorias vacías o ausentes.</summary>
    public static IReadOnlyList<string> ClavesQueFaltan(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        return ClavesObligatorias
            .Where(clave => string.IsNullOrWhiteSpace(configuracion[clave]))
            .ToArray();
    }

    /// <summary>Valida y convierte la configuración; lanza si algo no sirve.</summary>
    public static ConfiguracionApp Desde(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var faltan = ClavesQueFaltan(configuracion);
        if (faltan.Count > 0)
        {
            throw new ConfiguracionInvalidaException(
                $"Faltan {string.Join(", ", faltan)}. Sin ellas el cliente no puede iniciar sesión ni llamar a la API.");
        }

        var authority = configuracion[ClaveAuthority]!.Trim();
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var autoridad) ||
            autoridad.Scheme != Uri.UriSchemeHttps)
        {
            throw new ConfiguracionInvalidaException(
                $"{ClaveAuthority} debe ser una dirección https absoluta.");
        }

        var clientId = configuracion[ClaveClientId]!.Trim();
        if (!Guid.TryParse(clientId, out _))
        {
            throw new ConfiguracionInvalidaException(
                $"{ClaveClientId} debe ser el GUID del registro del cliente Android.");
        }

        var validarAuthority = true;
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

        var apiScope = configuracion[ClaveApiScope]!.Trim();
        if (apiScope.Length == 0)
        {
            throw new ConfiguracionInvalidaException($"{ClaveApiScope} no puede estar vacío.");
        }

        var apiBase = configuracion[ClaveApiBase]!.Trim();
        if (!Uri.TryCreate(apiBase, UriKind.Absolute, out var baseUri) || !EsBaseSegura(baseUri))
        {
            throw new ConfiguracionInvalidaException(
                $"{ClaveApiBase} debe ser una dirección absoluta https; solo se admite http en loopback o en el alias del emulador.");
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
            Authority = authority,
            ClientId = clientId,
            ApiScope = apiScope,
            ValidarAuthority = validarAuthority,
            ApiBaseUrl = apiBase,
            OtlpEndpoint = string.IsNullOrEmpty(otlp) ? null : otlp,
        };
    }

    /// <summary>https en cualquier sitio; http solo para el móvil de desarrollo.</summary>
    public static bool EsBaseSegura(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps ||
        (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host == "10.0.2.2"));
}
