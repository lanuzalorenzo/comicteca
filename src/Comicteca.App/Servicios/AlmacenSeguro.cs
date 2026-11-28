using Comicteca.App.Core;

namespace Comicteca.App.Servicios;

/// <summary>SecureStorage de Android: Keystore + preferencias cifradas.</summary>
public sealed class AlmacenSeguro : IAlmacenSeguro
{
    public async Task<string?> LeerAsync(string clave, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return await SecureStorage.Default.GetAsync(clave);
    }

    public async Task EscribirAsync(string clave, string valor, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await SecureStorage.Default.SetAsync(clave, valor);
    }

    public void Borrar(string clave) => SecureStorage.Default.Remove(clave);
}
