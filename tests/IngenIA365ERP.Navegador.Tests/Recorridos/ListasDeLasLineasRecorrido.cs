using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T431): cuánto cuesta una lista desplegable. El mismo XML de 30 líneas se lee en la compra directa, cuyas líneas no llevan
/// ninguna, y en la factura, que lleva una por línea (la recepción), con la pantalla de hoy y con la del kit. Lo que tarda de más la factura
/// sobre la compra directa es lo de sus 30 listas. Sólo mide: no guarda nada y no pone un límite.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ListasDeLasLineasRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeComprasConElKit(producto, salida, "listas-de-las-lineas")
{
    private const int Cuantas = 30;

    [Fact]
    public async Task Treinta_lineas_con_lista_y_sin_lista_en_las_dos_versiones()
    {
        var coop = await PilotoComercial.DeLasVentanasDeComprasConElKitAsync(Producto);
        await VentanasDelUsuarioAsync(coop, "[]");
        await EntrarAsync(coop.Administrador);
        await RecorrerAsync(coop, new Tiempos("compras-30-lineas"), false);
        await ConElKitAsync(coop, async () =>
        {
            // El interruptor se lee al cargar la aplicación.
            await Pagina.ReloadAsync();
            await RecorrerAsync(coop, new Tiempos("compras-30-lineas-kit"), true);
        });
        SinErrores();
    }

    private async Task RecorrerAsync(PilotoComercial coop, Tiempos tiempos, bool conElKit)
    {
        // P2 a P6 tienen una sola unidad: la compra directa no dibuja ninguna lista en sus líneas.
        var inv = coop.Ventas.Inv;
        var xml = Xml(coop.DocumentoDelProveedor, "XL", conElKit ? "9002" : "9001", 0m, [.. Enumerable.Range(0, Cuantas)
            .Select(i => new LineaXml($"L-{i}", $"LINEA {i + 1}", 1m, 1000m, inv.P($"P{2 + i % 5}").CodigoDeBarras))]);
        Cronometro = tiempos;

        await IrAsync("/compras/compra-directa");
        await LeerXmlAsync(xml);
        await AvisoAsync($"leída: {Cuantas} línea(s)");
        if (conElKit) await ElegirAsync(Contenido, "Bodega que recibe", "PRIN · Bodega principal");
        else await Campo(Contenido, "Bodega que recibe").SelectOptionAsync(new SelectOptionValue { Label = "PRIN · Bodega principal" });
        await ListaAsync();
        await tiempos.MedirAsync("30 líneas sin lista: aparecen", async () =>
        {
            await BotonAsync(Contenido, "Leer los productos");
            await Expect(Lineas).ToHaveCountAsync(Cuantas);
            await AsentadasAsync();
        });
        await Expect(Lineas.Locator("select, .e-ddl")).ToHaveCountAsync(0);
        await EnterEnLasLineasAsync("compra", "sin lista");

        await IrAsync("/compras/facturas-proveedor/nueva");
        var seguir = Pagina.Locator(".e-dialog.e-popup-open").GetByRole(AriaRole.Button, new() { Name = "Salir sin guardar" });
        if (await seguir.CountAsync() > 0) await seguir.ClickAsync();
        // Leer el XML va al servidor: se mide desde que contesta hasta que las líneas están a la vista.
        var contesto = Pagina.WaitForResponseAsync(r => r.Url.EndsWith("/prefill", StringComparison.Ordinal));
        await LeerXmlAsync(xml);
        await contesto;
        await tiempos.MedirAsync("30 líneas con lista: aparecen", async () =>
        {
            await Expect(Lineas.Locator("select, .e-ddl")).ToHaveCountAsync(Cuantas);
            await AsentadasAsync();
        });
        await ListaAsync();
        await EnterEnLasLineasAsync("factura", "con lista");
        Cronometro = null;
        tiempos.Guardar(Salida);
    }

    /// <summary>Enter de la cantidad al precio y al descuento, y de vuelta al producto, en cinco líneas: cada Enter guarda el valor y redibuja la ventana.</summary>
    private async Task EnterEnLasLineasAsync(string prefijo, string cual)
    {
        for (var i = 0; i < 5; i++)
        {
            await EscribirEnAsync(Contenido.Locator($"#{prefijo}-linea-{i}-cantidad"), "3");
            await TeclaAsync("Enter");
            await CursorEnCeldaAsync(".lineas-comerciales table.data-grid", i + 1, prefijo == "compra" ? 4 : 5, $"Enter en la cantidad, 30 líneas {cual}");
        }
    }

    private Task AsentadasAsync() => Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
}
