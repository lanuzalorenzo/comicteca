using System.Net;
using System.Text;
using System.Text.Json;
using Comicteca.App.Core;
using Microsoft.Extensions.Logging;

namespace Comicteca.App.Tests;

/// <summary>Petición vista por el servidor falso, sin secretos reales.</summary>
public sealed record PeticionVista(
    string Metodo,
    string Ruta,
    string? Token,
    string? Cuerpo,
    string Consulta = "");

/// <summary>
/// Servidor HTTP falso en memoria. Evita red y emulador: los tests de
/// integración ejercitan el HttpClient real y un handler propio.
/// </summary>
public sealed class ServidorFalso(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder = responder;

    public List<PeticionVista> Peticiones { get; } = [];

    public static ServidorFalso ConRespuesta(HttpStatusCode estado, string? json = null) =>
        new((_, _) => Task.FromResult(Respuesta(estado, json)));

    public static ServidorFalso ConPagina(params GrupoMiColeccionDto[] grupos)
    {
        var lista = grupos.ToList();
        var pagina = new PaginaDeMiColeccionDto(
            lista.ToArray(),
            1,
            Listado.PorPagina,
            lista.Count,
            lista.Sum(grupo => grupo.Tengo),
            lista.Sum(grupo => grupo.Leido),
            Listado.Editoriales(lista.Select(grupo => grupo.Editorial)).ToArray());

        return ConRespuesta(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeMiColeccionDto));
    }

    public static HttpResponseMessage Respuesta(HttpStatusCode estado, string? json = null) =>
        new(estado)
        {
            Content = new StringContent(json ?? string.Empty, Encoding.UTF8, "application/json"),
        };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var cuerpo = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        Peticiones.Add(new PeticionVista(
            request.Method.Method,
            request.RequestUri?.AbsolutePath ?? "/",
            request.Headers.Authorization?.Parameter,
            cuerpo,
            request.RequestUri?.Query ?? string.Empty));

        return await _responder(request, cancellationToken);
    }
}

/// <summary>Reloj controlable para caducidades y latencias.</summary>
public sealed class RelojFalso(DateTimeOffset ahora) : TimeProvider
{
    public DateTimeOffset Ahora { get; set; } = ahora;

    public override DateTimeOffset GetUtcNow() => Ahora;

    public void Avanzar(TimeSpan tiempo) => Ahora += tiempo;
}

/// <summary>Almacén seguro en memoria; conserva lo que se borra para poder afirmarlo.</summary>
public sealed class AlmacenFalso : IAlmacenSeguro
{
    public Dictionary<string, string> Valores { get; } = [];

    public List<string> Borradas { get; } = [];

    public Task<string?> LeerAsync(string clave, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Valores.TryGetValue(clave, out var valor) ? valor : null);
    }

    public Task EscribirAsync(string clave, string valor, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Valores[clave] = valor;
        return Task.CompletedTask;
    }

    public void Borrar(string clave)
    {
        Borradas.Add(clave);
        Valores.Remove(clave);
    }
}

/// <summary>Diálogos de la pantalla, sustituidos por respuestas fijas.</summary>
public sealed class InteraccionFalsa : IInteraccion
{
    public bool Confirmar { get; set; } = true;

    public List<(Guid ObraId, string Editorial)> ObrasAbiertas { get; } = [];

    public List<(Guid? FichaId, string? Codigo, bool Nueva)> BibliotecasAbiertas { get; } = [];

    public int VecesVolver { get; private set; }

    public List<string> Confirmaciones { get; } = [];

    public List<string> Copiado { get; } = [];

    public List<string> Avisos { get; } = [];

    public Task<bool> ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar)
    {
        Confirmaciones.Add($"{titulo}|{mensaje}");
        return Task.FromResult(Confirmar);
    }

    public Task AbrirObraAsync(Guid obraId, string editorial)
    {
        ObrasAbiertas.Add((obraId, editorial));
        return Task.CompletedTask;
    }

    public Task AbrirBibliotecaAsync(Guid? fichaId = null, string? codigo = null, bool nueva = false)
    {
        BibliotecasAbiertas.Add((fichaId, codigo, nueva));
        return Task.CompletedTask;
    }

    public Task VolverAsync()
    {
        VecesVolver++;
        return Task.CompletedTask;
    }

    public Task CopiarAsync(string texto)
    {
        Copiado.Add(texto);
        return Task.CompletedTask;
    }

    public Task AvisarAsync(string titulo, string mensaje)
    {
        Avisos.Add($"{titulo}|{mensaje}");
        return Task.CompletedTask;
    }
}

/// <summary>Escáner falso: registra las llamadas y devuelve el resultado fijado.</summary>
public sealed class EscanerFalso : IEscannerDeCodigo
{
    public ResultadoEscaneo Resultado { get; set; } = new(null, null);

    public Exception? Error { get; set; }

    public int Llamadas { get; private set; }

    public Task<ResultadoEscaneo> EscanearAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Llamadas++;
        if (Error is not null)
        {
            throw Error;
        }

        return Task.FromResult(Resultado);
    }
}

/// <summary>MSAL falso: entrega tokens fijados y registra las llamadas.</summary>
public sealed class AutenticacionFalsa : IAutenticacion
{
    public TokenAcceso? Resultado { get; set; }

    public TokenAcceso? Renovado { get; set; }

    public Exception? ErrorIniciar { get; set; }

    public Exception? ErrorRenovar { get; set; }

    public Exception? ErrorCerrar { get; set; }

    public int VecesIniciar { get; private set; }

    public int VecesRenovar { get; private set; }

    public int VecesCerrar { get; private set; }

    public Task<TokenAcceso> IniciarSesionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        VecesIniciar++;
        if (ErrorIniciar is not null)
        {
            throw ErrorIniciar;
        }

        return Task.FromResult(
            Resultado ?? new TokenAcceso(
                "token-entra",
                new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.Zero),
                "persona@example.test"));
    }

    public Task<TokenAcceso?> RenovarAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        VecesRenovar++;
        if (ErrorRenovar is not null)
        {
            throw ErrorRenovar;
        }

        return Task.FromResult(Renovado);
    }

    public Task CerrarSesionAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        VecesCerrar++;
        if (ErrorCerrar is not null)
        {
            throw ErrorCerrar;
        }

        return Task.CompletedTask;
    }
}

/// <summary>Versión fija para el diagnóstico.</summary>
public sealed class VersionFalsa(string version = "0.1.0") : IVersionApp
{
    public string Version { get; } = version;
}

/// <summary>Logger que guarda los mensajes formateados para inspeccionarlos.</summary>
public sealed class RegistroFalso<T> : ILogger<T>
{
    public List<string> Mensajes { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Mensajes.Add(formatter(state, exception));
}
