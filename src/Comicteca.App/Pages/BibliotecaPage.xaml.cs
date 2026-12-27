using Comicteca.App.Core;
using Comicteca.App.Servicios;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.App.Pages;

public partial class BibliotecaPage : ContentPage, IInteraccion
{
    private readonly BibliotecaViewModel _vm;
    private readonly IServiceProvider _servicios;
    private TaskCompletionSource<bool>? _confirmacion;

    public BibliotecaPage(BibliotecaViewModel vm, IServiceProvider servicios)
    {
        InitializeComponent();
        _vm = vm;
        _servicios = servicios;
        BindingContext = vm;
        Cabecera.BindingContext = vm.Sesion;
        Menu.BindingContext = vm.Sesion;
        vm.Interaccion = this;
    }

    public void Configurar(Guid? fichaId = null, string? codigo = null, bool nueva = false) =>
        _vm.Configurar(fichaId, codigo, nueva);

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.Activar();
        try
        {
            await _vm.IniciarAsync(conFuentes: true);
        }
        catch (Exception)
        {
            // Los ViewModels ya registran y muestran sus errores; aquí solo se
            // evita que una excepción en un evento async void tumbe la página.
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Sesion.CerrarMenu();
        _vm.Desactivar();
    }

    protected override bool OnBackButtonPressed()
    {
        if (ModalConfirmar.IsVisible)
        {
            ResolverConfirmacion(false);
            return true;
        }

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

    private void AlAlternarFuentes(object? sender, EventArgs e) =>
        PanelFuentes.IsVisible = !PanelFuentes.IsVisible;

    private async void AlNavegarMenu(object? sender, string destino) =>
        await NavegacionApp.IrAsync(Navigation, _servicios, destino, GetType());

    private void AlEnfocar(object? sender, FocusEventArgs e)
    {
        if (sender is VisualElement { Parent: Border borde })
        {
            borde.Stroke = (Color)Application.Current!.Resources["Accent"];
            borde.StrokeThickness = 2;
        }
    }

    private void AlDesenfocar(object? sender, FocusEventArgs e)
    {
        if (sender is VisualElement { Parent: Border borde })
        {
            borde.Stroke = (Color)Application.Current!.Resources["LineStrong"];
            borde.StrokeThickness = 1;
        }
    }

    private void AlAceptarModal(object? sender, EventArgs e) => ResolverConfirmacion(true);

    private void AlCancelarModal(object? sender, EventArgs e) => ResolverConfirmacion(false);

    private void ResolverConfirmacion(bool resultado)
    {
        if (_confirmacion is null)
        {
            return;
        }

        var pendiente = _confirmacion;
        ModalConfirmar.IsVisible = false;
        pendiente.TrySetResult(resultado);
    }

    Task<bool> IInteraccion.ConfirmarAsync(string titulo, string mensaje, string aceptar, string cancelar)
    {
        if (_confirmacion is not null)
        {
            _confirmacion.TrySetResult(false);
        }

        _confirmacion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ModalTitulo.Text = titulo;
        ModalMensaje.Text = mensaje;
        ModalAceptar.Text = aceptar;
        ModalCancelar.Text = cancelar;
        ModalConfirmar.IsVisible = true;
        return _confirmacion.Task;
    }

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
