using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Comicteca.Client;

/// <summary>
/// Reintenta las lecturas que fallan por red o con un 5xx con la política de
/// <c>Microsoft.Extensions.Http.Resilience</c>, la misma que usa el cliente
/// Android. Este tipo solo la encadena en el orden de la web, que construye su
/// cliente a mano detrás del portador del token. No toca las escrituras:
/// repetir un alta o una baja puede duplicar o borrar dos veces.
/// </summary>
public sealed class ReintentoDeLectura : DelegatingHandler
{
    private readonly ResiliencePipeline<HttpResponseMessage> _politica;

    public ReintentoDeLectura(int intentos = 2, TimeSpan? espera = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intentos, 1);

        var constructor = new ResiliencePipelineBuilder<HttpResponseMessage>();

        // Polly exige MaxRetryAttempts >= 1, así que «un intento» es la política
        // sin reintento: el GET se ejecuta una sola vez, como antes.
        if (intentos > 1)
        {
            var retardo = espera ?? TimeSpan.FromMilliseconds(300);

            constructor.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = intentos - 1,
                // La espera es fija, como la del reintento que sustituye: ni
                // exponencial ni jitter, y sin dejar que un Retry-After la mueva.
                Delay = retardo,
                DelayGenerator = _ => ValueTask.FromResult<TimeSpan?>(retardo),
                BackoffType = DelayBackoffType.Constant,
                UseJitter = false,
                ShouldHandle = argumentos => ValueTask.FromResult(
                    EsReintentable(argumentos.Outcome, argumentos.Context)),
                OnRetry = argumentos =>
                {
                    // La respuesta descartada no vuelve al llamante: se libera
                    // antes de repetir, como hacía el bucle anterior.
                    argumentos.Outcome.Result?.Dispose();
                    return ValueTask.CompletedTask;
                },
            });
        }

        _politica = constructor.Build();
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Una escritura no se repite nunca: la respuesta puede perderse después
        // de crear la serie y el reintento daría un 409 o un duplicado lógico.
        if (request.Method != HttpMethod.Get)
        {
            return base.SendAsync(request, cancellationToken);
        }

        return EnviarConReintentoAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> EnviarConReintentoAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        await _politica.ExecuteAsync(
            (CancellationToken token) => new ValueTask<HttpResponseMessage>(
                base.SendAsync(request, token)),
            cancellationToken).ConfigureAwait(false);

    private static bool EsReintentable(
        Outcome<HttpResponseMessage> resultado,
        ResilienceContext contexto)
    {
        if (contexto.CancellationToken.IsCancellationRequested)
        {
            return false;
        }

        return resultado.Exception is HttpRequestException
            || resultado.Result is { } respuesta && (int)respuesta.StatusCode >= 500;
    }
}
