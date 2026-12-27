using Comicteca.App.Core;
using Comicteca.App.Servicios;

namespace Comicteca.App.Pages;

public partial class DiagnosticoPage : ContentPage, IInteraccion
{
    private readonly DiagnosticoViewModel _vm;
    private readonly IServiceProvider _servicios;

    public DiagnosticoPage(DiagnosticoViewModel vm, IServiceProvider servicios)
    {
        InitializeComponent();
        _vm = vm;
        _servicios = servicios;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        Menu.BindingContext = vm.Sesion;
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
        _vm.Sesion.CerrarMenu();
        _vm.Desactivar();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_vm.Sesion.MenuAbierto)
        {
            _vm.Sesion.CerrarMenu();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private async void AlVolver(object? sender, EventArgs e)
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopToRootAsync();
        }
    }

    private async void AlNavegarMenu(object? sender, string destino) =>
        await NavegacionApp.IrAsync(Navigation, _servicios, destino, GetType());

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
