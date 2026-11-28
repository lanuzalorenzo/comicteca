using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ComandoAsyncTests
{
    [Fact]
    public async Task Ejecuta_y_avisa_del_cambio_de_estado()
    {
        var ejecutado = false;
        var comando = new ComandoAsync(() =>
        {
            ejecutado = true;
            return Task.CompletedTask;
        });
        var avisos = 0;
        comando.CanExecuteChanged += (_, _) => avisos++;

        await comando.EjecutarAsync();

        Assert.True(ejecutado);
        Assert.Equal(2, avisos);
    }

    [Fact]
    public async Task No_ejecuta_si_CanExecute_es_falso()
    {
        var ejecutado = false;
        var comando = new ComandoAsync(
            () =>
            {
                ejecutado = true;
                return Task.CompletedTask;
            },
            () => false);

        await comando.EjecutarAsync();

        Assert.False(ejecutado);
        Assert.False(comando.CanExecute(null));
    }

    [Fact]
    public async Task Lleva_el_fallo_al_manejador()
    {
        var capturado = false;
        var comando = new ComandoAsync(
            () => throw new InvalidOperationException("fallo"),
            alFallo: _ => capturado = true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => comando.EjecutarAsync());
        Assert.False(capturado);

        comando.Execute(null);
        await Task.Delay(50);
        Assert.True(capturado);
    }
}
