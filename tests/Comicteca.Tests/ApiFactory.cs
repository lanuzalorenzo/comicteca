using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Comicteca.Api;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Comicteca.Tests;

public class ApiFactory : WebApplicationFactory<Program>
{
    public const string Token = "token-local-de-prueba-de-comicteca";
    public const string CuentaLocal = Autenticacion.CuentaLocal;

    public const string Authority = "https://login.test/tenant/v2.0";
    public const string Audience = "api://comicteca";
    public const string CuentaPermitida = "11111111-1111-1111-1111-111111111111";
    public const string OtraCuenta = "22222222-2222-2222-2222-222222222222";
    public const string ClienteWeb = "33333333-3333-3333-3333-333333333333";
    public const string ClienteAndroid = "55555555-5555-5555-5555-555555555555";
    public const string OtroCliente = "44444444-4444-4444-4444-444444444444";

    private readonly string _baseDatos = Path.Combine(Path.GetTempPath(), $"comicteca-{Guid.NewGuid():N}.db");
    private readonly string _csv = Path.Combine(Path.GetTempPath(), $"comicteca-{Guid.NewGuid():N}.csv");
    private readonly RSA _clave = RSA.Create(2048);

    protected virtual bool UsarEntraId => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // El código de producción no distingue entornos: solo cambia el modo de
        // autenticación y, en Entra ID, el emisor de prueba.
        builder.UseEnvironment("Production");
        if (UsarEntraId)
        {
            builder.UseSetting("Autenticacion:Modo", Autenticacion.ModoEntraId);
            builder.UseSetting("Autenticacion:Authority", Authority);
            builder.UseSetting("Autenticacion:Audience", Audience);
            builder.UseSetting("Autenticacion:CuentaPermitida", CuentaPermitida);
            builder.UseSetting("Autenticacion:ClientesPermitidos:0", ClienteWeb);
            builder.UseSetting("Autenticacion:ClientesPermitidos:1", ClienteAndroid);
        }
        else
        {
            builder.UseSetting("Autenticacion:TokenLocal", Token);
        }

        // Las migraciones van por su propia cadena, así que el arnés fija la
        // cadena y no sustituye el registro de EF: el camino es el de producción.
        builder.UseSetting("ConnectionStrings:Comicteca", $"Data Source={_baseDatos}");

        File.WriteAllText(
            _csv,
            "Serie,Editorial,Numero,Edicion,Leido\n" +
            "Serie A,Editorial X,1,Rústica,si\n" +
            "Serie A,Editorial X,2,Rústica,no\n" +
            "Serie B,Editorial Y,,,\n");

        builder.ConfigureAppConfiguration((_, configuracion) =>
        {
            configuracion.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Datos:RutaCsv"] = _csv,
                ["Cors:AllowedOrigins:0"] = "http://permitido.test"
            });
        });

        if (UsarEntraId)
        {
            builder.ConfigureTestServices(servicios =>
            {
                servicios.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, opciones =>
                {
                    // El camino de producción resuelve las claves y el emisor por
                    // JWKS; aquí se sustituyen por una clave de prueba, sin red.
                    opciones.Authority = string.Empty;
                    opciones.MetadataAddress = string.Empty;
                    opciones.ConfigurationManager = null;
                    opciones.TokenValidationParameters.IssuerSigningKey = new RsaSecurityKey(_clave);
                });
            });
        }
    }

    /// <summary>Cliente con la clave de acceso local válida.</summary>
    public HttpClient Cliente() => ConToken(Token);

    /// <summary>Crea una ficha de Biblioteca en la base temporal y devuelve su identificador.</summary>
    public async Task<Guid> CrearFichaBibliotecaAsync(
        int? numero = null,
        string? edicion = null,
        string? codigoEan = null,
        string? titulo = null,
        string? editorial = null)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);

        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, titulo ?? $"Obra {Guid.NewGuid():N}");
        var ficha = new FichaBiblioteca(
            Guid.NewGuid(),
            obra.Id,
            editorial ?? "Editorial Z",
            numero,
            edicion,
            codigoEan is null ? null : new CodigoEan(codigoEan));

        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        return ficha.Id;
    }

    /// <summary>
    /// Crea otra ficha de Biblioteca en la misma obra y editorial que una existente,
    /// para probar el detalle de obra con varias fichas del catálogo.
    /// </summary>
    public async Task<Guid> CrearFichaEnObraAsync(
        Guid fichaBaseId,
        int? numero = null,
        string? edicion = null,
        string? codigoEan = null)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);

        var baseFicha = await db.FichasBiblioteca.AsNoTracking()
            .SingleAsync(ficha => ficha.Id == fichaBaseId);
        var ficha = new FichaBiblioteca(
            Guid.NewGuid(),
            baseFicha.ObraId,
            baseFicha.Editorial,
            numero,
            edicion,
            codigoEan is null ? null : new CodigoEan(codigoEan));
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        return ficha.Id;
    }

    /// <summary>
    /// Inserta una asociación directamente en la base temporal, para probar
    /// aislamiento entre cuentas sin pasar por la API de una sola cuenta.
    /// </summary>
    public async Task CrearAsociacionAsync(Guid fichaId, string cuenta, bool tengo, bool leido)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        db.AsociacionesCuenta.Add(
            new AsociacionCuenta(Guid.NewGuid(), cuenta, fichaId, tengo, leido));
        await db.SaveChangesAsync();
    }

    /// <summary>Lee la asociación de una cuenta y una ficha en la base temporal.</summary>
    public async Task<AsociacionInstantanea?> LeerAsociacionAsync(Guid fichaId, string cuenta)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        var asociacion = await db.AsociacionesCuenta.AsNoTracking()
            .SingleOrDefaultAsync(otra => otra.FichaBibliotecaId == fichaId && otra.CuentaId == cuenta);
        return asociacion is null
            ? null
            : new AsociacionInstantanea(asociacion.CuentaId, asociacion.Tengo, asociacion.Leido);
    }

    /// <summary>Recuento de asociaciones de una ficha en todas las cuentas.</summary>
    public async Task<int> ContarAsociacionesAsync(Guid fichaId)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        return await db.AsociacionesCuenta.AsNoTracking()
            .CountAsync(asociacion => asociacion.FichaBibliotecaId == fichaId);
    }

    /// <summary>Recuento de fichas de Biblioteca y valores actuales de una ficha en la base temporal.</summary>
    public async Task<FichaBibliotecaInstantanea> LeerFichaBibliotecaAsync(Guid fichaId)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);

        var total = await db.FichasBiblioteca.AsNoTracking().CountAsync();
        var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == fichaId);
        return new FichaBibliotecaInstantanea(
            total,
            ficha.Id,
            ficha.ObraId,
            ficha.Editorial,
            ficha.Numero,
            ficha.Edicion,
            ficha.CodigoEan?.Valor);
    }

    /// <summary>
    /// Inserta una serie heredada y un tomo sin ficha con su número/edición
    /// heredados o código, como los conservados por la migración.
    /// </summary>
    public async Task<(Guid SerieId, Guid TomoId)> CrearSerieHeredadaConTomoAsync(
        string titulo,
        string editorial,
        string? codigoEan = null,
        int? numeroHeredado = null,
        string? edicionHeredada = null)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);

        var serieId = Guid.NewGuid();
        var tomoId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Series" ("Id", "Titulo", "Editorial")
            VALUES ({serieId}, {titulo}, {editorial});
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({tomoId}, {serieId}, NULL, {numeroHeredado}, {edicionHeredada}, {codigoEan});
            """);
        return (serieId, tomoId);
    }

    /// <summary>Lee el enlace y los campos heredados de un tomo de la base temporal.</summary>
    public async Task<TomoInstantanea> LeerTomoAsync(Guid tomoId)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        var tomo = await db.Tomos.AsNoTracking().SingleAsync(otro => otro.Id == tomoId);
        return new TomoInstantanea(
            tomo.Id,
            tomo.SerieId,
            tomo.FichaBibliotecaId,
            tomo.NumeroHeredado,
            tomo.EdicionHeredada,
            tomo.Codigo?.Valor);
    }

    /// <summary>Inserta una fila heredada de Tomo sin ficha, como las conservadas por la migración.</summary>
    public async Task<Guid> CrearTomoHeredadoConCodigoAsync(Guid serieId, string codigoEan)
    {
        _ = Services;

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_baseDatos}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);

        var tomoId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({tomoId}, {serieId}, NULL, NULL, NULL, {codigoEan});
            """);
        return tomoId;
    }

    /// <summary>Cliente sin cabecera Authorization.</summary>
    public HttpClient Anonimo() => base.CreateClient();

    /// <summary>Cliente con una cabecera Bearer; sin token queda anónimo.</summary>
    public HttpClient ConToken(string? token)
    {
        var cliente = base.CreateClient();
        if (token is not null)
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return cliente;
    }

    /// <summary>Token JWT de prueba; los parámetros permiten romper una regla a la vez.</summary>
    public string CrearToken(
        string cuenta,
        string? emisor = null,
        string? audiencia = null,
        string? cliente = ClienteWeb,
        DateTime? desde = null,
        DateTime? caduca = null,
        RSA? firmante = null)
    {
        var claims = new List<Claim> { new(Autenticacion.ClaimCuentaEntraId, cuenta) };
        if (cliente is not null)
        {
            claims.Add(new Claim(Autenticacion.ClaimCliente, cliente));
        }

        var token = new JwtSecurityToken(
            issuer: emisor ?? Authority,
            audience: audiencia ?? Audience,
            claims: claims,
            notBefore: desde ?? DateTime.UtcNow.AddMinutes(-1),
            expires: caduca ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new RsaSecurityKey(firmante ?? _clave),
                SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _clave.Dispose();
            File.Delete(_baseDatos);
            File.Delete(_csv);
        }
    }
}

/// <summary>Arnés de la API en modo Entra ID; el resto de pruebas usan el modo local.</summary>
public sealed class ApiFactoryEntra : ApiFactory
{
    protected override bool UsarEntraId => true;

    public HttpClient ClienteEntra() => ConToken(CrearToken(CuentaPermitida));
}

/// <summary>Valores observados de un tomo heredado o enlazado.</summary>
public sealed record TomoInstantanea(
    Guid Id,
    Guid SerieId,
    Guid? FichaBibliotecaId,
    int? NumeroHeredado,
    string? EdicionHeredada,
    string? Codigo);

/// <summary>Valores observados de una asociación de cuenta.</summary>
public sealed record AsociacionInstantanea(string CuentaId, bool Tengo, bool Leido);

/// <summary>Valores observados de una ficha de Biblioteca y recuento total de fichas.</summary>
public sealed record FichaBibliotecaInstantanea(
    int Total,
    Guid Id,
    Guid ObraId,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);
