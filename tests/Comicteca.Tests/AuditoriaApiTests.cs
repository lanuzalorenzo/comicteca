using System.Net;
using System.Net.Http.Json;
using Comicteca.Api;
using Comicteca.Application;

namespace Comicteca.Tests;

public sealed class AuditoriaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Sin_token_la_auditoria_responde_unauthorized()
    {
        var respuesta = await factory.Anonimo().GetAsync("/api/auditoria");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_siembra_deja_rastro_del_sistema_y_sin_cuenta()
    {
        var filas = await factory.Cliente().GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");

        var siembra = filas!.Where(fila => fila.Origen == "sistema").ToList();
        Assert.NotEmpty(siembra);
        Assert.All(siembra, fila => Assert.Null(fila.Cuenta));
        Assert.Contains(
            siembra,
            fila => fila.Operacion == "alta-asociacion" && fila.Entidad == "AsociacionCuenta");
    }

    [Fact]
    public async Task Alta_cambio_y_baja_de_asociacion_dejan_la_cuenta_de_la_sesion()
    {
        var cliente = factory.Cliente();
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, "Rústica");

        var alta = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false });
        Assert.Equal(HttpStatusCode.OK, alta.StatusCode);

        var cambio = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = true });
        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);

        var baja = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = false, leido = false });
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);

        var filas = await cliente.GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");
        var deLaFicha = filas!
            .Where(fila => fila.Entidad == "AsociacionCuenta"
                && fila.Detalle is not null
                && fila.Detalle.Contains(fichaId.ToString(), StringComparison.Ordinal))
            .ToList();

        Assert.Equal(3, deLaFicha.Count);
        Assert.Contains(deLaFicha, fila => fila.Operacion == "alta-asociacion" && fila.Detalle!.Contains("Tengo", StringComparison.Ordinal));
        Assert.Contains(deLaFicha, fila => fila.Operacion == "cambio-asociacion" && fila.Detalle!.Contains("Leído", StringComparison.Ordinal));
        Assert.Contains(deLaFicha, fila => fila.Operacion == "baja-asociacion");
        Assert.All(deLaFicha, fila =>
        {
            Assert.Equal(ApiFactory.CuentaPermitida, fila.Cuenta);
            Assert.Equal("usuario", fila.Origen);
            Assert.Null(fila.SerieId);
            Assert.Equal(0, fila.TomosAfectados);
        });
    }

    [Fact]
    public async Task Una_escritura_rechazada_no_deja_fila()
    {
        var cliente = factory.Cliente();
        var antes = await cliente.GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, "Rústica");
        var antesTrasFicha = await cliente.GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");

        var rechazada = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true });
        var despues = await cliente.GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");

        Assert.Equal(HttpStatusCode.BadRequest, rechazada.StatusCode);
        Assert.Equal(antes!.Count, antesTrasFicha!.Count);
        Assert.Equal(antesTrasFicha.Count, despues!.Count);
    }

    [Theory]
    [InlineData("?limite=1", 1)]
    [InlineData("", ConsultaDeAuditoria.PorDefecto)]
    public async Task La_consulta_aplica_el_limite_pedido(string consulta, int tope)
    {
        var cliente = factory.Cliente();
        var todas = await cliente.GetFromJsonAsync<List<AuditoriaDto>>("/api/auditoria?limite=200");

        var filas = await cliente.GetFromJsonAsync<List<AuditoriaDto>>($"/api/auditoria{consulta}");

        Assert.Equal(Math.Min(tope, todas!.Count), filas!.Count);
    }
}
