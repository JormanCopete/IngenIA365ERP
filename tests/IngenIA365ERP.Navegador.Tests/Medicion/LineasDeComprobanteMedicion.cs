using System.Diagnostics;
using System.Text.Json;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Medicion;

/// <summary>
/// FEATURE 036, ETAPA 0 — CÓDIGO DE PRUEBA, NO SE INTEGRA. Las líneas del comprobante: la grilla propia (LineasDeComprobante, con su
/// buscador de cuenta, sus saltos y la línea siguiente al terminar el detalle) contra la grilla editable de Syncfusion en su caso más
/// favorable (variante «f»: las filas ya hechas y sin columnas de sólo lectura; agregando la fila al vuelo perdió lo digitado).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class LineasDeComprobanteMedicion(ProductoCompleto producto, ITestOutputHelper salida)
{
    private static int Repeticiones => int.TryParse(Environment.GetEnvironmentVariable("MEDICION_REPETICIONES"), out var n) ? n : 3;
    private const int Lineas = 30;

    [Fact]
    public async Task Treinta_lineas_con_teclado()
    {
        var coop = await CooperativaContable.PrepararAsync(producto);
        var pagina = await producto.PaginaNuevaAsync();
        await pagina.AddInitScriptAsync(Instrumentos.Guion);
        await Sesion.EntrarAsync(pagina, coop.Administrador);

        var corridas = new List<LineasDeCompraMedicion.Corrida>();
        foreach (var motor in new[] { "propio", "sf" }) await CorrerAsync(pagina, coop, motor, "calentamiento", lineas: 4, entreTeclasMs: null);

        for (var r = 0; r < Repeticiones; r++)
            foreach (var motor in r % 2 == 0 ? new[] { "propio", "sf" } : new[] { "sf", "propio" })
            {
                corridas.Add(await CorrerAsync(pagina, coop, motor, "con-espera", Lineas, entreTeclasMs: null));
                corridas.Add(await CorrerAsync(pagina, coop, motor, "a-ciegas", Lineas, entreTeclasMs: 60));
            }

        foreach (var c in corridas)
            salida.WriteLine($"{c.Motor,-6} {c.Modo,-10} total {c.TotalMs,8:0} ms · {c.MsPorTecla,6:0.0} ms/tecla · líneas {c.LineasBien}/{c.LineasEsperadas} · " +
                             $"≥16ms {c.Teclas.De16} ≥50ms {c.Teclas.De50} ≥100ms {c.Teclas.De100} p95 {c.Teclas.P95:0} máx {c.Teclas.Max:0} · " +
                             $"{string.Join(" ", c.PasosMediana.Select(p => $"{p.Key}={p.Value:0}"))} · {c.PrimerError}");
        await Instrumentos.GuardarAsync("lineas-de-comprobante", corridas);
        await pagina.Context.CloseAsync();
    }

    /// <summary>
    /// Con <paramref name="entreTeclasMs"/> nulo va a velocidad de máquina esperando en cada paso a que el foco llegue (tiempo por tecla);
    /// con un valor, digita a ese ritmo sin mirar la pantalla y sólo espera tras la cuenta, que es una consulta al servidor.
    /// </summary>
    private async Task<LineasDeCompraMedicion.Corrida> CorrerAsync(IPage pagina, CooperativaContable coop, string motor, string modo, int lineas, int? entreTeclasMs)
    {
        var sf = motor == "sf";
        await Sesion.IrAsync(pagina, $"/experimento/lineas-de-comprobante?motor={motor}{(sf ? "&v=f" : "")}");
        await pagina.Locator("#experimento-datos").WaitForAsync();
        if (sf) await pagina.WaitForFunctionAsync(En("Cuenta", 0));
        else await pagina.Locator(".pagina table tbody tr").First.Locator("input").First.FocusAsync();
        await Instrumentos.ReiniciarAsync(pagina);

        var avanza = sf ? "Tab" : "Enter";
        var pasos = new Dictionary<string, List<double>> { ["cuenta→débito"] = [], ["débito→crédito"] = [], ["crédito→detalle"] = [], ["detalle→línea"] = [] };
        var escribir = new KeyboardTypeOptions { Delay = entreTeclasMs ?? 0 };
        var teclas = 0;
        var reloj = Stopwatch.StartNew();
        for (var i = 0; i < lineas; i++)
        {
            var (cuenta, valor, detalle) = Linea(coop, i);
            await pagina.Keyboard.TypeAsync(cuenta, escribir);
            if (sf)
            {
                pasos["cuenta→débito"].Add(await PasoAsync(pagina, avanza, En("Debito", i)));
                teclas += cuenta.Length + 1;
            }
            else
            {
                // La grilla propia resuelve la cuenta y salta a lo que la cuenta pide: aquí, la sucursal; un Enter más y está en el débito.
                var aSucursal = await PasoAsync(pagina, avanza, Celda(5, i + 1));
                pasos["cuenta→débito"].Add(aSucursal + await PasoAsync(pagina, avanza, Celda(6, i + 1)));
                teclas += cuenta.Length + 2;
            }
            await pagina.Keyboard.TypeAsync(valor, escribir);
            if (entreTeclasMs is { } ms)
            {
                await Task.Delay(ms); await pagina.Keyboard.PressAsync(avanza);
                await Task.Delay(ms); await pagina.Keyboard.PressAsync(avanza);
                await Task.Delay(ms); await pagina.Keyboard.TypeAsync(detalle, escribir);
                await Task.Delay(ms);
                await PasoAsync(pagina, avanza, sf ? En("Cuenta", i + 1) : Celda(1, i + 2));
            }
            else
            {
                pasos["débito→crédito"].Add(await PasoAsync(pagina, avanza, sf ? En("Credito", i) : Celda(7, i + 1)));
                pasos["crédito→detalle"].Add(await PasoAsync(pagina, avanza, sf ? En("Detalle", i) : Celda(9, i + 1)));
                await pagina.Keyboard.TypeAsync(detalle, escribir);
                pasos["detalle→línea"].Add(await PasoAsync(pagina, avanza, sf ? En("Cuenta", i + 1) : Celda(1, i + 2)));
            }
            teclas += valor.Length + detalle.Length + 3;
        }
        reloj.Stop();
        await Sesion.PantallaListaAsync(pagina);

        var lectura = await Instrumentos.LeerAsync(pagina);
        var json = await pagina.Locator("#experimento-datos").InnerTextAsync();
        var datos = JsonSerializer.Deserialize<List<Fila>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var bien = 0;
        string? primerError = null;
        for (var i = 0; i < lineas; i++)
        {
            var (cuenta, valor, detalle) = Linea(coop, i);
            var esperada = new Fila(cuenta, decimal.Parse(valor), 0m, detalle);
            var obtenida = i < datos.Count ? datos[i] : null;
            if (obtenida == esperada) bien++;
            else primerError ??= $"línea {i + 1}: esperada {esperada}, obtenida {(obtenida is null ? "(falta)" : obtenida.ToString())}";
        }
        if (primerError is not null)
            await pagina.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(Instrumentos.CarpetaDeResultados(), $"lineas-de-comprobante-{motor}-{modo}-{DateTime.Now:HHmmss}.png") });
        var total = reloj.Elapsed.TotalMilliseconds;
        return new LineasDeCompraMedicion.Corrida(motor, modo, Math.Round(total), teclas, Math.Round(total / teclas, 2), bien, lineas, primerError,
            Instrumentos.Resumir(lectura), pasos.Where(p => p.Value.Count > 0).ToDictionary(p => p.Key, p => Math.Round(Instrumentos.Mediana(p.Value), 1)));
    }

    private sealed record Fila(string? C, decimal D, decimal H, string? T);

    private static (string Cuenta, string Valor, string Detalle) Linea(CooperativaContable coop, int i) =>
        (coop.Cuentas[i % coop.Cuentas.Count], (1500 + i).ToString(), $"pago {i + 1:00}");

    /// <summary>Syncfusion: el foco está en el editor de esa columna, en esa fila (la tabla de contenido no tiene fila de títulos).</summary>
    private static string En(string columna, int fila) =>
        $"() => {{ const e = document.activeElement; const td = e && e.closest && e.closest('td'); return !!td && e.id === '{columna}' && td.parentElement.rowIndex === {fila}; }}";

    /// <summary>La grilla propia: el foco está en un campo de esa celda (columna y fila de la tabla, con la de títulos en 0).</summary>
    private static string Celda(int columna, int fila) =>
        $"() => {{ const e = document.activeElement; const td = e && e.closest && e.closest('td'); return !!td && td.cellIndex === {columna} && td.parentElement.rowIndex === {fila}; }}";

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
        await pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)))");
        return tardo;
    }
}
