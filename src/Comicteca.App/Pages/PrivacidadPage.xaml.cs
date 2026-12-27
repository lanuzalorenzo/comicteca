using System.ComponentModel;
using Comicteca.App.Core;
using Comicteca.App.Servicios;
using Microsoft.Maui.ApplicationModel;

namespace Comicteca.App.Pages;

public partial class PrivacidadPage : ContentPage
{
    private const string AvisoPrivado =
        "https://github.com/lanuzalorenzo/comicteca/security/advisories/new";

    private readonly SesionPagina _sesion;
    private readonly IServiceProvider _servicios;

    public PrivacidadPage(SesionPagina sesion, IServiceProvider servicios)
    {
        InitializeComponent();
        _sesion = sesion;
        _servicios = servicios;
        Cabecera.BindingContext = sesion;
        Menu.BindingContext = sesion;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _sesion.PropertyChanged += AlCambiarSesion;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _sesion.PropertyChanged -= AlCambiarSesion;
        _sesion.CerrarMenu();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_sesion.MenuAbierto)
        {
            _sesion.CerrarMenu();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void AlCambiarSesion(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SesionPagina.HaySesion) && !_sesion.HaySesion)
        {
            _sesion.CerrarMenu();
        }
    }

    private async void AlVolver(object? sender, EventArgs e)
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopToRootAsync();
        }
    }

    private async void AlAbrirAviso(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync(new Uri(AvisoPrivado));

    private async void AlNavegarMenu(object? sender, string destino) =>
        await NavegacionApp.IrAsync(Navigation, _servicios, destino, GetType());
}
