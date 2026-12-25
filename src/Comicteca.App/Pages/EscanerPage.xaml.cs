using Comicteca.App.Core;
using Comicteca.Client;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace Comicteca.App.Pages;

/// <summary>
/// Página modal de lectura: pide el código a la cámara, lo normaliza y lo
/// devuelve al servicio que la abrió. Se para el análisis al leer, cancelar o
/// cerrar para no dejar la cámara encendida.
/// </summary>
public partial class EscanerPage : ContentPage
{
    private readonly TaskCompletionSource<ResultadoEscaneo> _resultado =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _cerrado;

    public EscanerPage()
    {
        InitializeComponent();
        Lector.Options = new BarcodeReaderOptions
        {
            Formats = BarcodeFormat.Ean13 | BarcodeFormat.Ean8 | BarcodeFormat.UpcA | BarcodeFormat.UpcE,
            AutoRotate = true,
            Multiple = false,
            TryHarder = true,
            DelayBetweenAnalyzingFrames = 150,
            DelayBetweenContinuousScans = 1000,
            CameraResolutionSelector = ElegirResolucion,
        };
        Lector.BarcodesDetected += AlDetectar;
    }

    public Task<ResultadoEscaneo> Resultado => _resultado.Task;

    public void Cancelar() => Completar(new ResultadoEscaneo(null, null));

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_cerrado)
        {
            Lector.IsDetecting = true;
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Lector.IsDetecting = false;
        if (!_cerrado)
        {
            _cerrado = true;
            Lector.BarcodesDetected -= AlDetectar;
            _resultado.TrySetResult(new ResultadoEscaneo(null, null));
        }
    }

    private void AlDetectar(object? sender, BarcodeDetectionEventArgs e)
    {
        foreach (var codigo in e.Results)
        {
            var normalizado = Validacion.NormalizarCodigo(codigo.Value);
            if (normalizado.EsValido)
            {
                Completar(new ResultadoEscaneo(normalizado.Codigo, null));
                return;
            }
        }
    }

    private async void AlCancelar(object? sender, EventArgs e)
    {
        Completar(new ResultadoEscaneo(null, null));
        if (Navigation.ModalStack.Count > 0 && Navigation.ModalStack[^1] == this)
        {
            await Navigation.PopModalAsync();
        }
    }

    private void Completar(ResultadoEscaneo resultado)
    {
        if (_cerrado)
        {
            return;
        }

        _cerrado = true;
        Lector.IsDetecting = false;
        Lector.BarcodesDetected -= AlDetectar;
        _resultado.TrySetResult(resultado);
    }

    private static CameraResolution ElegirResolucion(IReadOnlyList<CameraResolution> disponibles)
    {
        const int objetivo = 1280 * 720;
        return disponibles
            .OrderBy(r => Math.Abs((r.Width * r.Height) - objetivo))
            .ThenBy(r => Math.Abs(r.Width - 1280) + Math.Abs(r.Height - 720))
            .First();
    }
}
