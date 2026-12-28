using Comicteca.App.Core;

namespace Comicteca.App.Pages;

public partial class PantallaSinConfiguracionPage : ContentPage
{
    public PantallaSinConfiguracionPage(ConfiguracionAusente ausente)
    {
        InitializeComponent();

        if (ausente.Motivo is { Length: > 0 } motivo)
        {
            Titulo.Text = "Configuración de la conexión no válida";
            BloqueClaves.IsVisible = false;
            BloqueMotivo.IsVisible = true;
            Motivo.Text = motivo;
            return;
        }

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
