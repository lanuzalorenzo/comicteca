using Comicteca.App.Core;

namespace Comicteca.App.Pages;

public partial class DiagnosticoPage : ContentPage, IInteraccion
{
    private readonly DiagnosticoViewModel _vm;

    public DiagnosticoPage(DiagnosticoViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        vm.Interaccion = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.Activar();
        await _vm.CargarAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Desactivar();
    }

    private async void AlVolver(object? sender, EventArgs e)
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopAsync();
        }
    }

    Task<bool> IInteraccion.ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar) =>
        Task.FromResult(false);

    Task IInteraccion.AbrirObraAsync(Guid obraId, string editorial) => Task.CompletedTask;

    Task IInteraccion.VolverAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            return Navigation.PopAsync();
        }

        return Task.CompletedTask;
    }

    Task IInteraccion.CopiarAsync(string texto) => Clipboard.Default.SetTextAsync(texto);

    Task IInteraccion.AvisarAsync(string titulo, string mensaje) =>
        DisplayAlertAsync(titulo, mensaje, "Cerrar");
}
