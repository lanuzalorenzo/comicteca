using Comicteca.App.Core;

namespace Comicteca.App.Views;

public partial class CabeceraApp : ContentView
{
    public CabeceraApp()
    {
        InitializeComponent();
    }

    private void AlPulsarCuenta(object? sender, EventArgs e)
    {
        if (BindingContext is SesionPagina sesion)
        {
            sesion.AbrirMenu();
        }
    }
}
