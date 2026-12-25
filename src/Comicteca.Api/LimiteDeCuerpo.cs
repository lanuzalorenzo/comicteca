using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace Comicteca.Api;

/// <summary>
/// Tope del cuerpo de la petición. Se comprueba por `Content-Length` en el
/// middleware —también bajo el servidor de pruebas— y se fija en
/// <see cref="IHttpMaxRequestBodySizeFeature"/> para que Kestrel corte con el
/// mismo límite los cuerpos sin longitud (chunked). Los contratos generales son
/// pequeños (16 KB); la conciliación y la importación de Biblioteca admiten un
/// CSV completo de hasta 1 MB.
/// </summary>
public static class LimiteDeCuerpo
{
    public const long Bytes = 16 * 1024;

    public const long BytesConciliacion = 1024 * 1024;

    public const long BytesMaximos = BytesConciliacion;

    public static IApplicationBuilder UseLimiteDeCuerpo(this IApplicationBuilder app)
    {
        return app.Use(async (contexto, siguiente) =>
        {
            var limite = EsCsvGrande(contexto.Request) ? BytesConciliacion : Bytes;

            var caracteristica = contexto.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (caracteristica is { IsReadOnly: false })
            {
                caracteristica.MaxRequestBodySize = limite;
            }

            if (contexto.Request.ContentLength is > 0 && contexto.Request.ContentLength > limite)
            {
                contexto.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;

                await contexto.Response.WriteAsJsonAsync(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status413PayloadTooLarge,
                        Title = "Cuerpo demasiado grande",
                        Detail = $"El cuerpo máximo es de {limite / 1024} KB."
                    },
                    options: null,
                    contentType: "application/problem+json",
                    cancellationToken: contexto.RequestAborted);

                return;
            }

            await siguiente(contexto);
        });
    }

    private static bool EsCsvGrande(HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method))
        {
            return false;
        }

        var ruta = request.Path.Value?.TrimEnd('/');
        return string.Equals(ruta, "/api/conciliacion", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ruta, "/api/biblioteca/importacion", StringComparison.OrdinalIgnoreCase);
    }
}
