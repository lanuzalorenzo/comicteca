using Microsoft.Maui.ApplicationModel;

namespace Comicteca.App.Views;

public partial class PieApp : ContentView
{
    private const string Repositorio = "https://github.com/lanuzalorenzo/comicteca";

    public PieApp()
    {
        InitializeComponent();

        Codigo.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(async () => await Launcher.Default.OpenAsync(Repositorio)),
        });

        Licencia.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(async () => await Launcher.Default.OpenAsync($"{Repositorio}/blob/main/LICENSE")),
        });
    }
}
