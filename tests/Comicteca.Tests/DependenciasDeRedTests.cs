using System.Xml.Linq;

namespace Comicteca.Tests;

/// <summary>
/// La arista Api → Client es acotada: la normalización del código no puede
/// arrastrar a la API el cliente HTTP con resiliencia de red. La web y Android
/// declaran su propia resiliencia porque el paquete de Client es privado.
/// </summary>
public sealed class DependenciasDeRedTests
{
    private const string Resiliencia = "Microsoft.Extensions.Http.Resilience";

    [Fact]
    public void La_api_no_arrastra_la_resiliencia_de_red_del_cliente()
    {
        var raiz = RaizDelRepositorio();
        var configuracion = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Parent!.Name;
        var deps = Path.Combine(
            raiz,
            "src",
            "Comicteca.Api",
            "bin",
            configuracion,
            "net10.0",
            "Comicteca.Api.deps.json");

        Assert.True(File.Exists(deps), $"No existe el grafo de dependencias compilado: {deps}");
        var grafo = File.ReadAllText(deps);
        Assert.DoesNotContain(Resiliencia, grafo, StringComparison.Ordinal);
        Assert.DoesNotContain("Polly", grafo, StringComparison.Ordinal);
    }

    [Fact]
    public void El_cliente_declara_su_resiliencia_como_privada()
    {
        var paquete = PaqueteDe(Path.Combine("src", "Comicteca.Client", "Comicteca.Client.csproj"), Resiliencia);

        Assert.NotNull(paquete);
        Assert.Equal("all", (string?)paquete.Element("PrivateAssets"));
    }

    [Theory]
    [InlineData("src/Comicteca.Web/Comicteca.Web.csproj")]
    [InlineData("src/Comicteca.App.Core/Comicteca.App.Core.csproj")]
    public void La_web_y_android_declaran_su_propia_resiliencia(string proyecto)
    {
        Assert.NotNull(PaqueteDe(proyecto, Resiliencia));
    }

    [Fact]
    public void La_api_referencia_el_cliente()
    {
        var proyecto = XDocument.Load(Path.Combine(RaizDelRepositorio(), "src", "Comicteca.Api", "Comicteca.Api.csproj"));

        Assert.Contains(
            proyecto.Descendants("ProjectReference"),
            referencia => ((string?)referencia.Attribute("Include"))?.EndsWith(
                "Comicteca.Client.csproj",
                StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void Application_solo_depende_del_dominio_sin_paquetes()
    {
        var proyecto = XDocument.Load(
            Path.Combine(RaizDelRepositorio(), "src", "Comicteca.Application", "Comicteca.Application.csproj"));

        Assert.Empty(proyecto.Descendants("PackageReference"));
        var referencia = Assert.Single(proyecto.Descendants("ProjectReference"));
        Assert.EndsWith(
            "Comicteca.Domain.csproj",
            (string?)referencia.Attribute("Include"),
            StringComparison.OrdinalIgnoreCase);
    }

    private static XElement? PaqueteDe(string proyecto, string id) =>
        XDocument
            .Load(Path.Combine(RaizDelRepositorio(), proyecto))
            .Descendants("PackageReference")
            .SingleOrDefault(elemento => string.Equals((string?)elemento.Attribute("Include"), id, StringComparison.Ordinal));

    private static string RaizDelRepositorio()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "Comicteca.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio desde el directorio de pruebas.");
    }
}
