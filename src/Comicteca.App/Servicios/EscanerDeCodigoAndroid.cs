using Comicteca.App.Core;
using Comicteca.App.Pages;
using Microsoft.Maui.ApplicationModel;
using ZXing.Net.Maui;

namespace Comicteca.App.Servicios;

/// <summary>
/// Escáner real de Android con ZXing.Net.Maui. Pide el permiso de cámara solo
/// cuando el usuario pulsa «Escanear», abre la página modal de lectura y
/// devuelve el EAN normalizado. Si falta permiso, cámara o falla la lectura,
/// devuelve un motivo para que el usuario escriba el código a mano.
/// </summary>
public sealed class EscanerDeCodigoAndroid : IEscannerDeCodigo
{
    public const string MensajeSinCamara =
        "Este dispositivo no tiene cámara. Escribe el código a mano.";
    public const string MensajeSinPermiso =
        "Sin permiso para usar la cámara. Concede el permiso o escribe el código a mano.";
    public const string MensajeError =
        "No se pudo abrir el escáner. Escribe el código a mano.";

    public async Task<ResultadoEscaneo> EscanearAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            if (!BarcodeScanning.IsSupported)
            {
                return new ResultadoEscaneo(null, MensajeSinCamara);
            }

            var estado = await Permissions.CheckStatusAsync<Permissions.Camera>();
            if (estado != PermissionStatus.Granted)
            {
                estado = await Permissions.RequestAsync<Permissions.Camera>();
            }

            ct.ThrowIfCancellationRequested();

            if (estado != PermissionStatus.Granted)
            {
                return new ResultadoEscaneo(null, MensajeSinPermiso);
            }

            return await MainThread.InvokeOnMainThreadAsync(() => AbrirEscanerAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new ResultadoEscaneo(null, MensajeError);
        }
    }

    private static async Task<ResultadoEscaneo> AbrirEscanerAsync(CancellationToken ct)
    {
        var ventanas = Application.Current?.Windows;
        var raiz = ventanas is { Count: > 0 } ? ventanas[0].Page : null;
        if (raiz is null)
        {
            return new ResultadoEscaneo(null, MensajeError);
        }

        var pagina = new EscanerPage();
        using var registro = ct.Register(() => MainThread.BeginInvokeOnMainThread(pagina.Cancelar));

        await raiz.Navigation.PushModalAsync(pagina, animated: true);
        if (ct.IsCancellationRequested)
        {
            pagina.Cancelar();
        }

        try
        {
            return await pagina.Resultado;
        }
        finally
        {
            if (raiz.Navigation.ModalStack.Count > 0 && raiz.Navigation.ModalStack[^1] == pagina)
            {
                await raiz.Navigation.PopModalAsync(animated: true);
            }
        }
    }
}
