using Comicteca.App.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.App.Pages;

public partial class InicioPage : ContentPage, IInteraccion
{
    private readonly InicioViewModel _vm;
    private readonly IServiceProvider _servicios;

    public InicioPage(InicioViewModel vm, IServiceProvider servicios)
    {
        InitializeComponent();
        _vm = vm;
        _servicios = servicios;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        vm.Interaccion = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.Activar();
        await _vm.IniciarAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Desactivar();
    }

    private async void AlAbrirDiagnostico(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(_servicios.GetRequiredService<DiagnosticoPage>());
    }

    private async void AlAbrirCuarentena(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(_servicios.GetRequiredService<CuarentenaPage>());
    }

    private async void AlAbrirBiblioteca(object? sender, EventArgs e)
    {
        var pagina = _servicios.GetRequiredService<BibliotecaPage>();
        await Navigation.PushAsync(pagina);
    }

    private void AlEnfocar(object? sender, FocusEventArgs e)
    {
        if (sender is VisualElement { Parent: Border borde })
        {
            borde.Stroke = (Color)Application.Current!.Resources["Accent"];
            borde.StrokeThickness = 2;
        }
    }

    private void AlDesenfocar(object? sender, FocusEventArgs e)
    {
        if (sender is VisualElement { Parent: Border borde })
        {
            borde.Stroke = (Color)Application.Current!.Resources["LineStrong"];
            borde.StrokeThickness = 1;
        }
    }

    Task<bool> IInteraccion.ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar) =>
        DisplayAlertAsync(titulo, mensaje, aceptar, cancelar);

    async Task IInteraccion.AbrirObraAsync(Guid obraId, string editorial)
    {
        var pagina = _servicios.GetRequiredService<ObraPage>();
        pagina.Configurar(obraId, editorial);
        await Navigation.PushAsync(pagina);
    }

    async Task IInteraccion.AbrirBibliotecaAsync(Guid? fichaId, string? codigo, bool nueva)
    {
        var pagina = _servicios.GetRequiredService<BibliotecaPage>();
        pagina.Configurar(fichaId, codigo, nueva);
        await Navigation.PushAsync(pagina);
    }

    async Task IInteraccion.VolverAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopAsync();
        }
    }

    Task IInteraccion.CopiarAsync(string texto) => Clipboard.Default.SetTextAsync(texto);

    Task IInteraccion.AvisarAsync(string titulo, string mensaje) => DisplayAlertAsync(titulo, mensaje, "Cerrar");
}
