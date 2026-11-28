using Comicteca.App.Core;

namespace Comicteca.App.Pages;

public partial class PantallaSinConfiguracionPage : ContentPage
{
    public PantallaSinConfiguracionPage(ConfiguracionAusente ausente)
    {
        InitializeComponent();

        var color = (Color)Application.Current!.Resources["AccentHover"];
        foreach (var clave in ausente.Claves)
        {
            Claves.Children.Add(new Label
            {
                Text = clave,
                TextColor = color,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
            });
        }
    }
}
