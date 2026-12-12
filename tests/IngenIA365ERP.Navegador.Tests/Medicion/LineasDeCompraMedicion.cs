using System.Diagnostics;
using System.Text.Json;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. Las líneas de documento: la grilla propia (LineasDeCompra) contra la
/// grilla editable de Syncfusion, en la misma pantalla y con el mismo guion: 30 líneas con teclado y con lector.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class LineasDeCompraMedicion(ProductoCompleto producto, ITestOutputHelper salida)
{
    private const string Cantidad = "12", Precio = "1250", Descuento = "100";

    private static int Repeticiones => int.TryParse(Environment.GetEnvironmentVariable("MEDICION_REPETICIONES"), out var n) ? n : 3;

    public sealed record Corrida(string Motor, string Modo, double TotalMs, int TeclasEnviadas, double MsPorTecla, int LineasBien, int LineasEsperadas,
        string? PrimerError, Instrumentos.ResumenDeTeclas Teclas, Dictionary<string, double> PasosMediana);

    [Fact]
    public async Task Treinta_lineas_con_teclado_y_con_lector()
    {
        var coop = await CooperativaDeMedicion.PrepararAsync(producto);
        var pagina = await producto.PaginaNuevaAsync();
        await pagina.AddInitScriptAsync(Instrumentos.Guion);
        await Sesion.EntrarAsync(pagina, coop.Administrador);

        var corridas = new List<Corrida>();
        // Una vuelta de calentamiento por motor (carga perezosa de ensamblados, primera lectura de cada producto) que no cuenta.
        foreach (var motor in new[] { "propio", "sf" }) await ConEsperaAsync(pagina, motor, lineas: 5);

        for (var r = 0; r < Repeticiones; r++)
            foreach (var motor in r % 2 == 0 ? new[] { "propio", "sf" } : new[] { "sf", "propio" })
            {
                corridas.Add(await ConEsperaAsync(pagina, motor, CooperativaDeMedicion.Productos));
                corridas.Add(await ACiegasAsync(pagina, motor, CooperativaDeMedicion.Productos, entreTeclasMs: 60));
                corridas.Add(await ConLectorAsync(pagina, motor, CooperativaDeMedicion.Productos, entreLecturasMs: 350));
            }

        foreach (var c in corridas)
            salida.WriteLine($"{c.Motor,-6} {c.Modo,-10} total {c.TotalMs,8:0} ms · {c.MsPorTecla,6:0.0} ms/tecla · líneas {c.LineasBien}/{c.LineasEsperadas} · " +
                             $"≥16ms {c.Teclas.De16} ≥50ms {c.Teclas.De50} ≥100ms {c.Teclas.De100} p95 {c.Teclas.P95:0} máx {c.Teclas.Max:0} · {c.PrimerError}");
        await Instrumentos.GuardarAsync("lineas-de-compra", corridas);
        await pagina.Context.CloseAsync();
    }

    // ------------------------------------------------------------------------------------------------ los tres guiones --

    /// <summary>
    /// A velocidad de máquina, esperando en cada paso a que el foco llegue al campo siguiente: el tiempo total es la suma de lo que
    /// tarda la pantalla en atender cada tecla. Es la medida de «tiempo por tecla».
    /// </summary>
    private async Task<Corrida> ConEsperaAsync(IPage pagina, string motor, int lineas)
    {
        await AbrirAsync(pagina, motor);
        var pasos = new Dictionary<string, List<double>> { ["producto→cantidad"] = [], ["cantidad→precio"] = [], ["precio→descuento"] = [], ["descuento→producto"] = [] };
        var teclas = 0;
        var reloj = Stopwatch.StartNew();
        for (var i = 0; i < lineas; i++)
        {
            await pagina.Keyboard.TypeAsync(CooperativaDeMedicion.Codigo(i + 1));
            pasos["producto→cantidad"].Add(await PasoAsync(pagina, "Enter", EnCantidad(motor, i)));
            await pagina.Keyboard.TypeAsync(Cantidad);
            pasos["cantidad→precio"].Add(await PasoAsync(pagina, Avanza(motor), EnPrecio(motor, i)));
            await pagina.Keyboard.TypeAsync(Precio);
            pasos["precio→descuento"].Add(await PasoAsync(pagina, Avanza(motor), EnDescuento(motor, i)));
            await pagina.Keyboard.TypeAsync(Descuento);
            pasos["descuento→producto"].Add(await PasoAsync(pagina, "Enter", EnProducto));
            teclas += CooperativaDeMedicion.Codigo(i + 1).Length + Cantidad.Length + Precio.Length + Descuento.Length + 4;
        }
        reloj.Stop();
        return await CerrarAsync(pagina, motor, "con-espera", reloj.Elapsed.TotalMilliseconds, teclas, lineas, Cantidad, Precio, Descuento,
            pasos.ToDictionary(p => p.Key, p => Math.Round(Instrumentos.Mediana(p.Value), 1)));
    }

    /// <summary>
    /// Como una persona muy rápida que no mira la pantalla: una tecla cada <paramref name="entreTeclasMs"/> sin esperar nada, salvo a
    /// que aparezca la línea tras el código (eso es una consulta al servidor). Si la pantalla va más lenta que los dedos, se pierden teclas.
    /// </summary>
    private async Task<Corrida> ACiegasAsync(IPage pagina, string motor, int lineas, int entreTeclasMs)
    {
        await AbrirAsync(pagina, motor);
        var opciones = new KeyboardTypeOptions { Delay = entreTeclasMs };
        var tecla = new KeyboardPressOptions { Delay = 0 };
        var teclas = 0;
        var reloj = Stopwatch.StartNew();
        for (var i = 0; i < lineas; i++)
        {
            await pagina.Keyboard.TypeAsync(CooperativaDeMedicion.Codigo(i + 1), opciones);
            await PasoAsync(pagina, "Enter", EnCantidad(motor, i));
            await pagina.Keyboard.TypeAsync(Cantidad, opciones);
            await Task.Delay(entreTeclasMs);
            await pagina.Keyboard.PressAsync(Avanza(motor), tecla);
            await Task.Delay(entreTeclasMs);
            await pagina.Keyboard.TypeAsync(Precio, opciones);
            await Task.Delay(entreTeclasMs);
            await pagina.Keyboard.PressAsync(Avanza(motor), tecla);
            await Task.Delay(entreTeclasMs);
            await pagina.Keyboard.TypeAsync(Descuento, opciones);
            await Task.Delay(entreTeclasMs);
            await pagina.Keyboard.PressAsync("Enter", tecla);
            await Task.Delay(entreTeclasMs);
            teclas += CooperativaDeMedicion.Codigo(i + 1).Length + Cantidad.Length + Precio.Length + Descuento.Length + 4;
        }
        reloj.Stop();
        return await CerrarAsync(pagina, motor, "a-ciegas", reloj.Elapsed.TotalMilliseconds, teclas, lineas, Cantidad, Precio, Descuento, []);
    }

    /// <summary>
    /// Treinta lecturas del lector seguidas (13 dígitos cada 8 ms y Enter), una cada <paramref name="entreLecturasMs"/>, sin esperar a
    /// la pantalla. Tras la primera el foco queda en una cantidad: las siguientes caen ahí y tienen que llegar al campo de producto.
    /// </summary>
    private async Task<Corrida> ConLectorAsync(IPage pagina, string motor, int lineas, int entreLecturasMs)
    {
        await AbrirAsync(pagina, motor);
        var teclas = 0;
        var reloj = Stopwatch.StartNew();
        for (var i = 0; i < lineas; i++)
        {
            var codigo = CooperativaDeMedicion.CodigoDeBarras(i + 1);
            await Teclado.LectorAsync(pagina, codigo);
            teclas += codigo.Length + 1;
            await Task.Delay(entreLecturasMs);
        }
        reloj.Stop();
        // La última lectura puede estar todavía en vuelo (la consulta del producto): se da un momento a que la pantalla se asiente.
        await Sesion.PantallaListaAsync(pagina);
        return await CerrarAsync(pagina, motor, "lector", reloj.Elapsed.TotalMilliseconds, teclas, lineas, "1", "0", "0", []);
    }

    // ------------------------------------------------------------------------------------------------------- piezas --

    private static async Task AbrirAsync(IPage pagina, string motor)
    {
        await Sesion.IrAsync(pagina, $"/experimento/lineas-de-compra?motor={motor}");
        await pagina.Locator("#compra-producto").WaitForAsync();
        await pagina.Locator("#compra-producto").FocusAsync();
        await Instrumentos.ReiniciarAsync(pagina);
    }

    private static string Avanza(string motor) => motor == "sf" ? "Tab" : "Enter";

    private const string EnProducto = "() => document.activeElement && document.activeElement.id === 'compra-producto'";

    private static string EnCantidad(string motor, int i) => motor == "sf"
        ? "() => document.activeElement && document.activeElement.id === 'Cantidad'"
        : $"() => document.activeElement && document.activeElement.id === 'compra-linea-{i}-cantidad'";

    private static string EnPrecio(string motor, int i) => motor == "sf"
        ? "() => document.activeElement && document.activeElement.id === 'Precio'"
        : CampoDeLaFila(1);

    private static string EnDescuento(string motor, int i) => motor == "sf"
        ? "() => document.activeElement && document.activeElement.id === 'Descuento'"
        : CampoDeLaFila(2);

    private static string CampoDeLaFila(int n) =>
        $"() => {{ const a = document.activeElement; const tr = a && a.closest('tr[data-linea]'); return !!tr && tr.querySelectorAll('input.campo-valor')[{n}] === a; }}";

    /// <summary>Pulsa la tecla y mide cuánto tarda el foco en llegar a donde debe (ms).</summary>
    private static async Task<double> PasoAsync(IPage pagina, string tecla, string llegada)
    {
        var reloj = Stopwatch.StartNew();
        await pagina.Keyboard.PressAsync(tecla);
        try
        {
            await pagina.WaitForFunctionAsync(llegada, null, new PageWaitForFunctionOptions { PollingInterval = 2, Timeout = 8_000 });
        }
        catch (TimeoutException)
        {
            var foto = Path.Combine(Instrumentos.CarpetaDeResultados(), $"espera-vencida-{DateTime.Now:HHmmss}.png");
            await pagina.ScreenshotAsync(new PageScreenshotOptions { Path = foto });
            throw new TimeoutException($"Tras «{tecla}» el foco no llegó a donde debía ({llegada}); quedó en {await Teclado.FocoAsync(pagina)}. Captura: {foto}");
        }
        var tardo = reloj.Elapsed.TotalMilliseconds;
        // El foco llegó; se deja pasar un cuadro antes de seguir digitando: teclado.js selecciona el texto del campo un instante después
        // de enfocarlo, y una tecla que llegue en ese instante (ninguna persona es tan rápida) se la lleva la selección.
        await pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)))");
        return tardo;
    }

    private sealed record Linea(string P, decimal C, decimal V, decimal D);

    private async Task<Corrida> CerrarAsync(IPage pagina, string motor, string modo, double totalMs, int teclas, int lineas,
        string cantidad, string precio, string descuento, Dictionary<string, double> pasos)
    {
        var lectura = await Instrumentos.LeerAsync(pagina);
        var json = await pagina.Locator("#experimento-datos").InnerTextAsync();
        var datos = JsonSerializer.Deserialize<List<Linea>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var (c, v, d) = (decimal.Parse(cantidad), decimal.Parse(precio), decimal.Parse(descuento));
        var bien = 0;
        string? primerError = null;
        for (var i = 0; i < lineas; i++)
        {
            var esperada = new Linea(CooperativaDeMedicion.Codigo(i + 1), c, v, d);
            var obtenida = i < datos.Count ? datos[i] : null;
            if (obtenida == esperada) bien++;
            else primerError ??= $"línea {i + 1}: esperada {esperada}, obtenida {(obtenida is null ? "(falta)" : obtenida.ToString())}";
        }
        if (datos.Count > lineas) primerError ??= $"sobran {datos.Count - lineas} líneas";
        if (primerError is not null)
        {
            var foto = Path.Combine(Instrumentos.CarpetaDeResultados(), $"lineas-de-compra-{motor}-{modo}-{DateTime.Now:HHmmss}.png");
            await pagina.ScreenshotAsync(new PageScreenshotOptions { Path = foto });
        }
        return new Corrida(motor, modo, Math.Round(totalMs), teclas, Math.Round(totalMs / teclas, 2), bien, lineas, primerError, Instrumentos.Resumir(lectura), pasos);
    }
}
