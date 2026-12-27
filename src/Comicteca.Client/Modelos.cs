using System.Text.Json.Serialization;

namespace Comicteca.Client;

/// <summary>Ficha del catálogo con los dos estados de la cuenta.</summary>
public sealed record FichaConEstadoDto(
    Guid Id,
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan,
    bool Tengo,
    bool Leido);

/// <summary>Grupo de «Mi colección»: una obra y una editorial con sus recuentos.</summary>
public sealed record GrupoMiColeccionDto(
    Guid ObraId,
    string Titulo,
    string Editorial,
    int Tengo,
    int Leido,
    int Total);

/// <summary>Una página de «Mi colección» derivada de las asociaciones de la cuenta.</summary>
public sealed record PaginaDeMiColeccionDto(
    GrupoMiColeccionDto[] Grupos,
    int Pagina,
    int PorPagina,
    int Total,
    int TotalTengo,
    int TotalLeido,
    string[] Editoriales)
{
    public static PaginaDeMiColeccionDto Vacia { get; } =
        new([], 1, Listado.PorPagina, 0, 0, 0, []);
}

/// <summary>Detalle de una obra y editorial con todas las fichas del catálogo y sus estados.</summary>
public sealed record ObraMiColeccionDto(
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    FichaConEstadoDto[] Fichas);

/// <summary>Estados actuales de una ficha para la cuenta.</summary>
public sealed record EstadoCuentaDto(bool Tengo, bool Leido);

/// <summary>Petición de cambio de los estados «Tengo» y «Leído» de una ficha.</summary>
public sealed record PeticionEstadoCuenta(bool Tengo, bool Leido);

/// <summary>
/// Fila en cuarentena tal y como la devuelve la API: datos heredados en solo
/// lectura, el código EAN/ISBN si lo traía y la marca fija «sin conciliar».
/// No es una ficha de Biblioteca ni un tomo de la colección.
/// </summary>
public sealed record FilaCuarentenaDto(
    Guid Id,
    string Serie,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? Codigo,
    string Marca);

/// <summary>
/// Metadatos de serialización generados en compilación. La web y el cliente
/// Android comparten el mismo contrato; el trimming de Android no puede
/// romper un tipo que ya está resuelto en el binario.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PaginaDeMiColeccionDto))]
[JsonSerializable(typeof(GrupoMiColeccionDto[]))]
[JsonSerializable(typeof(ObraMiColeccionDto))]
[JsonSerializable(typeof(FichaConEstadoDto))]
[JsonSerializable(typeof(FichaConEstadoDto[]))]
[JsonSerializable(typeof(EstadoCuentaDto))]
[JsonSerializable(typeof(PeticionEstadoCuenta))]
[JsonSerializable(typeof(FilaCuarentenaDto[]))]
[JsonSerializable(typeof(FichaBibliotecaDto))]
[JsonSerializable(typeof(FichaBibliotecaDto[]))]
[JsonSerializable(typeof(PaginaDeFichasBibliotecaDto))]
[JsonSerializable(typeof(PeticionFichaBiblioteca))]
[JsonSerializable(typeof(ErrorImportacionBibliotecaDto))]
[JsonSerializable(typeof(ErrorImportacionBibliotecaDto[]))]
[JsonSerializable(typeof(ResultadoImportacionBibliotecaDto))]
[JsonSerializable(typeof(FuenteExternaDto))]
[JsonSerializable(typeof(FuenteExternaDto[]))]
[JsonSerializable(typeof(EjecucionSincronizacionDto))]
[JsonSerializable(typeof(EjecucionSincronizacionDto[]))]
[JsonSerializable(typeof(ConflictoSincronizacionDto))]
[JsonSerializable(typeof(ConflictoSincronizacionDto[]))]
[JsonSerializable(typeof(MapeoExternoDto))]
[JsonSerializable(typeof(MapeoExternoDto[]))]
[JsonSerializable(typeof(ProcedenciaFichaDto))]
[JsonSerializable(typeof(ResultadoSincronizacionDto))]
[JsonSerializable(typeof(PeticionSincronizarFuente))]
[JsonSerializable(typeof(PeticionResolverConflicto))]
public partial class ContextoJson : JsonSerializerContext;
