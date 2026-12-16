using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Ventas;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Las cantidades de Ventas e Inventario se leen como en Compras (decisión del dueño, 2026-12-15): el punto y la coma son el decimal y
/// mil quinientos se escribe «1500». Hasta ese día usaban el campo numérico del navegador, que según el equipo leía «1,5» como 15. La ventana
/// «Cantidad» del punto de venta la prueba <see cref="PuntoDeVentaRecorrido"/> y Compras, <see cref="ComprasRecorrido"/>.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class CantidadesRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "cantidades")
{
    /// <summary>Lo escrito y cómo queda al salir: sin puntos de miles, y con decimales sólo si los hay. El último es el que queda.</summary>
    private static readonly (string Escrito, string Mostrado)[] Casos = [("1.500", "1,5000"), ("0.125", "0,1250"), ("1,5", "1,5000"), ("1500", "1500")];

    private ILocator Contenido => Pagina.Locator(".erp-content");
    private ILocator PrimeraFila => Contenido.Locator("table.data-grid tbody tr").First;

    [Fact]
    public async Task Cotizacion_y_nota_credito()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        var inventario = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);

        // ---- La cotización: el teclado de la línea sigue igual y lo leído llega al cálculo ----
        await IrAsync("/ventas/cotizaciones");
        await Contenido.Locator("button", new() { HasText = "Nueva cotización" }).First.ClickAsync();
        await ListaAsync();
        await AgregarConCodigoAsync("P2");
        var cantidad = Pagina.Locator("input[id$='-linea-0-cantidad']");
        await CursorEnAsync("input[id$='-linea-0-cantidad']", "al elegir el producto en la cotización");
        foreach (var (escrito, mostrado) in Casos)
        {
            await PonerCursorAsync("input[id$='-linea-0-cantidad']");
            await TeclaAsync("Control+A");
            await DigitarAsync(escrito, $"cantidad «{escrito}» en la cotización");
            await TeclaAsync("Enter");
            await CursorEnAsync("input[id$='-linea-0-precio']", "Enter en la cantidad");
            await Expect(cantidad).ToHaveValueAsync(mostrado);
        }
        // 1.500 × 5.950 (IVA incluido).
        await Expect(Pagina.Locator(".pie-de-totales .pos-a-pagar")).ToContainTextAsync("8.925.000");
        // Al volver al campo, lo escrito reemplaza la cantidad; una ráfaga del lector sobre ella agrega otra línea y no la cambia.
        await PonerCursorAsync("input[id$='-linea-0-cantidad']");
        await DigitarAsync("3", "la cantidad seleccionada se reemplaza");
        await LectorAsync(inventario.P("P3").CodigoDeBarras);
        await CursorEnAsync("input[id$='-linea-1-cantidad']", "el lector sobre una cantidad");
        await Expect(cantidad).ToHaveValueAsync("3");

        // ---- La nota crédito sobre una venta del punto de venta ----
        Guid venta;
        using (var http = Producto.Api.CreateClient())
        {
            var sesion = await EscenarioDeVentas.SesionAsync(http, coop.Token, coop.Ventas.Caja1);
            venta = (await coop.Ventas.VentaDeContadoAsync(http, coop.Token, sesion, "P4")).GetProperty("documentPublicId").GetGuid();
        }
        await IrAsync($"/ventas/notas-credito/nueva?origen={venta}");
        await ComprobarAsync("Nota crédito", PrimeraFila.Locator("td").Nth(4).Locator("input"));

        SinErrores();
    }

    [Fact]
    public async Task Ajuste_traslado_conteo_y_bodega()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        var inventario = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);

        await IrAsync("/inventario/ajustes/nuevo");
        await ElegirAsync("Tipo *", "AJP");
        await ElegirAsync("Bodega *", "PRIN");
        await AgregarConCodigoAsync("P1");
        var delAjuste = PrimeraFila.Locator("td").Nth(3).Locator("input");
        await ComprobarAsync("Ajuste", delAjuste);
        // Lo que se guarda es mil quinientos, y salir del campo sigue guardando el borrador.
        (await CantidadEnviadaAsync("/api/inventory/adjustments", () =>
            Contenido.Locator("button", new() { HasText = "Guardar" }).First.ClickAsync())).Should().Be(1500m);
        await ListaAsync();
        await EnfocarAsync(delAjuste);
        await TeclaAsync("Control+A");
        await DigitarAsync("2000", "otra cantidad en el ajuste guardado");
        (await CantidadEnviadaAsync("/api/inventory/adjustments/", () => TeclaAsync("Tab"))).Should().Be(2000m);
        await ListaAsync();
        await Expect(delAjuste).ToHaveValueAsync("2000");

        await IrAsync("/inventario/traslados/nuevo");
        await ElegirAsync("Tipo *", "TRD");
        await ElegirAsync("Origen *", "PV1");
        await ElegirAsync("Destino *", "PRIN");
        await AgregarConCodigoAsync("P1");
        await ComprobarAsync("Traslado", PrimeraFila.Locator("td").Nth(3).Locator("input"));

        await IrAsync($"/inventario/bodegas/{inventario.Bodega("PV1")}");
        await Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item", new() { HasText = "Mínimos" }).ClickAsync();
        foreach (var etiqueta in new[] { "Mínimo", "Punto de reorden", "Máximo" }) await ComprobarAsync($"Bodega, {etiqueta}", Campo(etiqueta));

        // El conteo: admite negativos (corrigen una lectura) y, con una cantidad que no se entiende, no toma la lectura.
        var conteo = await ConteoAbiertoAsync(coop);
        try
        {
            await IrAsync($"/inventario/conteos/{conteo}");
            var porLectura = Campo("Cantidad por lectura");
            await ComprobarAsync("Conteo", porLectura);
            var codigo = Campo("Código (lector");
            await EscribirAsync(porLectura, "1,23456", "cinco decimales en el conteo");
            await EnfocarAsync(codigo);
            await DigitarAsync("SIN-LEER", "código con la cantidad mal escrita");
            await TeclaAsync("Enter");
            await NoSeHizoNadaAsync(porLectura, "Admite hasta 4 decimales.", "Enter en el código del conteo");
            await Expect(Contenido).ToContainTextAsync("0 lectura(s) sin enviar");
            await EscribirAsync(porLectura, "-2", "cantidad negativa en el conteo");
            await EnfocarAsync(codigo);
            await TeclaAsync("Enter");
            await Expect(Contenido).ToContainTextAsync("1 lectura(s) sin enviar");
        }
        finally
        {
            using var http = Producto.Api.CreateClient();
            await InventarioE2E.ExitoAsync(http, coop.Token, HttpMethod.Post, $"/api/inventory/counts/{conteo}/discard", new { reason = "Fin del recorrido" });
        }

        SinErrores();
    }

    [Fact]
    public async Task Ficha_del_producto_y_promociones()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);

        await IrAsync($"/inventario/productos/{coop.Ventas.Inv.P("P2").Id}");
        await ComprobarAsync("Ficha, peso", Campo("Peso (kg)"));
        await ComprobarAsync("Ficha, volumen", Campo("Volumen (l)"));
        await Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item", new() { HasText = "Unidades" }).ClickAsync();
        await Contenido.Locator("label", new() { HasText = "Se vende o compra en varias unidades" }).Locator("input").CheckAsync();
        await ComprobarAsync("Ficha, factor", Campo("Factor"), [("0.125", "0,125000"), ("12,5", "12,500000"), ("1.500", "1,500000"), ("1500", "1500")]);

        await IrAsync("/ventas/promociones");
        await Contenido.Locator("button", new() { HasText = "Nueva promoción" }).First.ClickAsync();
        var clase = Contenido.Locator("label", new() { HasText = "Clase *" }).Locator("select");
        await clase.SelectOptionAsync("3");
        await ComprobarAsync("Promociones, lleve", Campo("Lleve *"));
        await ComprobarAsync("Promociones, pague", Campo("Pague *"));
        await clase.SelectOptionAsync("4");
        await Contenido.Locator("button", new() { HasText = "Agregar tramo" }).ClickAsync();
        await ComprobarAsync("Promociones, tramo", Contenido.Locator("table.data-grid").First.Locator("tbody input").First);

        SinErrores();
    }

    // ------------------------------------------------------------------------------------------ ayudantes --

    private async Task ComprobarAsync(string donde, ILocator campo, (string Escrito, string Mostrado)[]? casos = null)
    {
        foreach (var (escrito, mostrado) in casos ?? Casos)
        {
            await EscribirAsync(campo, escrito, $"{donde}: «{escrito}»");
            await TeclaAsync("Tab");
            await Expect(campo).ToHaveValueAsync(mostrado);
        }
    }

    private async Task EscribirAsync(ILocator campo, string texto, string paso)
    {
        await EnfocarAsync(campo);
        await TeclaAsync("Control+A");
        await DigitarAsync(texto, paso);
    }

    /// <summary>Da el foco y espera dos cuadros: la capa de teclado selecciona el contenido un instante después de recibirlo, y una tecla mandada antes se pierde.</summary>
    private async Task EnfocarAsync(ILocator campo)
    {
        await campo.FocusAsync();
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
    }

    private async Task AgregarConCodigoAsync(string codigo)
    {
        await EnfocarAsync(Contenido.Locator(".selector-de-producto input").First);
        await DigitarAsync(codigo, $"código {codigo}");
        await TeclaAsync("Enter");
        await ListaAsync();
    }

    private async Task ElegirAsync(string etiqueta, string codigo)
    {
        var lista = Contenido.Locator("label", new() { HasText = etiqueta }).Locator("select").First;
        // Las opciones llegan del servidor: se espera la que se busca, no la que haya al mirar.
        var opcion = lista.Locator("option", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(codigo)}") }).First;
        await opcion.WaitForAsync(new() { State = WaitForSelectorState.Attached });
        await lista.SelectOptionAsync(new SelectOptionValue { Label = await opcion.InnerTextAsync() });
        await ListaAsync();
    }

    private ILocator Campo(string etiqueta) => Contenido.Locator("label", new() { HasText = etiqueta }).Locator("input").First;

    /// <summary>La cantidad de la primera línea en la petición que provoca <paramref name="accion"/>.</summary>
    private async Task<decimal> CantidadEnviadaAsync(string ruta, Func<Task> accion)
    {
        var peticion = await Pagina.RunAndWaitForRequestAsync(accion, r => r.Method is "POST" or "PUT" && r.Url.Contains(ruta, StringComparison.Ordinal));
        var cuerpo = JsonDocument.Parse(peticion.PostData!).RootElement;
        return cuerpo.GetProperty("lines")[0].GetProperty("quantity").GetDecimal();
    }

    /// <summary>Un conteo abierto en PV2, donde ningún otro recorrido mueve nada: abierto, bloquea los movimientos de lo que cuenta.</summary>
    private async Task<Guid> ConteoAbiertoAsync(PilotoComercial coop)
    {
        var inventario = coop.Ventas.Inv;
        using var http = Producto.Api.CreateClient();
        await inventario.AjusteConfirmadoAsync(http, coop.Token, "AJP", "PV2", [new("P5", 1, 4_000m)]);
        var ubicaciones = await InventarioE2E.GetAsync(http, coop.Token, $"/api/inventory/warehouses/{inventario.Bodega("PV2")}/locations");
        var ubicacion = ubicaciones.EnumerateArray().Single(l => l.GetProperty("isDefault").GetBoolean()).GetProperty("publicId").GetGuid();
        var borrador = await InventarioE2E.BorradorAsync(http, coop.Token, "/api/inventory/counts", new
        {
            documentTypePublicId = inventario.Tipos["CON"], warehousePublicId = inventario.Bodega("PV2"), kind = "Cyclic", blind = false,
            scope = "Location", locationPublicIds = new[] { ubicacion },
        });
        var id = borrador.GetProperty("publicId").GetGuid();
        await InventarioE2E.ExitoAsync(http, coop.Token, HttpMethod.Post, $"/api/inventory/counts/{id}/open", new { });
        return id;
    }
}
