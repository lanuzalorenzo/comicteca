using Comicteca.Api;
using Comicteca.Application;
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
builder.Services.AddScoped<ISerieReader, EfSerieReader>();
builder.Services.AddScoped<IBibliotecaReader, EfBibliotecaReader>();
builder.Services.AddScoped<IMantenimientoBiblioteca, EfMantenimientoBiblioteca>();
builder.Services.AddScoped<ISerieWriter, EfSerieWriter>();
builder.Services.AddScoped<IAuditoriaReader, EfAuditoriaReader>();
builder.Services.AddScoped<IConciliacionColeccion, EfConciliacionColeccion>();
builder.Services.AddScoped<ICuarentenaReader, EfCuarentenaReader>();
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

app.MapGet("/api/series", async (
    int? pagina,
    int? porPagina,
    string? texto,
    string? editorial,
    ISerieReader lector,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarAsync(
        ConsultaDeSeries.Crear(pagina, porPagina, texto, editorial),
        cancellationToken)));

app.MapGet("/api/series/{id:guid}", async Task<Results<Ok<SerieDto>, NotFound>> (
    Guid id,
    ISerieReader lector,
    CancellationToken cancellationToken) =>
{
    var serie = await lector.ObtenerAsync(id, cancellationToken);
    return serie is null ? TypedResults.NotFound() : TypedResults.Ok(serie);
});

app.MapGet("/api/tomos/por-codigo/{codigo}", async Task<Results<Ok<TomoPorCodigoDto>, NotFound, ValidationProblem>> (
    string codigo,
    ISerieReader lector,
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

    var encontrado = await lector.ObtenerPorCodigoAsync(normalizado.Codigo!, cancellationToken);
    return encontrado is null ? TypedResults.NotFound() : TypedResults.Ok(encontrado);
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
            new RespuestaConflicto("La ficha está vinculada a un tomo de la colección y no se puede borrar.")),
    };
});

app.MapPost("/api/biblioteca/fichas/{id:guid}/coleccion", async Task<Results<Created<Cliente.ResultadoAltaBibliotecaDto>, NotFound, Conflict<RespuestaConflicto>>> (
    Guid id,
    ISerieWriter escritor,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    var resultado = await escritor.AgregarTomoDeFichaAsync(id, cancellationToken);
    if (resultado.Estado == EstadoAltaTomo.NoEncontrado)
    {
        return TypedResults.NotFound();
    }

    if (resultado.Estado == EstadoAltaTomo.FichaDuplicada)
    {
        return TypedResults.Conflict(
            new RespuestaConflicto("La ficha de Biblioteca ya está vinculada a otro tomo de la colección."));
    }

    if (resultado.Estado == EstadoAltaTomo.CodigoDuplicado)
    {
        return TypedResults.Conflict(
            new RespuestaConflicto("El código EAN de la ficha ya está vinculado a otro tomo de la colección."));
    }

    var serieId = resultado.SerieId!.Value;
    var tomoId = resultado.Id!.Value;
    registroEscrituras.TomoCreado(serieId, tomoId);

    return TypedResults.Created(
        $"/api/series/{serieId}",
        new Cliente.ResultadoAltaBibliotecaDto(serieId, tomoId));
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

app.MapGet("/api/cuarentena", async (
    ICuarentenaReader lector,
    CancellationToken cancellationToken) =>
    Results.Ok(await lector.ListarAsync(cancellationToken)));

app.MapPost("/api/series", async Task<Results<Created<RespuestaCreada>, Conflict<RespuestaConflicto>>> (
    PeticionSerie peticion,
    ISerieWriter escritor,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    var id = await escritor.CrearSerieAsync(
        peticion.Titulo ?? string.Empty,
        peticion.Editorial ?? string.Empty,
        cancellationToken);

    if (id is null)
    {
        return TypedResults.Conflict(new RespuestaConflicto("Ya existe una serie con ese título y editorial."));
    }

    registroEscrituras.SerieCreada(id.Value);

    return TypedResults.Created($"/api/series/{id.Value}", new RespuestaCreada(id.Value));
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapDelete("/api/series/{id:guid}", async Task<Results<NoContent, NotFound>> (
    Guid id,
    ISerieWriter escritor,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    if (!await escritor.BorrarSerieAsync(id, cancellationToken))
    {
        return TypedResults.NotFound();
    }

    registroEscrituras.SerieBorrada(id);

    return TypedResults.NoContent();
});

app.MapPost("/api/series/{id:guid}/tomos", async Task<Results<Created<RespuestaCreada>, NotFound, Conflict<RespuestaConflicto>, ValidationProblem>> (
    Guid id,
    PeticionTomo peticion,
    ISerieWriter escritor,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    if (peticion.CamposExtra is { Count: > 0 })
    {
        var campos = string.Join(", ", peticion.CamposExtra.Keys.Order(StringComparer.Ordinal));
        return TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["campos"] =
            [
                $"El alta de un tomo solo admite fichaBibliotecaId; no se admiten: {campos}."
            ],
        });
    }

    if (peticion.FichaBibliotecaId is null)
    {
        return TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["fichaBibliotecaId"] = ["La ficha de Biblioteca es obligatoria."],
        });
    }

    var resultado = await escritor.AgregarTomoAsync(id, peticion.FichaBibliotecaId.Value, cancellationToken);
    if (resultado.Estado == EstadoAltaTomo.NoEncontrado)
    {
        return TypedResults.NotFound();
    }

    if (resultado.Estado == EstadoAltaTomo.FichaDuplicada)
    {
        return TypedResults.Conflict(
            new RespuestaConflicto("La ficha de Biblioteca ya está vinculada a otro tomo de la colección."));
    }

    if (resultado.Estado == EstadoAltaTomo.CodigoDuplicado)
    {
        return TypedResults.Conflict(
            new RespuestaConflicto("El código EAN de la ficha ya está vinculado a otro tomo de la colección."));
    }

    var tomoId = resultado.Id!.Value;
    registroEscrituras.TomoCreado(id, tomoId);

    return TypedResults.Created((string?)null, new RespuestaCreada(tomoId));
})
.AddEndpointFilter<ValidacionDeArgumentos>()
.ProducesValidationProblem();

app.MapDelete("/api/series/{id:guid}/tomos/{tomoId:guid}", async Task<Results<NoContent, NotFound>> (
    Guid id,
    Guid tomoId,
    ISerieWriter escritor,
    RegistroDeEscrituras registroEscrituras,
    CancellationToken cancellationToken) =>
{
    if (!await escritor.BorrarTomoAsync(id, tomoId, cancellationToken))
    {
        return TypedResults.NotFound();
    }

    registroEscrituras.TomoBorrado(id, tomoId);

    return TypedResults.NoContent();
});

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
    await CsvSeeder.SembrarAsync(db, rutaCsv);
}

app.Run();

public partial class Program;
