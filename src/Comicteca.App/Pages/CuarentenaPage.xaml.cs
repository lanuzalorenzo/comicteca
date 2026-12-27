using Comicteca.App.Core;
using Comicteca.App.Servicios;

namespace Comicteca.App.Pages;

public partial class CuarentenaPage : ContentPage
{
    private readonly CuarentenaViewModel _vm;
    private readonly IServiceProvider _servicios;

    public CuarentenaPage(CuarentenaViewModel vm, IServiceProvider servicios)
    {
        InitializeComponent();
        _vm = vm;
        _servicios = servicios;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        Menu.BindingContext = vm.Sesion;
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
}
