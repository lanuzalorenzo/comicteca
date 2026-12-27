using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Comicteca.Application;

namespace Comicteca.Infrastructure;

/// <summary>
/// Descargador HTTP de fuentes externas. Respeta robots.txt, el ritmo por host
/// y el tamaño máximo, no sigue redirecciones, envía el token solo al mismo host
/// de la fuente configurada y nunca expone URL, token ni cuerpo en los errores.
/// </summary>
public sealed class HttpDescargadorFuente(HttpClient http) : IDescargadorFuente, IDisposable
{
    private const int MaximoBytesRobots = 256 * 1024;
    private readonly ConcurrentDictionary<string, HostEstado> _hosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<Task<RobotsReglas>>> _robots = new(StringComparer.OrdinalIgnoreCase);

    public void Dispose() => http.Dispose();

    public async Task<DescargaFuente> DescargarAsync(
        Uri url,
        FuenteExternaConfig fuente,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(fuente);

        if (!url.IsAbsoluteUri ||
            (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            throw new ErrorFuenteExterna("La URL de la fuente externa no es válida.");
        }

        if (!await PermiteRobotsAsync(url, cancellationToken))
        {
            throw new ErrorFuenteExterna("robots.txt no permite consultar la fuente externa.");
        }

        var host = _hosts.GetOrAdd(url.GetLeftPart(UriPartial.Authority), _ => new HostEstado());
        await host.Semaforo.WaitAsync(cancellationToken);
        try
        {
            var ritmo = Math.Clamp(fuente.RitmoMs, 0, 60_000);
            if (host.UltimaSolicitud is not null && ritmo > 0)
            {
                var transcurrido = (DateTimeOffset.UtcNow - host.UltimaSolicitud.Value).TotalMilliseconds;
                var espera = ritmo - transcurrido;
                if (espera > 0)
                {
                    await Task.Delay((int)Math.Ceiling(espera), cancellationToken);
                }
            }

            using var peticion = new HttpRequestMessage(HttpMethod.Get, url);
            peticion.Headers.UserAgent.ParseAdd("Comicteca/1.0 (catalogo personal)");
            peticion.Headers.Accept.ParseAdd(
                "application/json, application/xml, text/xml, text/html;q=0.9, */*;q=0.1");
            if (!string.IsNullOrWhiteSpace(fuente.Token) && MismoHost(url, fuente.Url))
            {
                peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fuente.Token.Trim());
            }

            HttpResponseMessage respuesta;
            try
            {
                respuesta = await http.SendAsync(
                    peticion,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw new ErrorFuenteExterna("La descarga de la fuente externa agotó el tiempo de espera.");
            }
            catch (HttpRequestException)
            {
                throw new ErrorFuenteExterna("No se pudo conectar con la fuente externa.");
            }

            using (respuesta)
            {
                host.UltimaSolicitud = DateTimeOffset.UtcNow;
                var estado = (int)respuesta.StatusCode;
                if (estado is >= 300 and < 400)
                {
                    throw new ErrorFuenteExterna("La fuente externa respondió con una redirección no permitida.");
                }

                if (!respuesta.IsSuccessStatusCode)
                {
                    throw new ErrorFuenteExterna($"La fuente externa respondió con el código {estado}.");
                }

                var maximo = Math.Clamp(fuente.MaximoBytes, 1, 20_000_000);
                var longitud = respuesta.Content.Headers.ContentLength;
                if (longitud is not null && longitud > maximo)
                {
                    throw new ErrorFuenteExterna("La respuesta de la fuente externa supera el tamaño máximo permitido.");
                }

                var bytes = await LeerAcotadoAsync(respuesta.Content, maximo, cancellationToken);
                var texto = Decodificar(bytes, respuesta.Content.Headers.ContentType?.CharSet);
                var media = respuesta.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
                var urlFinal = respuesta.RequestMessage?.RequestUri ?? url;
                return new DescargaFuente(texto, media, urlFinal);
            }
        }
        finally
        {
            host.Semaforo.Release();
        }
    }

    private async Task<bool> PermiteRobotsAsync(Uri url, CancellationToken cancellationToken)
    {
        var clave = url.GetLeftPart(UriPartial.Authority);
        var perezoso = _robots.GetOrAdd(
            clave,
            _ => new Lazy<Task<RobotsReglas>>(
                () => CargarRobotsAsync(new Uri($"{url.Scheme}://{url.Authority}/robots.txt")),
                LazyThreadSafetyMode.ExecutionAndPublication));
        var reglas = await perezoso.Value.WaitAsync(cancellationToken);
        return reglas.Permite(url.PathAndQuery);
    }

    private async Task<RobotsReglas> CargarRobotsAsync(Uri urlRobots)
    {
        try
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Get, urlRobots);
            peticion.Headers.UserAgent.ParseAdd("Comicteca/1.0 (catalogo personal)");
            using var respuesta = await http.SendAsync(
                peticion,
                HttpCompletionOption.ResponseHeadersRead,
                CancellationToken.None);
            if (respuesta.StatusCode is System.Net.HttpStatusCode.Unauthorized
                or System.Net.HttpStatusCode.Forbidden)
            {
                return RobotsReglas.BloquearTodo;
            }

            if (!respuesta.IsSuccessStatusCode)
            {
                return RobotsReglas.PermitirTodo;
            }

            if (respuesta.Content.Headers.ContentLength is > MaximoBytesRobots)
            {
                return RobotsReglas.PermitirTodo;
            }

            var bytes = await LeerAcotadoAsync(respuesta.Content, MaximoBytesRobots, CancellationToken.None);
            return RobotsReglas.Parsear(Encoding.UTF8.GetString(bytes));
        }
        catch (HttpRequestException)
        {
            return RobotsReglas.PermitirTodo;
        }
        catch (OperationCanceledException)
        {
            return RobotsReglas.PermitirTodo;
        }
        catch (ErrorFuenteExterna)
        {
            return RobotsReglas.PermitirTodo;
        }
    }

    private static async Task<byte[]> LeerAcotadoAsync(
        HttpContent contenido,
        int maximo,
        CancellationToken cancellationToken)
    {
        await using var flujo = await contenido.ReadAsStreamAsync(cancellationToken);
        using var memoria = new MemoryStream(Math.Min(maximo, 64 * 1024));
        var buffer = new byte[8192];
        var total = 0;
        while (true)
        {
            var leidos = await flujo.ReadAsync(buffer, cancellationToken);
            if (leidos == 0)
            {
                break;
            }

            total += leidos;
            if (total > maximo)
            {
                throw new ErrorFuenteExterna("La respuesta de la fuente externa supera el tamaño máximo permitido.");
            }

            memoria.Write(buffer, 0, leidos);
        }

        return memoria.ToArray();
    }

    private static string Decodificar(byte[] bytes, string? charset)
    {
        var codificacion = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(charset))
        {
            var nombre = charset.Trim().Trim('"');
            try
            {
                codificacion = Encoding.GetEncoding(nombre);
            }
            catch (ArgumentException)
            {
                codificacion = Encoding.UTF8;
            }
        }

        var inicio = codificacion == Encoding.UTF8 && bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
            ? 3
            : 0;
        return codificacion.GetString(bytes, inicio, bytes.Length - inicio);
    }

    private static bool MismoHost(Uri destino, string? urlConfigurada)
    {
        if (string.IsNullOrWhiteSpace(urlConfigurada) ||
            !Uri.TryCreate(urlConfigurada.Trim(), UriKind.Absolute, out var origen))
        {
            return false;
        }

        return string.Equals(destino.IdnHost, origen.IdnHost, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class HostEstado
    {
        public SemaphoreSlim Semaforo { get; } = new(1, 1);

        public DateTimeOffset? UltimaSolicitud { get; set; }
    }

    private sealed class RobotsReglas
    {
        private const int TimeoutRegexMs = 1000;
        private readonly List<(bool Permitir, Regex Patron, int Longitud)> _reglas;

        private RobotsReglas(List<(bool Permitir, Regex Patron, int Longitud)> reglas, bool bloqueoTodo)
        {
            _reglas = reglas;
            BloqueoTodo = bloqueoTodo;
        }

        public static RobotsReglas PermitirTodo { get; } = new([], false);

        public static RobotsReglas BloquearTodo { get; } = new([], true);

        public bool BloqueoTodo { get; }

        public static RobotsReglas Parsear(string contenido)
        {
            var reglas = new List<(bool Permitir, Regex Patron, int Longitud)>();
            var enCabecera = true;
            var grupoAplica = false;
            foreach (var lineaCruda in contenido.Split('\n'))
            {
                var linea = lineaCruda.Trim();
                var comentario = linea.IndexOf('#', StringComparison.Ordinal);
                if (comentario >= 0)
                {
                    linea = linea[..comentario].Trim();
                }

                if (linea.Length == 0)
                {
                    continue;
                }

                var dosPuntos = linea.IndexOf(':', StringComparison.Ordinal);
                if (dosPuntos <= 0)
                {
                    continue;
                }

                var clave = linea[..dosPuntos].Trim();
                var valor = linea[(dosPuntos + 1)..].Trim();
                if (string.Equals(clave, "User-agent", StringComparison.OrdinalIgnoreCase))
                {
                    if (!enCabecera)
                    {
                        enCabecera = true;
                        grupoAplica = false;
                    }

                    if (valor == "*")
                    {
                        grupoAplica = true;
                    }
                }
                else if (string.Equals(clave, "Allow", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(clave, "Disallow", StringComparison.OrdinalIgnoreCase))
                {
                    enCabecera = false;
                    if (!grupoAplica || valor.Length == 0)
                    {
                        continue;
                    }

                    var patron = CrearPatronRobots(valor);
                    if (patron is not null)
                    {
                        reglas.Add((
                            string.Equals(clave, "Allow", StringComparison.OrdinalIgnoreCase),
                            patron,
                            valor.Length));
                    }
                }
            }

            return new RobotsReglas(reglas, false);
        }

        public bool Permite(string rutaYConsulta)
        {
            if (BloqueoTodo)
            {
                return false;
            }

            var permitida = true;
            var mejor = -1;
            foreach (var regla in _reglas)
            {
                bool coincide;
                try
                {
                    coincide = regla.Patron.IsMatch(rutaYConsulta);
                }
                catch (RegexMatchTimeoutException)
                {
                    coincide = false;
                }

                if (!coincide)
                {
                    continue;
                }

                if (regla.Longitud > mejor || (regla.Longitud == mejor && regla.Permitir))
                {
                    mejor = regla.Longitud;
                    permitida = regla.Permitir;
                }
            }

            return permitida;
        }

        private static Regex? CrearPatronRobots(string valor)
        {
            try
            {
                var anclado = valor.EndsWith('$');
                var cuerpo = anclado ? valor[..^1] : valor;
                var escapado = Regex.Escape(cuerpo).Replace("\\*", ".*", StringComparison.Ordinal);
                var patron = "^" + escapado + (anclado ? "$" : ".*");
                return new Regex(
                    patron,
                    RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(TimeoutRegexMs));
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
