using Microsoft.Extensions.Configuration;

namespace Comicteca.App.Core;

/// <summary>Configuración que falta o no es válida.</summary>
public sealed class ConfiguracionInvalidaException(string mensaje) : Exception(mensaje);

/// <summary>Claves obligatorias que faltan; las usa la pantalla de arranque.</summary>
public sealed record ConfiguracionAusente(IReadOnlyList<string> Claves);

/// <summary>Resultado de leer los appsettings, con las claves que faltan.</summary>
public sealed record ConfiguracionCargada(IConfiguration Configuracion, IReadOnlyList<string> Faltan);

/// <summary>
/// Valores del cliente validados. El archivo versionado lleva la dirección de
/// la API vacía y el local, que Git ignora, apunta al equipo de la red de casa.
/// La clave local no se configura: se pide en la aplicación y se guarda cifrada.
/// </summary>
public sealed class ConfiguracionApp
{
    public const string ClaveApiBase = "Api:BaseUrl";
    public const string ClaveOtlp = "Telemetria:OtlpEndpoint";

    public static readonly string[] ClavesObligatorias =
    [
        ClaveApiBase,
    ];

    public required string ApiBaseUrl { get; init; }

    /// <summary>Endpoint OTLP opcional. Vacío significa que no se exporta nada.</summary>
    public string? OtlpEndpoint { get; init; }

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
                $"Faltan {string.Join(", ", faltan)}. Sin la dirección de la API el cliente no puede conectar con el equipo de casa.");
        }

        var apiBase = configuracion[ClaveApiBase]!.Trim();
        if (!Uri.TryCreate(apiBase, UriKind.Absolute, out var baseUri) || !EsBaseSegura(baseUri))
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
}
