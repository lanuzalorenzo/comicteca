using System.Net;

namespace Comicteca.Client;

/// <summary>Ficha de Biblioteca con su contexto de obra y colección, en solo lectura.</summary>
public sealed record FichaBibliotecaDto(
    Guid Id,
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

/// <summary>Una página de resultados de la búsqueda de fichas de la Biblioteca.</summary>
public sealed record PaginaDeFichasBibliotecaDto(
    FichaBibliotecaDto[] Fichas,
    int Pagina,
    int PorPagina,
    int Total);

/// <summary>Alta o corrección manual de una ficha de Biblioteca.</summary>
public sealed record PeticionFichaBiblioteca(
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

/// <summary>Error de una importación o de una ficha, con fila y campo.</summary>
public sealed record ErrorImportacionBibliotecaDto(int Fila, string Campo, string Motivo);

/// <summary>Resultado de importar fichas de Biblioteca: entra entero o no escribe nada.</summary>
public sealed record ResultadoImportacionBibliotecaDto(
    bool Importada,
    int Creadas,
    int Corregidas,
    ErrorImportacionBibliotecaDto[] Errores);

/// <summary>Alta de un tomo desde la Biblioteca: serie resuelta y tomo creado.</summary>
public sealed record ResultadoAltaBibliotecaDto(Guid SerieId, Guid TomoId);

/// <summary>Consulta de fichas de la Biblioteca compartida por la web y Android.</summary>
public sealed record ConsultaDeFichasBiblioteca(
    string? Codigo = null,
    string? Titulo = null,
    string? Coleccion = null,
    string? Editorial = null,
    int? Numero = null,
    int Pagina = 1);

/// <summary>
/// Presentación y mensajes compartidos de la Biblioteca y del alta desde una
/// ficha. La Biblioteca es independiente de la colección personal.
/// </summary>
public static class Biblioteca
{
    public const string Titulo = "Biblioteca";
    public const string Subtitulo = "Catálogo de ediciones de Comicteca, separado de la colección.";
    public const string Ayuda =
        "La Biblioteca guarda las ediciones que existen; la colección solo enlaza fichas existentes. Añadir o corregir fichas se hace aquí, no desde el alta de la colección.";
    public const string Cargando = "Cargando la Biblioteca…";
    public const string SinSesion = "Inicia sesión para ver la Biblioteca.";
    public const string Error = "No se pudo consultar la Biblioteca. Inténtalo de nuevo.";
    public const string Reintentar = "Reintentar";
    public const string TextoVacio = "No hay fichas que coincidan con la búsqueda.";
    public const string VolverColeccion = "← Colección";
    public const string NuevaFicha = "Nueva ficha";
    public const string Editar = "Editar";
    public const string Borrar = "Borrar";
    public const string LoTengo = "Lo tengo";
    public const string Guardar = "Guardar ficha";
    public const string Cancelar = "Cancelar";
    public const string Importar = "Importar CSV";
    public const string Escanear = "Escanear código";
    public const string Buscar = "Buscar en la Biblioteca";

    public static string Etiqueta(FichaBibliotecaDto ficha)
    {
        var etiqueta = ficha.Numero is null ? "Tomo único" : $"Tomo {ficha.Numero}";
        return string.IsNullOrWhiteSpace(ficha.Edicion) ? etiqueta : $"{etiqueta} · {ficha.Edicion}";
    }

    public static string Detalle(FichaBibliotecaDto ficha)
    {
        var partes = new List<string> { ficha.Editorial.Trim(), Etiqueta(ficha) };
        if (!string.IsNullOrWhiteSpace(ficha.Coleccion))
        {
            partes.Add(ficha.Coleccion.Trim());
        }

        return string.Join(" · ", partes);
    }

    public static string Codigo(FichaBibliotecaDto ficha) =>
        string.IsNullOrWhiteSpace(ficha.CodigoEan) ? "Sin código EAN/ISBN" : $"EAN/ISBN: {ficha.CodigoEan}";

    public static string Resumen(int total) =>
        total == 1 ? "1 ficha" : $"{total} fichas";

    public static string FaltaEnBiblioteca(string codigo) =>
        $"El código {codigo} no está en la Biblioteca. Incorpóralo como ficha antes de añadirlo a la colección.";

    public static string EnColeccion(Guid serieId) => $"Ya está en tu colección. Abrir serie";
}

/// <summary>Estados de error del alta desde la Biblioteca, compartidos.</summary>
public static class AltaBiblioteca
{
    public static string ErrorSinFicha(string codigo) => Biblioteca.FaltaEnBiblioteca(codigo);

    public static string MensajeErrorAlta(HttpStatusCode codigo) => codigo switch
    {
        HttpStatusCode.Conflict => "La ficha ya está vinculada a otro tomo de la colección.",
        HttpStatusCode.NotFound => "La ficha ya no existe en la Biblioteca.",
        _ => "No se pudo añadir la ficha a la colección.",
    };
}
