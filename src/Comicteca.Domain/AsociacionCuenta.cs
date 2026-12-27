namespace Comicteca.Domain;

/// <summary>
/// Estado personal de una cuenta sobre una ficha del catálogo. Guarda dos hechos
/// independientes, «Tengo» y «Leído»; al menos uno está marcado y quitar los dos
/// elimina la asociación. No crea ni modifica la ficha del catálogo.
/// </summary>
public sealed class AsociacionCuenta
{
    public const int CuentaMaxima = 100;

    /// <summary>Cuenta marcador que usa la migración para reclamar después la cuenta permitida.</summary>
    public const string CuentaDeMigracion = "cuenta-migrada";

    private AsociacionCuenta()
    {
    }

    public AsociacionCuenta(Guid id, string cuentaId, Guid fichaBibliotecaId, bool tengo, bool leido)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la asociación es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(cuentaId))
        {
            throw new ArgumentException("La cuenta de la asociación es obligatoria.", nameof(cuentaId));
        }

        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha del catálogo es obligatoria.", nameof(fichaBibliotecaId));
        }

        if (!tengo && !leido)
        {
            throw new ArgumentException("Una asociación debe tener al menos «Tengo» o «Leído»; sin marcas se elimina.");
        }

        var cuentaLimpia = cuentaId.Trim();
        if (cuentaLimpia.Length > CuentaMaxima)
        {
            throw new ArgumentException($"La cuenta no puede superar los {CuentaMaxima} caracteres.", nameof(cuentaId));
        }

        Id = id;
        CuentaId = cuentaLimpia;
        FichaBibliotecaId = fichaBibliotecaId;
        Tengo = tengo;
        Leido = leido;
    }

    public Guid Id { get; private set; }

    public string CuentaId { get; private set; } = string.Empty;

    public Guid FichaBibliotecaId { get; private set; }

    public bool Tengo { get; private set; }

    public bool Leido { get; private set; }

    /// <summary>Cambia los dos estados; la asociación debe conservar al menos una marca.</summary>
    public void Actualizar(bool tengo, bool leido)
    {
        if (!tengo && !leido)
        {
            throw new ArgumentException("Una asociación debe tener al menos «Tengo» o «Leído»; sin marcas se elimina.");
        }

        Tengo = tengo;
        Leido = leido;
    }

    /// <summary>Cambia la cuenta dueña de la asociación sin tocar sus estados.</summary>
    public void CambiarCuenta(string cuentaId)
    {
        if (string.IsNullOrWhiteSpace(cuentaId))
        {
            throw new ArgumentException("La cuenta de la asociación es obligatoria.", nameof(cuentaId));
        }

        var cuentaLimpia = cuentaId.Trim();
        if (cuentaLimpia.Length > CuentaMaxima)
        {
            throw new ArgumentException($"La cuenta no puede superar los {CuentaMaxima} caracteres.", nameof(cuentaId));
        }

        CuentaId = cuentaLimpia;
    }
}
