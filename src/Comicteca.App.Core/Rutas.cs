namespace Comicteca.App.Core;

/// <summary>Rutas sin identificadores: lo único que puede acabar en un log o una traza.</summary>
internal static class Rutas
{
    public static string Segura(string? ruta)
    {
        if (string.IsNullOrEmpty(ruta))
        {
            return "/";
        }

        var partes = ruta.Split('/');
        var despuesDePorCodigo = false;

        for (var indice = 0; indice < partes.Length; indice++)
        {
            if (despuesDePorCodigo)
            {
                partes[indice] = "{codigo}";
                despuesDePorCodigo = false;
                continue;
            }

            if (string.Equals(partes[indice], "por-codigo", StringComparison.OrdinalIgnoreCase))
            {
                despuesDePorCodigo = true;
            }
            else if (Guid.TryParse(partes[indice], out _))
            {
                partes[indice] = "{id}";
            }
        }

        return string.Join('/', partes);
    }
}
