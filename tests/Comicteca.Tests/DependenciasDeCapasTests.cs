using System.Reflection;
using System.Xml.Linq;
using Comicteca.Domain;

namespace Comicteca.Tests;

/// <summary>
/// Fija las dependencias entre servidores, clientes y hosts: el dominio y la
/// aplicación no conocen adaptadores, los adaptadores no conocen la API y los
/// clientes no arrastran capas de servidor.
/// </summary>
public sealed class DependenciasDeCapasTests
{
    private const string Prefijo = "Comicteca.";

    [Fact]
    public void Dominio_no_tiene_referencias_de_proyecto_ni_paquetes()
    {
        Assert.Empty(ReferenciasDeProyecto("Comicteca.Domain"));
        Assert.Empty(PaquetesDeProyecto("Comicteca.Domain"));
    }

    [Fact]
    public void Dominio_no_referencia_aspnet_core_ni_entity_framework()
    {
        var prohibidos = typeof(CodigoEan).Assembly.GetReferencedAssemblies()
            .Select(referencia => referencia.Name ?? string.Empty)
            .Where(nombre =>
                nombre.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
                nombre == "Microsoft.EntityFrameworkCore" ||
                nombre.StartsWith("Microsoft.EntityFrameworkCore.", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(prohibidos);
    }

    [Fact]
    public void Infraestructura_solo_referencia_aplicacion_y_dominio()
    {
        var referencias = ReferenciasDeProyecto("Comicteca.Infrastructure");

        Assert.Equal(2, referencias.Count);
        Assert.Contains("Comicteca.Application", referencias);
        Assert.Contains("Comicteca.Domain", referencias);
        Assert.DoesNotContain("Comicteca.Api", referencias);
    }

    [Fact]
    public void Infraestructura_sqlserver_solo_referencia_infraestructura()
    {
        var referencia = Assert.Single(ReferenciasDeProyecto("Comicteca.Infrastructure.SqlServer"));

        Assert.Equal("Comicteca.Infrastructure", referencia);
    }

    [Fact]
    public void Cliente_no_depende_de_proyectos_de_servidor_ni_hosts()
    {
        var referencias = ReferenciasDeProyecto("Comicteca.Client");

        Assert.DoesNotContain(referencias, nombre => nombre.StartsWith(Prefijo, StringComparison.Ordinal));
    }

    [Fact]
    public void Cliente_web_solo_referencia_el_cliente()
    {
        var referencia = Assert.Single(ReferenciasDeProyecto("Comicteca.Web"));

        Assert.Equal("Comicteca.Client", referencia);
    }

    [Fact]
    public void Nucleo_android_solo_referencia_el_cliente()
    {
        var referencia = Assert.Single(ReferenciasDeProyecto("Comicteca.App.Core"));

        Assert.Equal("Comicteca.Client", referencia);
    }

    [Fact]
    public void Api_no_depende_de_los_hosts_de_cliente()
    {
        var referencias = ReferenciasDeProyecto("Comicteca.Api");

        Assert.DoesNotContain("Comicteca.Web", referencias);
        Assert.DoesNotContain("Comicteca.App", referencias);
        Assert.DoesNotContain("Comicteca.App.Core", referencias);
    }

    private static List<string> ReferenciasDeProyecto(string proyecto) =>
        LeerProyecto(proyecto)
            .Descendants("ProjectReference")
            .Select(elemento => (string?)elemento.Attribute("Include") ?? string.Empty)
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .ToList();

    private static List<string> PaquetesDeProyecto(string proyecto) =>
        LeerProyecto(proyecto)
            .Descendants("PackageReference")
            .Select(elemento => (string?)elemento.Attribute("Include") ?? string.Empty)
            .ToList();

    private static XDocument LeerProyecto(string proyecto)
    {
        var ruta = Path.Combine(RaizDelRepositorio(), "src", proyecto, $"{proyecto}.csproj");

        return XDocument.Load(ruta);
    }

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
