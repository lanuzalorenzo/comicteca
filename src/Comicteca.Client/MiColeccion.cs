using System.Net;

namespace Comicteca.Client;

/// <summary>
/// Presentación y mensajes compartidos de «Mi colección» y de los estados de
/// cuenta. «Tengo» y «Leído» son hechos independientes: ninguna marca elimina
/// la otra y quitar las dos retira la ficha de la colección.
/// </summary>
public static class MiColeccion
{
    public const string Titulo = "Mi colección";
    public const string Tengo = "Tengo";
    public const string Leido = "Leído";
    public const string BuscarCodigo = "Buscar por EAN/ISBN";
    public const string Escanear = "Escanear código";
    public const string Cargando = "Cargando tu colección…";
    public const string SinSesion = "Inicia sesión para ver tu colección.";
    public const string Error = "No se pudo consultar tu colección. Inténtalo de nuevo.";
    public const string ErrorObra = "No se pudo abrir la obra. Inténtalo de nuevo.";
    public const string Reintentar = "Reintentar";
    public const string Vacio = "Tu colección está vacía. Busca una ficha en el catálogo por código EAN/ISBN para marcarla.";
    public const string SinResultados = "No hay obras que coincidan con la búsqueda.";
    public const string Volver = "← Mi colección";
    public const string SinCodigo = "Sin código EAN/ISBN";
    public const string NoEncontrada = "Ese código no está en el catálogo.";
    public const string AbrirObra = "Abrir obra";
    public const string AbrirCatalogo = "Abrir el catálogo";
    public const string CargandoObra = "Cargando la obra…";
    public const string ObraNoExiste = "Esa obra no existe en el catálogo o la editorial no coincide.";
    public const string FaltaEditorial = "Falta la editorial de la obra.";
    public const string CodigoInvalido = "El código no es un EAN/ISBN válido.";
    public const string ErrorBusqueda = "No se pudo buscar el código. Inténtalo de nuevo.";
    public const string ErrorEstado = "No se pudieron guardar los estados. Inténtalo de nuevo.";
    public const string Guardado = "Estados guardados.";

    public static string ResumenGrupo(GrupoMiColeccionDto grupo)
    {
        var partes = new List<string>();
        if (grupo.Tengo > 0)
        {
            partes.Add($"{Tengo}: {grupo.Tengo}");
        }

        if (grupo.Leido > 0)
        {
            partes.Add($"{Leido}: {grupo.Leido}");
        }

        if (partes.Count == 0)
        {
            partes.Add("Sin marcas");
        }

        partes.Add($"de {grupo.Total} en el catálogo");
        return string.Join(" · ", partes);
    }

    public static string EtiquetaFicha(FichaConEstadoDto ficha)
    {
        var etiqueta = ficha.Numero is null ? "Tomo único" : $"Tomo {ficha.Numero}";
        return string.IsNullOrWhiteSpace(ficha.Edicion) ? etiqueta : $"{etiqueta} · {ficha.Edicion}";
    }

    public static string Detalle(FichaConEstadoDto ficha)
    {
        var partes = new List<string> { ficha.Editorial.Trim(), EtiquetaFicha(ficha) };
        if (!string.IsNullOrWhiteSpace(ficha.Coleccion))
        {
            partes.Add(ficha.Coleccion.Trim());
        }

        return string.Join(" · ", partes);
    }

    public static string Codigo(FichaConEstadoDto ficha) =>
        string.IsNullOrWhiteSpace(ficha.CodigoEan) ? SinCodigo : $"EAN/ISBN: {ficha.CodigoEan}";

    public static string ResumenEstados(FichaConEstadoDto ficha) => (ficha.Tengo, ficha.Leido) switch
    {
        (true, true) => $"{Tengo} · {Leido}",
        (true, false) => Tengo,
        (false, true) => Leido,
        _ => "Sin marcas",
    };

    public static string MensajeErrorCodigo(HttpStatusCode estado) => estado switch
    {
        HttpStatusCode.NotFound => NoEncontrada,
        HttpStatusCode.BadRequest => CodigoInvalido,
        _ => ErrorBusqueda,
    };

    public static string MensajeErrorEstado(HttpStatusCode estado) => estado switch
    {
        HttpStatusCode.NotFound => "La ficha ya no existe en el catálogo.",
        HttpStatusCode.BadRequest => "La petición de estado no es válida.",
        _ => ErrorEstado,
    };

    public static string DescripcionToggle(string nombre, bool activo) =>
        $"{nombre}: {(activo ? "sí" : "no")}";
}
