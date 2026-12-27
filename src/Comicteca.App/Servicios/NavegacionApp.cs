using Comicteca.App.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Comicteca.App.Servicios;

/// <summary>
/// Navegación del menú de cuenta. Mantiene la pila en dos niveles —Mi colección
/// y la sección abierta— para no apilar dos veces la misma pantalla y para que
/// «volver» regrese siempre a Mi colección.
/// </summary>
internal static class NavegacionApp
{
    public static async Task IrAsync(
        INavigation navegacion,
        IServiceProvider servicios,
        string destino,
        Type paginaActual)
    {
        Page? pagina = destino switch
        {
            "catalogo" when paginaActual != typeof(BibliotecaPage) =>
                servicios.GetRequiredService<BibliotecaPage>(),
            "cuarentena" when paginaActual != typeof(CuarentenaPage) =>
                servicios.GetRequiredService<CuarentenaPage>(),
            "diagnostico" when paginaActual != typeof(DiagnosticoPage) =>
                servicios.GetRequiredService<DiagnosticoPage>(),
            "privacidad" when paginaActual != typeof(PrivacidadPage) =>
                servicios.GetRequiredService<PrivacidadPage>(),
            _ => null,
        };

        if (pagina is null)
        {
            return;
        }

        if (navegacion.NavigationStack.Count > 1)
        {
            await navegacion.PopToRootAsync();
        }

        await navegacion.PushAsync(pagina);
    }
}
