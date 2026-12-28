using Comicteca.Application;

namespace Comicteca.Api;

/// <summary>
/// La cuenta que escribe sale del token ya validado, no del cuerpo de la petición: un cliente
/// no elige a quién se le atribuye el cambio. Sin petición —la siembra del CSV— no hay cuenta.
/// </summary>
public sealed class IdentidadDeLaPeticion : IIdentidadDeLaEscritura
{
    public IdentidadDeLaPeticion(IHttpContextAccessor acceso, IConfiguration configuracion)
    {
        var claim = Autenticacion.Modo(configuracion) == Autenticacion.ModoEntraId
            ? Autenticacion.ClaimCuentaEntraId
            : Autenticacion.ClaimCuentaLocal;
        Cuenta = acceso.HttpContext?.User.FindFirst(claim)?.Value;
    }

    public string? Cuenta { get; }
}
