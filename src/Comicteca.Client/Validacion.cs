namespace Comicteca.Client;

/// <summary>Reglas que comparten la web y el cliente Android.</summary>
public static class Validacion
{
    public const int TituloMaximo = 200;
    public const int EditorialMaxima = 120;
    public const int EdicionMaxima = 200;

    public static string? ValidarSerie(string? titulo, string? editorial)
    {
        if (string.IsNullOrWhiteSpace(titulo))
        {
            return "El título es obligatorio.";
        }

        if (string.IsNullOrWhiteSpace(editorial))
        {
            return "La editorial es obligatoria.";
        }

        if (titulo.Trim().Length > TituloMaximo)
        {
            return $"El título no puede superar los {TituloMaximo} caracteres.";
        }

        if (editorial.Trim().Length > EditorialMaxima)
        {
            return $"La editorial no puede superar los {EditorialMaxima} caracteres.";
        }

        return null;
    }

    /// <summary>Valida un número ya convertido y la edición.</summary>
    public static string? ValidarTomo(int? numero, string? edicion)
    {
        if (numero is <= 0)
        {
            return "El número de tomo debe ser positivo.";
        }

        if (!string.IsNullOrWhiteSpace(edicion) && edicion.Trim().Length > EdicionMaxima)
        {
            return $"La edición no puede superar los {EdicionMaxima} caracteres.";
        }

        return null;
    }

    /// <summary>Convierte el número de la interfaz; vacío es un tomo único.</summary>
    public static string? LeerNumero(string? texto, out int? numero)
    {
        numero = null;

        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        if (!int.TryParse(texto.Trim(), out var valor))
        {
            return "El número de tomo debe ser un entero positivo.";
        }

        if (valor <= 0)
        {
            return "El número de tomo debe ser positivo.";
        }

        numero = valor;
        return null;
    }
}
