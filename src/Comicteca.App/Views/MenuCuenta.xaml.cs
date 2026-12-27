using Comicteca.App.Core;

namespace Comicteca.App.Views;

public partial class MenuCuenta : ContentView
{
    public MenuCuenta()
    {
        InitializeComponent();
    }

    /// <summary>Destinos del menú: catalogo, cuarentena, diagnostico o privacidad.</summary>
    public event EventHandler<string>? NavegarSolicitada;

    private void AlPulsarFondo(object? sender, TappedEventArgs e) => Cerrar();

    private void AlPulsarCatalogo(object? sender, EventArgs e) => Navegar("catalogo");

    private void AlPulsarCuarentena(object? sender, EventArgs e) => Navegar("cuarentena");

    private void AlPulsarDiagnostico(object? sender, EventArgs e) => Navegar("diagnostico");

    private void AlPulsarPrivacidad(object? sender, EventArgs e) => Navegar("privacidad");

    private void AlPulsarCerrarSesion(object? sender, EventArgs e) => Cerrar();

    private void Navegar(string destino)
    {
        Cerrar();
        NavegarSolicitada?.Invoke(this, destino);
    }

    private void Cerrar()
    {
        if (BindingContext is SesionPagina sesion)
        {
            sesion.CerrarMenu();
        }
    }
}
