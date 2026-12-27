using System.Net;

namespace Comicteca.Client;

/// <summary>Ficha del Catálogo con su contexto de obra y colección, en solo lectura.</summary>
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

/// <summary>Una página de resultados de la búsqueda de fichas del Catálogo.</summary>
public sealed record PaginaDeFichasBibliotecaDto(
    FichaBibliotecaDto[] Fichas,
    int Pagina,
    int PorPagina,
    int Total);

/// <summary>Alta o corrección manual de una ficha del Catálogo.</summary>
public sealed record PeticionFichaBiblioteca(
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

/// <summary>Error de una importación o de una ficha, con fila y campo.</summary>
public sealed record ErrorImportacionBibliotecaDto(int Fila, string Campo, string Motivo);

/// <summary>Resultado de importar fichas del Catálogo: entra entero o no escribe nada.</summary>
public sealed record ResultadoImportacionBibliotecaDto(
    bool Importada,
    int Creadas,
    int Corregidas,
    ErrorImportacionBibliotecaDto[] Errores);

/// <summary>Consulta de fichas del Catálogo compartida por la web y Android.</summary>
public sealed record ConsultaDeFichasBiblioteca(
    string? Codigo = null,
    string? Titulo = null,
    string? Coleccion = null,
    string? Editorial = null,
    int? Numero = null,
    int Pagina = 1);

/// <summary>
/// Presentación y mensajes compartidos del Catálogo, que se mantiene desde
/// administración y es independiente de los estados de cada cuenta.
/// </summary>
public static class Biblioteca
{
    public const string Titulo = "Catálogo";
    public const string Subtitulo = "Catálogo canónico de ediciones, separado de los estados de cada cuenta.";
    public const string Ayuda =
        "El Catálogo guarda las ediciones que existen y solo se mantiene desde administración. La cuenta únicamente marca «Tengo» y «Leído» sobre fichas existentes.";
    public const string Cargando = "Cargando el catálogo…";
    public const string SinSesion = "Inicia sesión para ver el catálogo.";
    public const string Error = "No se pudo consultar el catálogo. Inténtalo de nuevo.";
    public const string Reintentar = "Reintentar";
    public const string TextoVacio = "No hay fichas que coincidan con la búsqueda.";
    public const string VolverColeccion = "← Mi colección";
    public const string NuevaFicha = "Nueva ficha";
    public const string Editar = "Editar";
    public const string Borrar = "Borrar";
    public const string Guardar = "Guardar ficha";
    public const string Cancelar = "Cancelar";
    public const string Importar = "Importar CSV";
    public const string Escanear = "Escanear código";
    public const string Buscar = "Buscar en el catálogo";
    public const string AplicarFiltros = "Aplicar filtros";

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

    public static string MensajeErrorEstado(HttpStatusCode codigo) => codigo switch
    {
        HttpStatusCode.NotFound => "La ficha ya no existe en el catálogo.",
        HttpStatusCode.BadRequest => "La petición no es válida.",
        _ => "No se pudo guardar el cambio en el catálogo.",
    };
}
