using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class BibliotecaViewModelTests
{
    private static readonly Guid FichaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObraId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ColeccionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid SerieId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid TomoId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private sealed record Contexto(
        BibliotecaViewModel Vm,
        ServidorFalso Api,
        SesionPagina Pagina,
        InteraccionFalsa Interaccion);

    private static FichaBibliotecaDto Ficha(
        Guid? id = null,
        string titulo = "Bleach",
        int? numero = 1) =>
        new(
            id ?? FichaId,
            ObraId,
            titulo,
            ColeccionId,
            titulo,
            "Glénat",
            numero,
            "Normal",
            "9780306406157");

    private static string JsonFicha(FichaBibliotecaDto? ficha = null) =>
        JsonSerializer.Serialize(ficha ?? Ficha(), ContextoJson.Default.FichaBibliotecaDto);

    private static string JsonPagina(int total = 0, FichaBibliotecaDto[]? fichas = null)
    {
        var lista = fichas ?? [];
        var pagina = new PaginaDeFichasBibliotecaDto(lista, 1, Listado.PorPagina, total);
        return JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeFichasBibliotecaDto);
    }

    private static ServidorFalso ApiDeBiblioteca(
        FichaBibliotecaDto? ficha = null,
        int totalLista = 1) => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
        var metodo = peticion.Method.Method;

        if (metodo == "GET" && ruta == "/api/biblioteca/fichas")
        {
            var consulta = peticion.RequestUri?.Query ?? string.Empty;
            var lista = consulta.Contains("codigo=", StringComparison.Ordinal)
                ? new[] { ficha ?? Ficha() }
                : (totalLista > 0 ? new[] { ficha ?? Ficha() } : []);
            var total = consulta.Contains("codigo=", StringComparison.Ordinal) ? lista.Length : totalLista;
            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonPagina(total, lista)));
        }

        if (metodo == "GET" && ruta.StartsWith("/api/biblioteca/fichas/", StringComparison.Ordinal))
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFicha(ficha)));
        }

        if (metodo == "POST" && ruta == "/api/biblioteca/fichas")
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.Created, JsonFicha(ficha)));
        }

        if (metodo == "PUT" && ruta.StartsWith("/api/biblioteca/fichas/", StringComparison.Ordinal))
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFicha(ficha)));
        }

        if (metodo == "DELETE" && ruta.StartsWith("/api/biblioteca/fichas/", StringComparison.Ordinal))
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NoContent));
        }

        if (metodo == "POST" && ruta.EndsWith("/coleccion", StringComparison.Ordinal))
        {
            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.Created,
                $$"""{ "serieId": "{{SerieId}}", "tomoId": "{{TomoId}}" }"""));
        }

        if (metodo == "POST" && ruta == "/api/biblioteca/importacion")
        {
            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                """{ "importada": true, "creadas": 1, "corregidas": 0, "errores": [] }"""));
        }

        return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
    });

    private static Contexto Crear(
        ServidorFalso? api = null,
        bool conSesion = true,
        EscanerFalso? escaner = null)
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token", reloj.Ahora.AddHours(1), "Cuenta"),
        };

        if (conSesion)
        {
            almacen.Valores[ServicioSesion.ClaveToken] = "token";
            almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta";
            almacen.Valores[ServicioSesion.ClaveExpira] = reloj.Ahora.AddHours(1).ToString("O");
        }

        var servicio = new ServicioSesion(autenticacion, almacen, reloj);
        var pagina = new SesionPagina(servicio);
        var servidor = api ?? ApiDeBiblioteca();
        var cliente = new ClienteApi(new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });

        var vm = new BibliotecaViewModel(
            cliente,
            pagina,
            NullLogger<BibliotecaViewModel>.Instance,
            escaner);
        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;
        vm.Activar();
        return new Contexto(vm, servidor, pagina, interaccion);
    }

    [Fact]
    public async Task Sin_sesion_no_llama_a_la_api()
    {
        var contexto = Crear(conSesion: false);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.SinSesion);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Con_sesion_carga_el_listado_paginado()
    {
        var contexto = Crear(api: ApiDeBiblioteca(totalLista: 30));

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.MostrarLista);
        Assert.Single(contexto.Vm.Fichas);
        Assert.Equal(2, contexto.Vm.TotalPaginas);
        Assert.Equal("30 fichas", contexto.Vm.Resumen);
        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal("/api/biblioteca/fichas", peticion.Ruta);
        Assert.Contains("pagina=1", peticion.Consulta, StringComparison.Ordinal);
        Assert.Contains("porPagina=24", peticion.Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Buscar_por_codigo_lo_normaliza_antes_de_llamar()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.FiltroCodigo = "978-0-306-40615-7";

        await contexto.Vm.BuscarAsync();

        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Contains("codigo=9780306406157", peticion.Consulta, StringComparison.Ordinal);
        Assert.Single(contexto.Vm.Fichas);
    }

    [Fact]
    public async Task Buscar_con_codigo_invalido_muestra_error_y_no_llama()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.FiltroCodigo = "123";

        await contexto.Vm.BuscarAsync();

        var esperado = Validacion.NormalizarCodigo("123").Error;
        Assert.Equal(esperado, contexto.Vm.ErrorFiltro);
        Assert.True(contexto.Vm.HayErrorFiltro);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Escanear_filtro_normaliza_y_busca()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo("978-0-306-40615-7", null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearFiltroAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Equal("978-0-306-40615-7", contexto.Vm.FiltroCodigo);
        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Contains("codigo=9780306406157", peticion.Consulta, StringComparison.Ordinal);
        Assert.Single(contexto.Vm.Fichas);
    }

    [Fact]
    public async Task Escaner_denegado_muestra_motivo_y_cae_a_entrada_manual()
    {
        var escaner = new EscanerFalso
        {
            Resultado = new ResultadoEscaneo(null, "Sin permiso para usar la cámara. Escribe el código a mano."),
        };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearFiltroAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Contains("mano", contexto.Vm.ErrorFiltro!, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(contexto.Api.Peticiones);

        contexto.Vm.FiltroCodigo = "9780306406157";
        await contexto.Vm.BuscarAsync();

        Assert.Null(contexto.Vm.ErrorFiltro);
        Assert.Single(contexto.Vm.Fichas);
    }

    [Fact]
    public async Task Escaner_cancelado_no_muestra_error_ni_busca()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo(null, null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearFiltroAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.False(contexto.Vm.HayErrorFiltro);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Escanear_formulario_rellena_el_codigo_sin_guardar()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo("9780306406157", null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        await contexto.Vm.AbrirFormularioNuevaAsync();

        await contexto.Vm.EscanearFormularioAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Equal("9780306406157", contexto.Vm.FormularioCodigo);
        Assert.Null(contexto.Vm.ErrorFormulario);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Escaner_con_fallo_tecnico_muestra_error()
    {
        var escaner = new EscanerFalso { Error = new InvalidOperationException("sin cámara") };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.EscanearFiltroAsync();

        Assert.True(contexto.Vm.HayErrorFiltro);
        Assert.Contains("mano", contexto.Vm.ErrorFiltro!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Un_404_en_listado_por_codigo_explica_que_falta_sin_bloquear()
    {
        var api = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            var consulta = peticion.RequestUri?.Query ?? string.Empty;
            if (ruta == "/api/biblioteca/fichas" && consulta.Contains("codigo=", StringComparison.Ordinal))
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound, "{}"));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina()));
        });
        var contexto = Crear(api: api);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.FiltroCodigo = "9780306406157";

        await contexto.Vm.BuscarAsync();

        Assert.Null(contexto.Vm.Error);
        Assert.Equal(Biblioteca.FaltaEnBiblioteca("9780306406157"), contexto.Vm.ErrorFiltro);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.Empty(contexto.Vm.Fichas);
    }

    [Fact]
    public async Task Ver_ficha_carga_el_detalle()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.VerFichaAsync(contexto.Vm.Fichas[0]);

        Assert.True(contexto.Vm.MostrarDetalle);
        Assert.Equal("Bleach", contexto.Vm.DetalleTitulo);
        Assert.Equal("Tomo 1 · Normal", contexto.Vm.DetalleEtiqueta);
        Assert.Equal("EAN/ISBN: 9780306406157", contexto.Vm.DetalleCodigo);
    }

    [Fact]
    public async Task Crear_ficha_valida_envia_post_y_muestra_detalle()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.AbrirFormularioNuevaAsync();
        contexto.Vm.FormularioColeccion = "Bleach";
        contexto.Vm.FormularioTitulo = "Bleach";
        contexto.Vm.FormularioEditorial = "Glénat";
        contexto.Vm.FormularioNumero = "1";
        contexto.Vm.FormularioCodigo = "9780306406157";

        await contexto.Vm.GuardarFichaAsync();

        var post = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "POST");
        Assert.Equal("/api/biblioteca/fichas", post.Ruta);
        Assert.True(contexto.Vm.MostrarDetalle);
        Assert.Equal("Ficha creada.", contexto.Vm.Mensaje);
    }

    [Fact]
    public async Task Crear_ficha_con_campos_vacios_no_llama_a_la_api()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.AbrirFormularioNuevaAsync();
        await contexto.Vm.GuardarFichaAsync();

        Assert.True(contexto.Vm.HayErrorFormulario);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Lo_tengo_agrega_a_coleccion_y_abre_la_serie()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.VerFichaAsync(contexto.Vm.Fichas[0]);

        await contexto.Vm.LoTengoAsync();

        var alta = Assert.Single(contexto.Api.Peticiones, p => p.Ruta.EndsWith("/coleccion", StringComparison.Ordinal));
        Assert.Equal("POST", alta.Metodo);
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}/coleccion", alta.Ruta);
        Assert.Equal(SerieId, Assert.Single(contexto.Interaccion.SeriesAbiertas));
    }

    [Fact]
    public async Task Borrar_ficha_confirmada_envia_delete()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.VerFichaAsync(contexto.Vm.Fichas[0]);
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.BorrarFichaAsync();

        var borrado = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "DELETE");
        Assert.Equal($"/api/biblioteca/fichas/{FichaId}", borrado.Ruta);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.Equal("Ficha borrada.", contexto.Vm.Mensaje);
    }

    [Fact]
    public async Task Importar_csv_muestra_resultado()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.AbrirImportacionAsync();
        contexto.Vm.CsvImportacion = "Coleccion;Titulo;Editorial\nBleach;Bleach;Glénat\n";
        await contexto.Vm.ImportarCsvAsync();

        var importacion = Assert.Single(
            contexto.Api.Peticiones,
            p => p.Ruta == "/api/biblioteca/importacion");
        Assert.Equal("POST", importacion.Metodo);
        Assert.Contains("Importación aplicada", contexto.Vm.MensajeImportacion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Importar_csv_con_errores_lista_las_filas_sin_aplicar()
    {
        var api = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/biblioteca/importacion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    """
                    {
                      "importada": false,
                      "creadas": 0,
                      "corregidas": 0,
                      "errores": [{ "fila": 2, "campo": "CodigoEan", "motivo": "Dígito de control inválido." }]
                    }
                    """));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina()));
        });
        var contexto = Crear(api: api);
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.AbrirImportacionAsync();
        contexto.Vm.CsvImportacion = "Coleccion;Titulo\nBleach;Bleach\n";

        await contexto.Vm.ImportarCsvAsync();

        Assert.False(contexto.Vm.HayMensajeImportacion);
        Assert.True(contexto.Vm.HayErrorImportacion);
        var error = Assert.Single(contexto.Vm.ErroresImportacion);
        Assert.Contains("Fila 2", error.Texto, StringComparison.Ordinal);
        Assert.Contains("Dígito de control inválido.", error.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Importar_csv_con_400_muestra_los_errores_de_validacion()
    {
        var api = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/biblioteca/importacion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.BadRequest,
                    """
                    {
                      "errors": {
                        "titulo": ["Fila 2: El título es obligatorio."],
                        "codigoEan": ["Fila 3: Dígito de control inválido."]
                      }
                    }
                    """));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina()));
        });
        var contexto = Crear(api: api);
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.AbrirImportacionAsync();
        contexto.Vm.CsvImportacion = "Coleccion,Titulo,Editorial\nImportada,,Libros\n";

        await contexto.Vm.ImportarCsvAsync();

        Assert.False(contexto.Vm.HayMensajeImportacion);
        Assert.True(contexto.Vm.HayErrorImportacion);
        Assert.Contains("Corrige estos errores", contexto.Vm.ErrorImportacion, StringComparison.Ordinal);
        Assert.True(contexto.Vm.HayErroresImportacion);
        Assert.Collection(
            contexto.Vm.ErroresImportacion,
            error =>
            {
                Assert.Equal(2, error.Fila);
                Assert.Equal("Titulo", error.Campo);
                Assert.Equal("El título es obligatorio.", error.Motivo);
            },
            error =>
            {
                Assert.Equal(3, error.Fila);
                Assert.Equal("CodigoEan", error.Campo);
                Assert.Equal("Dígito de control inválido.", error.Motivo);
            });
    }

    [Fact]
    public async Task Cerrar_y_abrir_la_importacion_limpia_mensajes_y_errores()
    {
        var api = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/biblioteca/importacion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.BadRequest,
                    """{ "errors": { "titulo": ["Fila 2: El título es obligatorio."] } }"""));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina()));
        });
        var contexto = Crear(api: api);
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.AbrirImportacionAsync();
        contexto.Vm.CsvImportacion = "Coleccion,Titulo\n Importada,,Libros\n";
        await contexto.Vm.ImportarCsvAsync();
        Assert.True(contexto.Vm.HayErrorImportacion);
        Assert.True(contexto.Vm.HayErroresImportacion);

        await contexto.Vm.CerrarImportacionAsync();
        Assert.False(contexto.Vm.MostrarImportacion);
        Assert.Null(contexto.Vm.ErrorImportacion);
        Assert.Null(contexto.Vm.MensajeImportacion);
        Assert.False(contexto.Vm.HayErrorImportacion);
        Assert.False(contexto.Vm.HayMensajeImportacion);
        Assert.False(contexto.Vm.HayErroresImportacion);
        Assert.Empty(contexto.Vm.ErroresImportacion);

        await contexto.Vm.AbrirImportacionAsync();
        Assert.Null(contexto.Vm.ErrorImportacion);
        Assert.Null(contexto.Vm.MensajeImportacion);
        Assert.False(contexto.Vm.HayErroresImportacion);
        Assert.Empty(contexto.Vm.ErroresImportacion);
    }

    [Fact]
    public async Task Importar_csv_valido_limpia_los_filtros_de_codigo_y_numero()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        await contexto.Vm.AbrirImportacionAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.FiltroCodigo = "978-0-306-40615-7";
        contexto.Vm.FiltroNumero = "1";
        contexto.Vm.CsvImportacion = "Coleccion,Titulo,Editorial\nBleach,Bleach,Glénat\n";

        await contexto.Vm.ImportarCsvAsync();

        Assert.True(contexto.Vm.HayMensajeImportacion);
        Assert.Equal(string.Empty, contexto.Vm.FiltroCodigo);
        Assert.Equal(string.Empty, contexto.Vm.FiltroNumero);
        Assert.Null(contexto.Vm.ErrorFiltro);
        var ultimaLista = Assert.Single(
            contexto.Api.Peticiones,
            peticion => peticion.Ruta == "/api/biblioteca/fichas"
                && peticion.Metodo == "GET"
                && peticion.Consulta.Contains("pagina=1", StringComparison.Ordinal)
                && !peticion.Consulta.Contains("codigo=", StringComparison.Ordinal)
                && !peticion.Consulta.Contains("numero=", StringComparison.Ordinal));
        Assert.NotNull(ultimaLista);
    }

    [Fact]
    public async Task Un_401_caduca_la_sesion()
    {
        var api = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized, "{}");
        var contexto = Crear(api: api);

        await contexto.Vm.IniciarAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
    }
}
