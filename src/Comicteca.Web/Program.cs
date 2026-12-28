using Comicteca.Client;
using Comicteca.Web;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<HeadOutlet>("head::after");

try
{
    builder.Services.AgregarSesionLocal();

    var apiBase = builder.Configuration["ApiBaseUrl"];
    if (string.IsNullOrWhiteSpace(apiBase))
    {
        apiBase = builder.HostEnvironment.BaseAddress;
    }

    builder.Services.AddScoped<ReintentoDeLectura>();
    builder.Services.AddScoped(servicios =>
    {
        // La cadena es portador → reintento → navegador: la clave se pone una
        // vez y el reintento repite la misma petición ya firmada.
        var reintento = servicios.GetRequiredService<ReintentoDeLectura>();
        reintento.InnerHandler = new HttpClientHandler();

        var portador = servicios.GetRequiredService<PortadorDeTokenLocal>();
        portador.InnerHandler = reintento;

        return new HttpClient(portador) { BaseAddress = new Uri(apiBase) };
    });

    builder.RootComponents.Add<App>("#app");
}
catch (Exception ex)
{
    // Cualquier fallo de configuración o de servicios anteriores al montaje
    // de App deja una pantalla con un mensaje genérico y una salida, no el
    // cargador. El detalle de la excepción se queda en la consola del
    // navegador y no se publica en el HTML.
    Console.Error.WriteLine($"No se pudo iniciar la web: {ex}");
    builder.RootComponents.Add<PantallaErrorArranque>("#app");
}

await builder.Build().RunAsync();
