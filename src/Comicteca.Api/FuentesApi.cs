using System.Globalization;
using Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Api;

/// <summary>
/// Normaliza códigos EAN/ISBN con la misma regla que comparten la web y el
/// cliente Android. La aplicación no depende del contrato del cliente; esta
/// clase es el puente acotado que la API expone a la capa de aplicación.
/// </summary>
public sealed class NormalizadorCodigoApi : INormalizadorCodigo
{
    public bool TryNormalizar(string? texto, out string? codigo, out string? motivo)
    {
        var resultado = Cliente.Validacion.NormalizarCodigo(texto);
        if (resultado.EsValido && !string.IsNullOrWhiteSpace(resultado.Codigo))
        {
            codigo = resultado.Codigo;
            motivo = null;
            return true;
        }

        codigo = null;
        motivo = resultado.Error ?? "El código no es un EAN/ISBN válido.";
        return false;
    }
}

/// <summary>
/// Lee la sección local <c>FuentesExternas:Fuentes</c> y la convierte en la
/// configuración en memoria que usa la aplicación. Aquí viven alias, formato,
/// URL y selectores; nunca se serializa ni se registra.
/// </summary>
public static class ConfiguracionFuentesApi
{
    public const string Seccion = "FuentesExternas:Fuentes";

    public static ConfiguracionFuentes Cargar(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var fuentes = new List<FuenteExternaConfig>();
        foreach (var hijo in configuracion.GetSection(Seccion).GetChildren())
        {
            var alias = hijo["Alias"];
            if (string.IsNullOrWhiteSpace(alias) &&
                !int.TryParse(hijo.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                alias = hijo.Key;
            }

            if (string.IsNullOrWhiteSpace(alias))
            {
                throw new InvalidOperationException(
                    "Cada fuente externa de la configuración necesita un alias.");
            }

            var formatoTexto = (hijo["Formato"] ?? string.Empty).Trim();
            var campos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var campo in hijo.GetSection("Campos").GetChildren())
            {
                if (!string.IsNullOrWhiteSpace(campo.Value))
                {
                    campos[campo.Key] = campo.Value.Trim();
                }
            }

            fuentes.Add(new FuenteExternaConfig(
                Alias: alias,
                FormatoTexto: formatoTexto,
                Formato: ProcedenciaTextos.ParsearFormato(formatoTexto),
                Url: (hijo["Url"] ?? string.Empty).Trim(),
                Activa: LeerBooleano(hijo["Activa"], true),
                EditorialPorDefecto: Limpiar(hijo["EditorialPorDefecto"]),
                ColeccionPorDefecto: Limpiar(hijo["ColeccionPorDefecto"]),
                Token: Limpiar(hijo["Token"]),
                RitmoMs: LeerEntero(hijo["RitmoMs"], 250, 0, 60_000),
                MaximoBytes: LeerEntero(hijo["MaximoBytes"], 2_000_000, 1, 20_000_000),
                RutaElementos: Limpiar(hijo["RutaElementos"]),
                Patron: Limpiar(hijo["Patron"]),
                PatronUrl: Limpiar(hijo["PatronUrl"]),
                MaximoElementos: LeerEntero(hijo["MaximoElementos"], 200, 1, 10_000),
                Campos: campos.Count == 0 ? null : campos));
        }

        return new ConfiguracionFuentes(fuentes);
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static bool LeerBooleano(string? valor, bool porDefecto) =>
        bool.TryParse(valor, out var leido) ? leido : porDefecto;

    private static int LeerEntero(string? valor, int porDefecto, int minimo, int maximo)
    {
        if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var leido))
        {
            return porDefecto;
        }

        return Math.Clamp(leido, minimo, maximo);
    }
}

/// <summary>Respuesta de una sincronización, con una ejecución por fuente.</summary>
public sealed record ResultadoSincronizacionFuentes(EjecucionSincronizacionDto[] Ejecuciones);
