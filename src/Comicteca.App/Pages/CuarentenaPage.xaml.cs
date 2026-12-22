using Comicteca.App.Core;

namespace Comicteca.App.Pages;

public partial class CuarentenaPage : ContentPage
{
    private readonly CuarentenaViewModel _vm;

    public CuarentenaPage(CuarentenaViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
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

    private async void AlVolver(object? sender, EventArgs e)
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopAsync();
        }
    }
}
