using Comicteca.App.Core;
using Comicteca.App.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.App;

public partial class App : Application
{
    private readonly IServiceProvider _servicios;

    public App(IServiceProvider servicios)
    {
        InitializeComponent();
        _servicios = servicios;
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        Page raiz;

        if (_servicios.GetService<ConfiguracionAusente>() is not null)
        {
            raiz = _servicios.GetRequiredService<PantallaSinConfiguracionPage>();
        }
        else
        {
            raiz = new NavigationPage(_servicios.GetRequiredService<InicioPage>())
            {
                BarBackgroundColor = (Color)Resources["Paper"],
                BarTextColor = (Color)Resources["Ink"],
            };
        }

        return new Window(raiz) { Title = "Comicteca" };
    }
}
