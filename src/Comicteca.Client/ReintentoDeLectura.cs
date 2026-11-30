namespace Comicteca.Client;

/// <summary>
/// Reintenta una vez las lecturas que fallan por red o con un 5xx. No toca las
/// escrituras: repetir un alta o una baja puede duplicar o borrar dos veces.
/// El cliente Android tiene su propia política con tiempo máximo y cortacircuitos;
/// esta es la de la web, sin dependencias nuevas.
/// </summary>
public sealed class ReintentoDeLectura : DelegatingHandler
{
    private readonly int _intentos;
    private readonly TimeSpan _espera;

    public ReintentoDeLectura(int intentos = 2, TimeSpan? espera = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intentos, 1);

        _intentos = intentos;
        _espera = espera ?? TimeSpan.FromMilliseconds(300);
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var reintentable = request.Method == HttpMethod.Get;

        for (var intento = 1; ; intento++)
        {
            try
            {
                var respuesta = await base.SendAsync(request, cancellationToken);

                if (!reintentable || intento >= _intentos || (int)respuesta.StatusCode < 500)
                {
                    return respuesta;
                }

                respuesta.Dispose();
            }
            catch (HttpRequestException) when (
                reintentable &&
                intento < _intentos &&
                !cancellationToken.IsCancellationRequested)
            {
                // Se reintenta una vez; en el último intento la excepción sube.
            }

            await Task.Delay(_espera, cancellationToken);
        }
    }
}
