using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

    /// <summary>Página de fichas de la Biblioteca filtrada y paginada por la API.</summary>
    public async Task<PaginaDeFichasBibliotecaDto> ListarBibliotecaAsync(
        ConsultaDeFichasBiblioteca consulta,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        using var respuesta = await EnviarAsync(
            HttpMethod.Get,
            ApiRutas.BibliotecaFichas(consulta),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.PaginaDeFichasBibliotecaDto,
            ct) ?? new PaginaDeFichasBibliotecaDto([], 1, Listado.PorPagina, 0);
    }

    /// <summary>Una ficha por identificador; <c>null</c> si ya no existe.</summary>
    public async Task<FichaBibliotecaDto?> ObtenerFichaBibliotecaAsync(Guid id, CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(HttpMethod.Get, ApiRutas.BibliotecaFicha(id), null, ct);
            return await respuesta.Content.ReadFromJsonAsync(ContextoJson.Default.FichaBibliotecaDto, ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            return null;
        }
    }

    /// <summary>Alta manual de una ficha de Biblioteca.</summary>
    public async Task<FichaBibliotecaDto> CrearFichaBibliotecaAsync(
        PeticionFichaBiblioteca peticion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        using var contenido = JsonContent.Create(
            peticion,
            ContextoJson.Default.PeticionFichaBiblioteca,
            TipoJson);

        using var respuesta = await EnviarAsync(HttpMethod.Post, ApiRutas.Biblioteca, contenido, ct);
        return await LeerFichaAsync(respuesta, ct);
    }

    /// <summary>Corrección manual de una ficha de Biblioteca existente.</summary>
    public async Task<FichaBibliotecaDto> ActualizarFichaBibliotecaAsync(
        Guid id,
        PeticionFichaBiblioteca peticion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        using var contenido = JsonContent.Create(
            peticion,
            ContextoJson.Default.PeticionFichaBiblioteca,
            TipoJson);

        using var respuesta = await EnviarAsync(
            HttpMethod.Put,
            ApiRutas.BibliotecaFicha(id),
            contenido,
            ct);
        return await LeerFichaAsync(respuesta, ct);
    }

    /// <summary>Baja de una ficha solo si ningún tomo de la colección la referencia.</summary>
    public async Task BorrarFichaBibliotecaAsync(Guid id, CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Delete, ApiRutas.BibliotecaFicha(id), null, ct);
    }

    /// <summary>Alta de un tomo en la colección desde una ficha existente.</summary>
    public async Task<ResultadoAltaBibliotecaDto> AgregarFichaAColeccionAsync(
        Guid fichaId,
        CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Post,
            ApiRutas.BibliotecaFichaColeccion(fichaId),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.ResultadoAltaBibliotecaDto,
            ct) ?? throw new ErrorApiException(500, "La API no devolvió el alta desde la Biblioteca.");
    }

    /// <summary>Importa un CSV de fichas; el lote entra entero o no escribe nada.</summary>
    public async Task<ResultadoImportacionBibliotecaDto> ImportarBibliotecaAsync(
        string csv,
        CancellationToken ct = default)
    {
        using var contenido = new StringContent(csv ?? string.Empty, Encoding.UTF8, "text/csv");
        using var respuesta = await EnviarAsync(
            HttpMethod.Post,
            ApiRutas.BibliotecaImportacion,
            contenido,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.ResultadoImportacionBibliotecaDto,
            ct) ?? new ResultadoImportacionBibliotecaDto(false, 0, 0, []);
    }

    /// <summary>Tomo de la colección encontrado por EAN/ISBN; <c>null</c> si no está.</summary>
    public async Task<TomoPorCodigoDto?> BuscarTomoPorCodigoAsync(
        string codigo,
        CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(
                HttpMethod.Get,
                ApiRutas.TomoPorCodigo(codigo),
                null,
                ct);
            return await respuesta.Content.ReadFromJsonAsync(ContextoJson.Default.TomoPorCodigoDto, ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            return null;
        }
    }

    private static async Task<FichaBibliotecaDto> LeerFichaAsync(
        HttpResponseMessage respuesta,
        CancellationToken ct) =>
        await respuesta.Content.ReadFromJsonAsync(ContextoJson.Default.FichaBibliotecaDto, ct)
        ?? throw new ErrorApiException(500, "La API no devolvió la ficha de Biblioteca.");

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

        var estado = (int)respuesta.StatusCode;
        var codigo = respuesta.StatusCode;
        Formato.ProblemaApi problema;
        try
        {
            problema = await Formato.LeerProblemaAsync(respuesta, ct);
        }
        finally
        {
            respuesta.Dispose();
        }

        throw new ErrorApiException(
            estado,
            problema.Mensaje ?? MensajePorDefecto(codigo),
            errores: problema.Errores);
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
