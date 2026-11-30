using Comicteca.App.Core;

namespace Comicteca.App.Pages;

public partial class SeriePage : ContentPage, IInteraccion
{
    private readonly SerieViewModel _vm;
    private Guid _id;

    public SeriePage(SerieViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        vm.Interaccion = this;
    }

    public void Configurar(Guid id) => _id = id;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.Activar();
        await _vm.IniciarAsync(_id);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Desactivar();
    }

    private async void AlVolver(object? sender, EventArgs e) => await VolverAsync();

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

    Task IInteraccion.AbrirSerieAsync(Guid id) => Task.CompletedTask;

    Task IInteraccion.VolverAsync() => VolverAsync();

    Task IInteraccion.CopiarAsync(string texto) => Clipboard.Default.SetTextAsync(texto);

    Task IInteraccion.AvisarAsync(string titulo, string mensaje) => DisplayAlertAsync(titulo, mensaje, "Cerrar");

    private async Task VolverAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopAsync();
        }
    }
}
