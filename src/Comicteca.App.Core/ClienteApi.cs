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

    /// <summary>Página de «Mi colección» derivada de las asociaciones de la cuenta.</summary>
    public async Task<PaginaDeMiColeccionDto> ListarMiColeccionAsync(
        int pagina = 1,
        string? texto = null,
        string? editorial = null,
        CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Get,
            ApiRutas.MiColeccion(pagina, texto, editorial),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.PaginaDeMiColeccionDto,
            ct) ?? PaginaDeMiColeccionDto.Vacia;
    }

    /// <summary>Obra y editorial con todas sus fichas y los estados de la cuenta.</summary>
    public async Task<ObraMiColeccionDto?> ObtenerObraMiColeccionAsync(
        Guid obraId,
        string editorial,
        CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(
                HttpMethod.Get,
                ApiRutas.ObraMiColeccion(obraId, editorial),
                null,
                ct);
            return await respuesta.Content.ReadFromJsonAsync(
                ContextoJson.Default.ObraMiColeccionDto,
                ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            return null;
        }
    }

    /// <summary>Cuenta con una ficha del catálogo: elimina la asociación si ambas marcas quedan falsas.</summary>
    public async Task<EstadoCuentaDto> GuardarEstadoCuentaAsync(
        Guid fichaId,
        bool tengo,
        bool leido,
        CancellationToken ct = default)
    {
        using var contenido = JsonContent.Create(
            new PeticionEstadoCuenta(tengo, leido),
            ContextoJson.Default.PeticionEstadoCuenta,
            TipoJson);
        using var respuesta = await EnviarAsync(
            HttpMethod.Put,
            ApiRutas.CuentaFichaEstado(fichaId),
            contenido,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.EstadoCuentaDto,
            ct) ?? throw new ErrorApiException(500, "La API no devolvió los estados de la ficha.");
    }

    /// <summary>Ficha del catálogo encontrada por EAN/ISBN; <c>null</c> si no está.</summary>
    public async Task<FichaConEstadoDto?> BuscarFichaPorCodigoAsync(
        string codigo,
        CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(
                HttpMethod.Get,
                ApiRutas.CatalogoPorCodigo(codigo),
                null,
                ct);
            return await respuesta.Content.ReadFromJsonAsync(
                ContextoJson.Default.FichaConEstadoDto,
                ct);
        }
        catch (ErrorApiException ex) when (ex.Estado == 404)
        {
            return null;
        }
    }

    public async Task<FilaCuarentenaDto[]> ListarCuarentenaAsync(CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Get, ApiRutas.Cuarentena, null, ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.FilaCuarentenaDtoArray,
            ct) ?? [];
    }

    /// <summary>Página de fichas del catálogo filtrada y paginada por la API.</summary>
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

    /// <summary>Alta manual de una ficha del catálogo.</summary>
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

    /// <summary>Corrección manual de una ficha del catálogo existente.</summary>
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

    /// <summary>Baja de una ficha del catálogo si ninguna referencia heredada la bloquea.</summary>
    public async Task BorrarFichaBibliotecaAsync(Guid id, CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Delete, ApiRutas.BibliotecaFicha(id), null, ct);
    }

    /// <summary>Importa un CSV de fichas del catálogo; el lote entra entero o no escribe nada.</summary>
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

    /// <summary>Fuentes externas configuradas con su estado persistido.</summary>
    public async Task<FuenteExternaDto[]> ListarFuentesAsync(CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(HttpMethod.Get, ApiRutas.Fuentes, null, ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.FuenteExternaDtoArray,
            ct) ?? [];
    }

    /// <summary>Lanza la sincronización manual de una fuente o de todas las activas.</summary>
    public async Task<ResultadoSincronizacionDto> SincronizarFuentesAsync(
        string? alias = null,
        CancellationToken ct = default)
    {
        using var contenido = JsonContent.Create(
            new PeticionSincronizarFuente(alias),
            ContextoJson.Default.PeticionSincronizarFuente,
            TipoJson);
        using var respuesta = await EnviarAsync(
            HttpMethod.Post,
            ApiRutas.FuentesSincronizar,
            contenido,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.ResultadoSincronizacionDto,
            ct) ?? new ResultadoSincronizacionDto([]);
    }

    /// <summary>Últimas ejecuciones de sincronización, opcionalmente por alias.</summary>
    public async Task<EjecucionSincronizacionDto[]> ListarEjecucionesFuentesAsync(
        string? alias = null,
        int? limite = null,
        CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Get,
            ApiRutas.FuentesEjecuciones(alias, limite),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.EjecucionSincronizacionDtoArray,
            ct) ?? [];
    }

    /// <summary>Conflictos de sincronización; por defecto, los pendientes.</summary>
    public async Task<ConflictoSincronizacionDto[]> ListarConflictosFuentesAsync(
        string? estado = null,
        CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Get,
            ApiRutas.FuentesConflictos(estado),
            null,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.ConflictoSincronizacionDtoArray,
            ct) ?? [];
    }

    /// <summary>Resuelve un conflicto pendiente con la acción indicada.</summary>
    public async Task<ConflictoSincronizacionDto> ResolverConflictoFuenteAsync(
        Guid id,
        string accion,
        Guid? fichaId = null,
        CancellationToken ct = default)
    {
        using var contenido = JsonContent.Create(
            new PeticionResolverConflicto(accion, fichaId),
            ContextoJson.Default.PeticionResolverConflicto,
            TipoJson);
        using var respuesta = await EnviarAsync(
            HttpMethod.Post,
            ApiRutas.FuentesResolverConflicto(id),
            contenido,
            ct);
        return await respuesta.Content.ReadFromJsonAsync(
            ContextoJson.Default.ConflictoSincronizacionDto,
            ct) ?? throw new ErrorApiException(500, "La API no devolvió el conflicto resuelto.");
    }

    /// <summary>Retira un mapeo externo de una ficha.</summary>
    public async Task RetirarMapeoFuenteAsync(Guid id, CancellationToken ct = default)
    {
        using var respuesta = await EnviarAsync(
            HttpMethod.Delete,
            ApiRutas.FuentesMapeo(id),
            null,
            ct);
    }

    /// <summary>Procedencia de una ficha; <c>null</c> si la ficha no existe.</summary>
    public async Task<ProcedenciaFichaDto?> ObtenerProcedenciaAsync(
        Guid fichaId,
        CancellationToken ct = default)
    {
        try
        {
            using var respuesta = await EnviarAsync(
                HttpMethod.Get,
                ApiRutas.BibliotecaProcedencia(fichaId),
                null,
                ct);
            return await respuesta.Content.ReadFromJsonAsync(
                ContextoJson.Default.ProcedenciaFichaDto,
                ct);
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
        ?? throw new ErrorApiException(500, "La API no devolvió la ficha del catálogo.");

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
