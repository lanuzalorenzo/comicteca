using Comicteca.App.Core;
using Comicteca.App.Servicios;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.App.Pages;

public partial class ObraPage : ContentPage, IInteraccion
{
    private readonly ObraViewModel _vm;
    private readonly IServiceProvider _servicios;
    private Guid _obraId;
    private string _editorial = string.Empty;

    public ObraPage(ObraViewModel vm, IServiceProvider servicios)
    {
        InitializeComponent();
        _vm = vm;
        _servicios = servicios;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        Menu.BindingContext = vm.Sesion;
        vm.Interaccion = this;
    }

    public void Configurar(Guid obraId, string editorial)
    {
        _obraId = obraId;
        _editorial = editorial;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.Activar();
        await _vm.IniciarAsync(_obraId, _editorial);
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
            await Navigation.PopAsync();
        }
    }

    private async void AlNavegarMenu(object? sender, string destino) =>
        await NavegacionApp.IrAsync(Navigation, _servicios, destino, GetType());

    Task<bool> IInteraccion.ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar) =>
        DisplayAlertAsync(titulo, mensaje, aceptar, cancelar);

    async Task IInteraccion.AbrirObraAsync(Guid obraId, string editorial)
    {
        var pagina = _servicios.GetRequiredService<ObraPage>();
        pagina.Configurar(obraId, editorial);
        await Navigation.PushAsync(pagina);
    }

    async Task IInteraccion.VolverAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopAsync();
        }
    }

    Task IInteraccion.CopiarAsync(string texto) => Clipboard.Default.SetTextAsync(texto);

    Task IInteraccion.AvisarAsync(string titulo, string mensaje) => DisplayAlertAsync(titulo, mensaje, "Cerrar");
}
