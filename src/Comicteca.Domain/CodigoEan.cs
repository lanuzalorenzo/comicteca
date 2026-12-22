namespace Comicteca.Domain;

/// <summary>
/// Código EAN-13 normalizado de una edición: trece dígitos y dígito de control válido.
/// La conversión de lo que teclea o escanea el usuario vive en el contrato compartido;
/// el dominio solo admite el código ya normalizado.
/// </summary>
public sealed class CodigoEan : IEquatable<CodigoEan>
{
    public const int Longitud = 13;

    private CodigoEan()
    {
    }

    public CodigoEan(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Length != Longitud || !EsSoloDigitos(valor))
        {
            throw new ArgumentException($"El código EAN debe tener exactamente {Longitud} dígitos.", nameof(valor));
        }

        if (!TieneDigitoDeControlValido(valor))
        {
            throw new ArgumentException("El código EAN tiene un dígito de control inválido.", nameof(valor));
        }

        Valor = valor;
    }

    public string Valor { get; private set; } = string.Empty;

    public bool Equals(CodigoEan? other) =>
        other is not null && string.Equals(Valor, other.Valor, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as CodigoEan);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Valor);

    public override string ToString() => Valor;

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

    private static bool TieneDigitoDeControlValido(string valor)
    {
        var suma = 0;
        for (var posicion = 0; posicion < Longitud - 1; posicion++)
        {
            var digito = valor[posicion] - '0';
            suma += posicion % 2 == 0 ? digito : digito * 3;
        }

        var esperado = (10 - suma % 10) % 10;
        return valor[Longitud - 1] - '0' == esperado;
    }
}
