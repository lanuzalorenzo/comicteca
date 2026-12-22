using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Polly.Timeout;

namespace Comicteca.App.Core;

/// <summary>
/// Cliente de la API de Comicteca. No conoce MAUI, MSAL ni el almacén: recibe
/// un HttpClient ya configurado y devuelve DTOs o errores con mensaje.
/// </summary>
public sealed class ClienteApi(HttpClient http)
{
    private static readonly MediaTypeHeaderValue TipoJson = new("application/json");

    public async Task<PaginaDeSeriesDto> ListarAsync(
        int pagina = 1,
        string? texto = null,
        string? editorial = null,
        CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Get,
            ApiRutas.Listado(pagina, texto, editorial),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.PaginaDeSeriesDto,
            ct) ?? PaginaDeSeriesDto.Vacia;
    }

    public async Task<FilaCuarentenaDto[]> ListarCuarentenaAsync(CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Get, ApiRutas.Cuarentena, null, ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.FilaCuarentenaDtoArray,
            ct) ?? [];
    }

    /// <summary>Una serie por identificador; <c>null</c> si ya no existe.</summary>
    public async Task<SerieDto?> ObtenerSerieAsync(Guid id, CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(HttpMethod.Get, ApiRutas.Serie(id), null, ct);
            return await respuesta.Content.ReadFromJsonAsync(ContextoJson.Default.SerieDto, ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            return null;
        }
    }

    public async Task<Guid> CrearSerieAsync(string titulo, string editorial, CancellationToken ct = default)
    {
        using var contenido = JsonContent.Create(
            new PeticionSerie(titulo, editorial),
            ContextoJson.Default.PeticionSerie,
            TipoJson);

        using var respuesta = await EnviarAsync(HttpMethod.Post, ApiRutas.Series, contenido, ct);
        return await LeerCreadaAsync(respuesta, ct);
    }

    public async Task BorrarSerieAsync(Guid id, CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Delete, ApiRutas.Serie(id), null, ct);
    }

    public async Task<Guid> AgregarTomoAsync(Guid serieId, Guid fichaBibliotecaId, CancellationToken ct = default)
    {
        using var contenido = JsonContent.Create(
            new PeticionTomo(fichaBibliotecaId),
            ContextoJson.Default.PeticionTomo,
            TipoJson);

        using var respuesta = await EnviarAsync(HttpMethod.Post, ApiRutas.Tomos(serieId), contenido, ct);
        return await LeerCreadaAsync(respuesta, ct);
    }

    public async Task BorrarTomoAsync(Guid serieId, Guid tomoId, CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Delete, ApiRutas.Tomo(serieId, tomoId), null, ct);
    }

    private static async Task<Guid> LeerCreadaAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        var creada = await respuesta.Content.ReadFromJsonAsync(ContextoJson.Default.RespuestaCreada, ct);
        return creada?.Id ?? Guid.Empty;
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod metodo,
        string ruta,
        HttpContent? contenido,
        CancellationToken ct)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta) { Content = contenido };

        HttpResponseMessage respuesta;
        try
        {
            respuesta = await http.SendAsync(peticion, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Canceló quien llama: no es un error de la API.
            throw;
        }
        catch (TimeoutRejectedException ex)
        {
            throw new ErrorApiException(408, "La petición tardó demasiado. Inténtalo de nuevo.", ex);
        }
        catch (TaskCanceledException ex)
        {
            throw new ErrorApiException(408, "La petición tardó demasiado. Inténtalo de nuevo.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ErrorApiException(0, "No se pudo conectar con la API. Comprueba la conexión.", ex);
        }

        if (respuesta.IsSuccessStatusCode)
        {
            return respuesta;
        }

        if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
        {
            respuesta.Dispose();
            throw new SesionCaducadaException();
        }

        var mensaje = await LeerErrorAsync(respuesta, ct);
        var estado = (int)respuesta.StatusCode;
        respuesta.Dispose();
        throw new ErrorApiException(estado, mensaje);
    }

    /// <summary>Lee ProblemDetails sin exponer el cuerpo ni registrarlo.</summary>
    internal static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        try
        {
            var cuerpo = await respuesta.Content.ReadAsStringAsync(ct);
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;

            if (raiz.ValueKind == JsonValueKind.Object &&
                raiz.TryGetProperty("errors", out var errores) &&
                errores.ValueKind == JsonValueKind.Object)
            {
                var mensajes = errores
                    .EnumerateObject()
                    .SelectMany(propiedad => propiedad.Value.EnumerateArray())
                    .Select(mensaje => mensaje.GetString())
                    .Where(mensaje => !string.IsNullOrWhiteSpace(mensaje))
                    .ToArray();

                var texto = string.Join(" ", mensajes);
                if (texto.Length > 0)
                {
                    return texto;
                }
            }

            foreach (var propiedad in (string[])["mensaje", "detail", "title"])
            {
                if (raiz.ValueKind == JsonValueKind.Object &&
                    raiz.TryGetProperty(propiedad, out var valor) &&
                    valor.ValueKind == JsonValueKind.String)
                {
                    var texto = valor.GetString();
                    if (!string.IsNullOrWhiteSpace(texto))
                    {
                        return texto;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // El cuerpo no era JSON: se usa el código de estado.
        }

        return MensajePorDefecto(respuesta.StatusCode);
    }

    private static string MensajePorDefecto(HttpStatusCode estado) => estado switch
    {
        HttpStatusCode.Forbidden => "No tienes permiso para esta operación.",
        HttpStatusCode.NotFound => "El recurso ya no existe. Se ha actualizado la lista.",
        HttpStatusCode.TooManyRequests => "Demasiadas peticiones. Espera un momento.",
        >= HttpStatusCode.InternalServerError => $"La API ha fallado ({(int)estado}). Inténtalo de nuevo.",
        _ => $"Error {(int)estado}.",
    };
}
