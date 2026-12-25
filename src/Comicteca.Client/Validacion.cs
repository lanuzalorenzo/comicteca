namespace Comicteca.Client;

/// <summary>Resultado de normalizar un código EAN/ISBN tecleado o escaneado.</summary>
public sealed record CodigoNormalizado(string? Codigo, string? Error)
{
    public bool EsValido => Error is null;
}

/// <summary>Reglas que comparten la web y el cliente Android.</summary>
public static class Validacion
{
    public const int TituloMaximo = 200;
    public const int EditorialMaxima = 120;
    public const int ColeccionMaxima = 120;
    public const int EdicionMaxima = 200;

    public const int LongitudCodigoEan = 13;

    private const string ErrorFormatoCodigo =
        "El código EAN debe tener exactamente 13 dígitos.";

    private const string ErrorControlEan =
        "El código EAN tiene un dígito de control inválido.";

    private const string ErrorControlIsbn =
        "El código ISBN tiene un dígito de control inválido.";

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

    /// <summary>Valida los campos obligatorios y longitudes de una ficha de Biblioteca.</summary>
    public static string? ValidarFichaBiblioteca(
        string? coleccion,
        string? titulo,
        string? editorial,
        int? numero,
        string? edicion)
    {
        if (string.IsNullOrWhiteSpace(coleccion))
        {
            return "La colección es obligatoria.";
        }

        if (string.IsNullOrWhiteSpace(titulo))
        {
            return "El título es obligatorio.";
        }

        if (string.IsNullOrWhiteSpace(editorial))
        {
            return "La editorial es obligatoria.";
        }

        if (coleccion.Trim().Length > ColeccionMaxima)
        {
            return $"La colección no puede superar los {ColeccionMaxima} caracteres.";
        }

        if (titulo.Trim().Length > TituloMaximo)
        {
            return $"El título no puede superar los {TituloMaximo} caracteres.";
        }

        if (editorial.Trim().Length > EditorialMaxima)
        {
            return $"La editorial no puede superar los {EditorialMaxima} caracteres.";
        }

        if (numero is <= 0)
        {
            return "El número debe ser un entero positivo o quedar vacío.";
        }

        if (edicion is not null && edicion.Trim().Length > EdicionMaxima)
        {
            return $"La edición no puede superar los {EdicionMaxima} caracteres.";
        }

        return null;
    }

    /// <summary>
    /// Convierte a EAN-13 canónico lo que teclea o escanea el usuario: quita
    /// espacios y guiones, admite ISBN-10 (prefijo 978) y UPC-A (cero inicial)
    /// y exige el dígito de control. La misma invariante final la comprueba
    /// <c>CodigoEan</c> en el dominio; este método replica la conversión porque
    /// el contrato compartido no referencia capas del servidor, y las pruebas
    /// de paridad vigilan que ambos criterios no se separen.
    /// </summary>
    public static CodigoNormalizado NormalizarCodigo(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return new CodigoNormalizado(null, "El código EAN es obligatorio.");
        }

        var limpio = new string(valor
            .Where(caracter => !char.IsWhiteSpace(caracter) && caracter != '-')
            .ToArray())
            .ToUpperInvariant();

        if (limpio.Length == 0)
        {
            return new CodigoNormalizado(null, "El código EAN es obligatorio.");
        }

        if (limpio.Length == LongitudCodigoEan)
        {
            if (!EsSoloDigitos(limpio))
            {
                return new CodigoNormalizado(null, ErrorFormatoCodigo);
            }

            return TieneDigitoDeControlValido(limpio)
                ? new CodigoNormalizado(limpio, null)
                : new CodigoNormalizado(null, ErrorControlEan);
        }

        if (limpio.Length == 12)
        {
            if (!EsSoloDigitos(limpio))
            {
                return new CodigoNormalizado(null, ErrorFormatoCodigo);
            }

            var ean = "0" + limpio;
            return TieneDigitoDeControlValido(ean)
                ? new CodigoNormalizado(ean, null)
                : new CodigoNormalizado(null, ErrorControlEan);
        }

        if (limpio.Length == 10)
        {
            if (!EsIsbn10(limpio))
            {
                return new CodigoNormalizado(null, ErrorFormatoCodigo);
            }

            if (!TieneDigitoDeControlIsbn10Valido(limpio))
            {
                return new CodigoNormalizado(null, ErrorControlIsbn);
            }

            var cuerpo = "978" + limpio[..9];
            return new CodigoNormalizado(cuerpo + CalcularDigitoDeControl(cuerpo), null);
        }

        return new CodigoNormalizado(null, ErrorFormatoCodigo);
    }

    private static bool EsSoloDigitos(string valor)
    {
        foreach (var caracter in valor)
        {
            if (!char.IsAsciiDigit(caracter))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EsIsbn10(string valor)
    {
        for (var posicion = 0; posicion < 9; posicion++)
        {
            if (!char.IsAsciiDigit(valor[posicion]))
            {
                return false;
            }
        }

        var control = valor[9];
        return char.IsAsciiDigit(control) || control == 'X';
    }

    private static bool TieneDigitoDeControlIsbn10Valido(string valor)
    {
        var suma = 0;
        for (var posicion = 0; posicion < 9; posicion++)
        {
            suma += (10 - posicion) * (valor[posicion] - '0');
        }

        var control = valor[9] == 'X' ? 10 : valor[9] - '0';
        return (suma + control) % 11 == 0;
    }

    private static bool TieneDigitoDeControlValido(string valor) =>
        valor[LongitudCodigoEan - 1] == CalcularDigitoDeControl(valor[..(LongitudCodigoEan - 1)]);

    private static char CalcularDigitoDeControl(string cuerpo)
    {
        var suma = 0;
        for (var posicion = 0; posicion < cuerpo.Length; posicion++)
        {
            var digito = cuerpo[posicion] - '0';
            suma += posicion % 2 == 0 ? digito : digito * 3;
        }

        return (char)('0' + (10 - suma % 10) % 10);
    }
}
