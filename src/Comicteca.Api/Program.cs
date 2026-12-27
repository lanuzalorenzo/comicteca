using Comicteca.Api;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Cliente = Comicteca.Client;
using Comicteca.Infrastructure.SqlServer;
using LL.Hosting;
using LL.Observabilidad;
using LL.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// La traza W3C viaja en el alcance de cada línea: el traceId de una petición
// se cruza con el registro del servidor sin añadir campos a mano.
builder.Logging.Configure(opciones =>
{
    opciones.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId;
});

// Fuente y medidor propios: la API no comparte los nombres de la cola de eventos.
const string nombreDeLaFuente = "ComictecaApi";
builder.Services.AddObservabilidad(opciones => opciones.NombreDeLaFuente = nombreDeLaFuente);

// Exportador de Azure Monitor solo cuando hay connection string: sin ella la API
// arranca igual y la fuente y el medidor quedan listos para un colector.
TelemetriaDeAzure.Agregar(builder.Services, builder.Configuration, nombreDeLaFuente);

// Kestrel aplica el mismo tope a los cuerpos sin Content-Length; el middleware
// de UseLimiteDeCuerpo fija el límite por ruta y cubre también el servidor de
// pruebas. El valor global es el mayor de los límites conocidos.
builder.WebHost.ConfigureKestrel(opciones =>
    opciones.Limits.MaxRequestBodySize = LimiteDeCuerpo.BytesMaximos);

var usarSqlServer = ConfiguracionDatos.UsaSqlServer(builder.Configuration["Datos:Proveedor"]);
var cadena = ConfiguracionDatos.Cadena(builder.Configuration.GetConnectionString("Comicteca"), usarSqlServer);
var cadenaMigraciones = ConfiguracionDatos.CadenaMigraciones(
    builder.Configuration.GetConnectionString("ComictecaMigraciones"),
    usarSqlServer) ?? cadena;

builder.Services.AddDbContext<ComictecaDbContext>((proveedor, opciones) =>
{
    if (usarSqlServer)
    {
        opciones.UsarSqlServer(cadena);
    }
    else
    {
        opciones.UseSqlite(cadena);
    }

    // El interceptor necesita la sesión de la petición, así que se resuelve por ámbito y no
    // con una instancia fija: la cuenta cambia con cada escritura.
    opciones.AddInterceptors(proveedor.GetRequiredService<AuditoriaInterceptor>());
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IIdentidadDeLaEscritura, IdentidadDeLaPeticion>();
builder.Services.AddScoped<AuditoriaInterceptor>();
builder.Services.AddScoped<IMiColeccionReader, EfMiColeccionReader>();
builder.Services.AddScoped<IEstadoCuentaWriter, EfEstadoCuentaWriter>();
builder.Services.AddScoped<IBibliotecaReader, EfBibliotecaReader>();
builder.Services.AddScoped<IMantenimientoBiblioteca, EfMantenimientoBiblioteca>();
builder.Services.AddScoped<IAuditoriaReader, EfAuditoriaReader>();
builder.Services.AddScoped<IConciliacionColeccion, EfConciliacionColeccion>();
builder.Services.AddScoped<ICuarentenaReader, EfCuarentenaReader>();
builder.Services.AddScoped<IFuentesAdminReader, EfFuentesAdminReader>();
builder.Services.AddScoped<ISincronizacionCatalogo, EfCatalogoSincronizacion>();
builder.Services.AddSingleton<INormalizadorCodigo, NormalizadorCodigoApi>();
builder.Services.AddSingleton<IConfiguracionFuentes>(_ =>
    ConfiguracionFuentesApi.Cargar(builder.Configuration));
builder.Services.AddSingleton<IAdaptadorFuente, ApiJsonAdaptadorFuente>();
builder.Services.AddSingleton<IAdaptadorFuente, FeedJsonAdaptadorFuente>();
builder.Services.AddSingleton<IAdaptadorFuente, SitemapProductoAdaptadorFuente>();
builder.Services.AddSingleton<IAdaptadorFuente, CalendarioHtmlAdaptadorFuente>();
builder.Services.AddSingleton<IDescargadorFuente>(_ =>
{
    var manejador = new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
    };
    var cliente = new HttpClient(manejador)
    {
        Timeout = TimeSpan.FromSeconds(30),
    };
    return new HttpDescargadorFuente(cliente);
});
builder.Services.AddScoped<RegistroDeEscrituras>();

builder.Services.AddOpenApi();
builder.Services.AddApiProblemDetails();
builder.Services.AddApiHealthChecks();
builder.Services.AddDenyByDefaultCors(builder.Configuration);
builder.Services.AgregarAutenticacionDeUnaCuenta(builder.Configuration);
builder.Services.AddRemoteIpRateLimiting(opciones =>
{
    var cupo = builder.Configuration.GetValue<int?>("Limites:PermitLimit");
    if (cupo is > 0)
    {
        opciones.PermitLimit = cupo.Value;
    }
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// El orden importa: las cabeceras se escriben cuando empieza la respuesta y el
// manejador de excepciones va antes que el resto del pipeline. El limitador va
// antes que el tope de cuerpo para que un cuerpo grande también cuente en la
// cuota; CORS, antes que ambos, para que el 413 y el 429 lleguen al navegador.
// La CSP del servicio es restrictiva: sus respuestas son JSON y no deben cargar
// nada. La web tiene la suya, más amplia, en `docker/cabeceras.conf` y, con
// TLS delante, en `docker/cabeceras.prod.conf`.
var cabeceras = new SecurityHeadersOptions
{
    Csp = ContentSecurityPolicy.DenyAll(),
};
cabeceras.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
app.UseSecurityHeaders(cabeceras);
app.UseApiProblemDetails();
app.UseCors("ApiCors");
app.UseRateLimiter();
app.UseLimiteDeCuerpo();

app.UseAuthentication();
app.UseAuthorization();

app.MapApiHealthChecks().DisableRateLimiting().AllowAnonymous();

app.MapGet("/api/mi-coleccion", async (
    int? pagina,
    int? porPagina,
    string? texto,
    string? editorial,
    IMiColeccionReader lector,
    IIdentidadDeLaEscritura identidad,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarAsync(
        identidad.Cuenta!,
        ConsultaMiColeccion.Crear(pagina, porPagina, texto, editorial),
        cancellationToken)));

app.MapGet("/api/mi-coleccion/{obraId:guid}", async Task<Results<Ok<ObraMiColeccionDto>, NotFound, ValidationProblem>> (
    Guid obraId,
    string? editorial,
    IMiColeccionReader lector,
    IIdentidadDeLaEscritura identidad,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(editorial))
    {
        return TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["editorial"] = ["La editorial es obligatoria para abrir la obra en «Mi colección»."],
        });
    }

    var obra = await lector.ObtenerObraAsync(identidad.Cuenta!, obraId, editorial, cancellationToken);
    return obra is null ? TypedResults.NotFound() : TypedResults.Ok(obra);
}).ProducesValidationProblem();

app.MapGet("/api/catalogo/por-codigo/{codigo}", async Task<Results<Ok<FichaConEstadoDto>, NotFound, ValidationProblem>> (
    string codigo,
    IMiColeccionReader lector,
    IIdentidadDeLaEscritura identidad,
    CancellationToken cancellationToken) =>
{
    var normalizado = Cliente.Validacion.NormalizarCodigo(codigo);
    if (!normalizado.EsValido)
    {
        return TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["codigo"] = [normalizado.Error!],
        });
    }

    var ficha = await lector.BuscarPorCodigoAsync(
        identidad.Cuenta!,
        normalizado.Codigo!,
        cancellationToken);
    return ficha is null ? TypedResults.NotFound() : TypedResults.Ok(ficha);
}).ProducesValidationProblem();

app.MapPut("/api/cuenta/fichas/{id:guid}/estado", async Task<Results<Ok<EstadoCuentaDto>, NotFound, ValidationProblem>> (
    Guid id,
    PeticionEstadoCuenta peticion,
    IEstadoCuentaWriter escritor,
    IIdentidadDeLaEscritura identidad,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);
    if (peticion.CamposExtra is { Count: > 0 })
    {
        var campos = string.Join(", ", peticion.CamposExtra.Keys.Order(StringComparer.Ordinal));
        errores["campos"] =
        [
            $"El estado de la ficha solo admite tengo y leido; no se admiten: {campos}."
        ];
    }

    if (peticion.Tengo is null)
    {
        errores["tengo"] = ["El estado «Tengo» es obligatorio."];
    }

    if (peticion.Leido is null)
    {
        errores["leido"] = ["El estado «Leído» es obligatorio."];
    }

    if (errores.Count > 0)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var estado = await escritor.GuardarAsync(
        identidad.Cuenta!,
        id,
        peticion.Tengo!.Value,
        peticion.Leido!.Value,
        cancellationToken);
    if (estado is null)
    {
        return TypedResults.NotFound();
    }

    registroEscrituras.EstadoDeCuentaGuardado(id);
    return TypedResults.Ok(estado);
}).ProducesValidationProblem();

app.MapGet("/api/biblioteca/fichas", async Task<Results<Ok<PaginaDeFichasBibliotecaDto>, NotFound, ValidationProblem>> (
    string? codigo,
    string? titulo,
    string? coleccion,
    string? editorial,
    int? numero,
    int? pagina,
    int? porPagina,
    IBibliotecaReader lector,
    CancellationToken cancellationToken) =>
{
    var (consulta, errores) = ConsultaDeBibliotecaApi.Crear(
        pagina, porPagina, codigo, titulo, coleccion, editorial, numero);
    if (consulta is null)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var resultado = await lector.BuscarConExistenciaAsync(consulta, cancellationToken);
    if (consulta.Codigo is not null &&
        resultado.Pagina.Total == 0 &&
        !resultado.ExisteCodigo)
    {
        return TypedResults.NotFound();
    }

    return TypedResults.Ok(resultado.Pagina);
}).ProducesValidationProblem();

app.MapGet("/api/biblioteca/fichas/{id:guid}", async Task<Results<Ok<FichaBibliotecaDto>, NotFound>> (
    Guid id,
    IBibliotecaReader lector,
    CancellationToken cancellationToken) =>
{
    var ficha = await lector.ObtenerAsync(id, cancellationToken);
    return ficha is null ? TypedResults.NotFound() : TypedResults.Ok(ficha);
});

app.MapPost("/api/biblioteca/fichas", async Task<Results<Created<FichaBibliotecaDto>, ValidationProblem, Conflict<RespuestaConflicto>>> (
    PeticionFichaBiblioteca peticion,
    IMantenimientoBiblioteca mantenimiento,
    CancellationToken cancellationToken) =>
{
    var (entrada, errores) = MantenimientoBibliotecaApi.PrepararFicha(peticion);
    if (entrada is null)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var resultado = await mantenimiento.CrearFichaAsync(entrada, cancellationToken);
    return resultado.Estado switch
    {
        EstadoFichaBiblioteca.Guardada =>
            TypedResults.Created($"/api/biblioteca/fichas/{resultado.Ficha!.Id}", resultado.Ficha),
        EstadoFichaBiblioteca.Conflicto =>
            TypedResults.Conflict(new RespuestaConflicto(resultado.Errores[0].Motivo)),
        _ => TypedResults.ValidationProblem(MantenimientoBibliotecaApi.AErrores(resultado.Errores)),
    };
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapPut("/api/biblioteca/fichas/{id:guid}", async Task<Results<Ok<FichaBibliotecaDto>, NotFound, ValidationProblem, Conflict<RespuestaConflicto>>> (
    Guid id,
    PeticionFichaBiblioteca peticion,
    IMantenimientoBiblioteca mantenimiento,
    CancellationToken cancellationToken) =>
{
    var (entrada, errores) = MantenimientoBibliotecaApi.PrepararFicha(peticion);
    if (entrada is null)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var resultado = await mantenimiento.ActualizarFichaAsync(id, entrada, cancellationToken);
    return resultado.Estado switch
    {
        EstadoFichaBiblioteca.Guardada => TypedResults.Ok(resultado.Ficha),
        EstadoFichaBiblioteca.NoEncontrada => TypedResults.NotFound(),
        EstadoFichaBiblioteca.Conflicto =>
            TypedResults.Conflict(new RespuestaConflicto(resultado.Errores[0].Motivo)),
        _ => TypedResults.ValidationProblem(MantenimientoBibliotecaApi.AErrores(resultado.Errores)),
    };
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapDelete("/api/biblioteca/fichas/{id:guid}", async Task<Results<NoContent, NotFound, Conflict<RespuestaConflicto>>> (
    Guid id,
    IMantenimientoBiblioteca mantenimiento,
    CancellationToken cancellationToken) =>
{
    var resultado = await mantenimiento.BorrarFichaAsync(id, cancellationToken);
    return resultado switch
    {
        EstadoBorradoFicha.Borrada => TypedResults.NoContent(),
        EstadoBorradoFicha.NoEncontrada => TypedResults.NotFound(),
        _ => TypedResults.Conflict(
            new RespuestaConflicto("La ficha está vinculada a un tomo heredado y no se puede borrar.")),
    };
});

app.MapPost("/api/biblioteca/importacion", async Task<Results<Ok<Cliente.ResultadoImportacionBibliotecaDto>, ValidationProblem>> (
    HttpRequest request,
    IMantenimientoBiblioteca mantenimiento,
    CancellationToken cancellationToken) =>
{
    var (contenidoCsv, erroresPeticion) = await PeticionCsvApi.LeerAsync(
        request,
        "importación",
        cancellationToken);
    if (erroresPeticion.Count > 0)
    {
        return TypedResults.ValidationProblem(erroresPeticion);
    }

    var (filas, erroresCsv) = MantenimientoBibliotecaApi.PrepararImportacion(contenidoCsv);
    if (filas is null)
    {
        return TypedResults.ValidationProblem(erroresCsv);
    }

    var resultado = await mantenimiento.ImportarAsync(filas, cancellationToken);
    if (!resultado.Importada)
    {
        return TypedResults.ValidationProblem(MantenimientoBibliotecaApi.AErrores(resultado.Errores));
    }

    return TypedResults.Ok(new Cliente.ResultadoImportacionBibliotecaDto(
        true,
        resultado.Creadas,
        resultado.Corregidas,
        resultado.Errores
            .Select(error => new Cliente.ErrorImportacionBibliotecaDto(error.Fila, error.Campo, error.Motivo))
            .ToArray()));
}).ProducesValidationProblem();

app.MapPost("/api/conciliacion", async Task<Results<Ok<ResultadoConciliacion>, ValidationProblem>> (
    HttpRequest request,
    IConciliacionColeccion conciliacion,
    CancellationToken cancellationToken) =>
{
    var (contenidoCsv, erroresPeticion) = await ConciliacionApi.LeerPeticionAsync(request, cancellationToken);
    if (erroresPeticion.Count > 0)
    {
        return TypedResults.ValidationProblem(erroresPeticion);
    }

    var (filas, erroresCsv) = ConciliacionApi.PrepararFilas(contenidoCsv);
    if (filas is null)
    {
        return TypedResults.ValidationProblem(erroresCsv);
    }

    var resultado = await conciliacion.ConciliarAsync(filas, cancellationToken);
    return resultado.Aplicada
        ? TypedResults.Ok(resultado)
        : ConciliacionApi.AProblema(resultado.Errores);
}).ProducesValidationProblem();

app.MapGet("/api/fuentes", async (
    IFuentesAdminReader lector,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarFuentesAsync(cancellationToken)));

app.MapPost("/api/fuentes/sincronizar", async Task<Results<Ok<ResultadoSincronizacionFuentes>, NotFound, ValidationProblem>> (
    PeticionSincronizarFuente peticion,
    ISincronizacionCatalogo sincronizacion,
    CancellationToken cancellationToken) =>
{
    var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);
    if (peticion.CamposExtra is { Count: > 0 })
    {
        var campos = string.Join(", ", peticion.CamposExtra.Keys.Order(StringComparer.Ordinal));
        errores["campos"] = [$"La sincronización solo admite alias; no se admiten: {campos}."];
    }

    if (errores.Count > 0)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var resultado = await sincronizacion.SincronizarAsync(peticion.Alias, cancellationToken);
    return resultado.Estado switch
    {
        EstadoSolicitudSincronizacion.Ejecutada =>
            TypedResults.Ok(new ResultadoSincronizacionFuentes(resultado.Ejecuciones.ToArray())),
        EstadoSolicitudSincronizacion.FuenteNoEncontrada => TypedResults.NotFound(),
        _ => TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["fuentes"] = ["No hay fuentes externas activas configuradas."],
        }),
    };
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapGet("/api/fuentes/ejecuciones", async (
    string? alias,
    int? limite,
    IFuentesAdminReader lector,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarEjecucionesAsync(alias, limite ?? 20, cancellationToken)));

app.MapGet("/api/fuentes/conflictos", async Task<Results<Ok<IReadOnlyList<ConflictoSincronizacionDto>>, ValidationProblem>> (
    string? estado,
    IFuentesAdminReader lector,
    CancellationToken cancellationToken) =>
{
    var texto = estado?.Trim();
    EstadoConflictoSincronizacion? filtro;
    if (string.IsNullOrEmpty(texto) ||
        string.Equals(texto, "pendiente", StringComparison.OrdinalIgnoreCase))
    {
        filtro = EstadoConflictoSincronizacion.Pendiente;
    }
    else if (string.Equals(texto, "todos", StringComparison.OrdinalIgnoreCase))
    {
        filtro = null;
    }
    else
    {
        filtro = ProcedenciaTextos.ParsearEstadoConflicto(texto);
        if (filtro is null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["estado"] = ["El estado debe ser pendiente, aplicado, descartado o todos."],
            });
        }
    }

    return TypedResults.Ok(await lector.ListarConflictosAsync(filtro, cancellationToken));
}).ProducesValidationProblem();

app.MapPost("/api/fuentes/conflictos/{id:guid}/resolver", async Task<Results<Ok<ConflictoSincronizacionDto>, NotFound, ValidationProblem, Conflict<RespuestaConflicto>>> (
    Guid id,
    PeticionResolverConflicto peticion,
    ISincronizacionCatalogo sincronizacion,
    CancellationToken cancellationToken) =>
{
    var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);
    if (peticion.CamposExtra is { Count: > 0 })
    {
        var campos = string.Join(", ", peticion.CamposExtra.Keys.Order(StringComparer.Ordinal));
        errores["campos"] = [$"La resolución solo admite accion y fichaId; no se admiten: {campos}."];
    }

    AccionConflicto? accion = null;
    if (string.IsNullOrWhiteSpace(peticion.Accion))
    {
        errores["accion"] = ["La acción es obligatoria."];
    }
    else
    {
        accion = ProcedenciaTextos.ParsearAccion(peticion.Accion);
        if (accion is null)
        {
            errores["accion"] = ["La acción debe ser aplicar, descartar, vincular o crear."];
        }
    }

    if (errores.Count > 0)
    {
        return TypedResults.ValidationProblem(errores);
    }

    var resultado = await sincronizacion.ResolverConflictoAsync(
        id,
        accion!.Value,
        peticion.FichaId,
        cancellationToken);
    return resultado.Estado switch
    {
        EstadoResolucionConflicto.Resuelto => TypedResults.Ok(resultado.Conflicto!),
        EstadoResolucionConflicto.NoEncontrado => TypedResults.NotFound(),
        EstadoResolucionConflicto.Conflicto => TypedResults.Conflict(
            new RespuestaConflicto(resultado.Mensaje ?? "El conflicto no se pudo resolver.")),
        _ => TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["conflicto"] = [resultado.Mensaje ?? "La resolución del conflicto no es válida."],
        }),
    };
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapDelete("/api/fuentes/mapeos/{id:guid}", async Task<Results<NoContent, NotFound>> (
    Guid id,
    ISincronizacionCatalogo sincronizacion,
    CancellationToken cancellationToken) =>
{
    var retirado = await sincronizacion.RetirarMapeoAsync(id, cancellationToken);
    return retirado ? TypedResults.NoContent() : TypedResults.NotFound();
});

app.MapGet("/api/biblioteca/fichas/{id:guid}/procedencia", async Task<Results<Ok<ProcedenciaFichaDto>, NotFound>> (
    Guid id,
    IFuentesAdminReader lector,
    CancellationToken cancellationToken) =>
{
    var procedencia = await lector.ObtenerProcedenciaAsync(id, cancellationToken);
    return procedencia is null ? TypedResults.NotFound() : TypedResults.Ok(procedencia);
});

app.MapGet("/api/cuarentena", async (
    ICuarentenaReader lector,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarAsync(cancellationToken)));

// El rastro que escribe el interceptor: de la más reciente a la más antigua, con tope. Pedir de
// más no es un error; se recorta.
app.MapGet("/api/auditoria", async (int? limite, IAuditoriaReader lector, CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarAsync(ConsultaDeAuditoria.Recortar(limite), cancellationToken)));

// El esquema se aplica con la cadena de las migraciones, fuera del contexto del
// servicio: en SQL Server ese usuario tiene DDL y el de la aplicación no.
await Migraciones.AplicarAsync(cadenaMigraciones, usarSqlServer);

using (var ambito = app.Services.CreateScope())
{
    var db = ambito.ServiceProvider.GetRequiredService<ComictecaDbContext>();

    var rutaCsv = builder.Configuration["Datos:RutaCsv"]
        ?? Path.Combine(AppContext.BaseDirectory, "data", "coleccion.csv");
    var cuentaPermitida = builder.Configuration["Autenticacion:CuentaPermitida"];
    await CsvSeeder.SembrarAsync(db, rutaCsv, cuentaPermitida);
    await RecuperacionDeColeccionHeredada.RecuperarAsync(db);
    if (!string.IsNullOrWhiteSpace(cuentaPermitida))
    {
        await ReclamacionDeCuenta.ReclamarAsync(db, cuentaPermitida);
    }
}

app.Run();

public partial class Program;
