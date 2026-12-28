using Comicteca.Client;
using Comicteca.Web;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<HeadOutlet>("head::after");

try
{
    var modo = Autenticacion.Modo(builder.Configuration);
    var faltan = modo == Autenticacion.ModoEntraId
        ? Autenticacion.ClavesQueFaltan(builder.Configuration)
        : [];

    if (faltan.Count > 0)
    {
        // Sin valores de sesión no hay aplicación que montar, pero tampoco una
        // página en blanco: se arranca la pantalla que nombra lo que falta.
        builder.Services.AddSingleton(new Autenticacion.ConfiguracionAusente(faltan));
        builder.RootComponents.Add<PantallaSinConfiguracion>("#app");
    }
    else
    {
        builder.Services.AgregarAutenticacion(builder.Configuration);

        var apiBase = builder.Configuration["ApiBaseUrl"];
        if (string.IsNullOrWhiteSpace(apiBase))
        {
            apiBase = builder.HostEnvironment.BaseAddress;
        }

        builder.Services.AddScoped<ReintentoDeLectura>();
        builder.Services.AddScoped(servicios =>
        {
            // La cadena es portador → reintento → navegador: la credencial se
            // pone una vez y el reintento repite la misma petición ya firmada.
            var reintento = servicios.GetRequiredService<ReintentoDeLectura>();
            reintento.InnerHandler = new HttpClientHandler();

            var portador = servicios.GetRequiredService<DelegatingHandler>();
            portador.InnerHandler = reintento;

            return new HttpClient(portador) { BaseAddress = new Uri(apiBase) };
        });

        builder.RootComponents.Add<App>("#app");
    }

    var host = builder.Build();
    try
    {
        await host.Services.GetRequiredService<IJSRuntime>()
            .InvokeVoidAsync("comictecaSesion.limpiar", modo);
    }
    catch (Exception ex)
    {
        // El arranque sigue aunque el almacén esté bloqueado o falte el script;
        // el fallo queda en la consola para no ocultarlo.
        Console.Error.WriteLine($"No se pudo limpiar la sesión anterior: {ex}");
    }

    await host.RunAsync();
}
catch (Exception ex)
{
    // Cualquier fallo de configuración, de servicios o de arranque deja una
    // pantalla con un mensaje genérico y una salida, no el cargador. El detalle
    // se queda en la consola del navegador y no se publica en el HTML.
    Console.Error.WriteLine($"No se pudo iniciar la web: {ex}");
    try
    {
        builder.RootComponents.Clear();
        builder.RootComponents.Add<PantallaErrorArranque>("#app");
        await builder.Build().RunAsync();
    }
    catch (Exception falloArranque)
    {
        Console.Error.WriteLine($"No se pudo mostrar la pantalla de error: {falloArranque}");
    }
}
