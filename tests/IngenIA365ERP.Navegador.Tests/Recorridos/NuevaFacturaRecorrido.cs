using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 8 — Nueva factura (<c>/ventas/facturas/nueva</c>): el cliente con F4, una línea por código y otra con el lector, el
/// pago de contado en los medios (F10) y confirmar (F10); Enter abre una nueva. Los pagos en efectivo van a la caja del punto de
/// venta que la siembra deja abierta al administrador. En la cantidad el punto es siempre decimal: «1.500» es 1,5 (decisión del dueño, 2026-12-15).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class NuevaFacturaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "nueva-factura")
{
    private const string CampoDelProducto = "#factura-producto";
    private const string Lineas = ".lineas-comerciales table.data-grid";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cliente_dos_lineas_pago_de_contado_y_confirmar(bool conElKit)
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        // La versión con el kit (T446), detrás del interruptor, hace el mismo recorrido.
        await VentanasDelUsuarioAsync(coop, conElKit ? "[\"nueva-factura\"]" : "[]");
        try { await RecorrerAsync(coop, conElKit); }
        finally { if (conElKit) await VentanasDelUsuarioAsync(coop, "[]"); }
    }

    private async Task RecorrerAsync(PilotoComercial coop, bool conElKit)
    {
        string Foto(string nombreDeLaFoto) => conElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;
        var inventario = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);
        var tiempos = Cronometro = new Tiempos(conElKit ? "nueva-factura-kit" : "nueva-factura");
        await IrAsync("/ventas/facturas/nueva");

        var contenido = Pagina.Locator(".erp-content");
        var titulo = contenido.Locator(".page-header h1, .page-header h3");
        var lineas = contenido.Locator(Lineas + " tbody tr[data-linea]");
        var pie = contenido.Locator(".ventana-pie");

        // ---- La factura vacía ----
        await Expect(titulo).ToContainTextAsync("Nueva factura de venta");
        // Al llegar, el cursor queda en el campo del producto (036: antes no quedaba en ningún campo).
        await CursorEnAsync(CampoDelProducto, "al llegar a la factura");
        await Expect(pie).ToContainTextAsync("Agregue el primer producto");
        // La mercancía sale del punto de venta 1, donde la siembra dejó existencias.
        if (conElKit) await CamposDelKit.ElegirAsync(contenido, "Bodega", "PV1 · Punto de venta 1");
        else await contenido.Locator("label", new() { HasText = "Bodega *" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Label = "PV1 · Punto de venta 1" });
        await ListaAsync();
        await CapturaAsync(Foto("factura-vacia"), Fechas(contenido));

        // ---- F4 busca al cliente; al elegirlo el cursor vuelve al campo del producto ----
        await TeclaAsync("F4");
        var buscar = await DialogoAbiertoAsync("F4 (cliente)");
        await Expect(buscar.Locator(".e-dlg-header")).ToHaveTextAsync("Buscar cliente (F4)");
        await DigitarAsync(coop.DocumentoDelCliente, "documento del cliente");
        await buscar.Locator("[role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(contenido).ToContainTextAsync(PilotoComercial.NombreDelCliente);
        await CursorEnAsync(CampoDelProducto, "al elegir el cliente");

        // ---- Línea 1, por código: el cursor pasa a su cantidad; Enter a precio, descuento y de vuelta al producto ----
        await DigitarAsync("P2", "código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-cantidad", "Enter con el código del producto");
        await Expect(lineas).ToHaveCountAsync(1);
        // 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal, «1.500» es 1,5. Se prueba y se le pone su cantidad.
        await DigitarAsync("1.500", "cantidad con punto decimal");
        await TeclaAsync("Enter");
        await Expect(Pagina.Locator("#linea-0-cantidad")).ToHaveValueAsync("1,5000");
        await CursorEnAsync("#linea-0-precio", "Enter en la cantidad");
        // Con el equipo ocupado se alcanza a escribir antes de que el campo seleccione su contenido: lo escrito no se puede borrar.
        var seleccionado = await Pagina.EvaluateAsync<string>("""
            async () => {
              const campo = document.querySelector('#linea-0-cantidad');
              campo.focus();
              campo.select();
              document.execCommand('insertText', false, '1.');
              await new Promise(r => setTimeout(r, 50));
              return campo.value + '|' + campo.value.slice(campo.selectionStart, campo.selectionEnd);
            }
            """);
        seleccionado.Should().Be("1.|", "lo que se alcanzó a escribir queda sin seleccionar, o la tecla siguiente lo borraría");
        await TeclaAsync("Control+A");
        await DigitarValorAsync("2", "cantidad de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-precio", "Enter en la cantidad");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-descuento", "Enter en el precio (vacío: el de la lista)");
        await TeclaAsync("Enter");
        await CursorEnAsync(CampoDelProducto, "Enter en el descuento");

        // ---- Línea 2, con el lector sobre el campo del producto ----
        await LectorAsync(inventario.P("P3").CodigoDeBarras);
        await CursorEnAsync("#linea-1-cantidad", "el lector sobre el campo del producto");
        await Expect(lineas).ToHaveCountAsync(2);
        await TeclaAsync("F3");
        await CursorEnAsync(CampoDelProducto, "F3 (línea nueva)");

        // El borrador se guarda solo: la dirección pasa a llevar el documento y el pie muestra el total.
        await Pagina.WaitForURLAsync(new Regex(@"/ventas/facturas/nueva\?documento=[0-9a-f-]{36}$"));
        await ListaAsync();
        await Expect(pie).ToContainTextAsync("Total");
        await Expect(pie).ToContainTextAsync("sin registrar");
        await CapturaAsync(Foto("factura-con-lineas"), Fechas(contenido));

        // ---- F10 abre los medios de pago con el cursor en el valor ----
        await TeclaAsync("F10");
        await CursorEnAsync("input[id^='valor-del-abono']", "F10");
        var cobro = await DialogoAbiertoAsync("F10 (medios de pago)");
        await Expect(cobro.Locator(".e-dlg-header")).ToContainTextAsync("Medios de pago · factura");
        await CursorEnAsync("input[id^='valor-del-abono']", "con los medios ya abiertos");
        var aPagar = (await cobro.Locator(".cobro-a-pagar strong").InnerTextAsync()).Trim();
        aPagar.Should().MatchRegex(@"^\d{1,3}(\.\d{3})*$", "el valor a pagar de la factura");
        await Expect(pie).ToContainTextAsync($"a pagar {aPagar}");
        await CapturaDeAsync(cobro, Foto("medios"));

        // De contado, en efectivo y lo justo: Enter pasa a los medios y otro Enter registra el marcado, que es el efectivo.
        await DigitarValorAsync(Regex.Replace(aPagar, "[^0-9]", ""), "lo que paga en efectivo");
        await TeclaAsync("Enter");
        await CursorEnAsync("[id^='barra-de-medios']", "Enter en el valor");
        await Expect(cobro.Locator(conElKit ? "[data-medio=marcado]" : ".boton-de-medio.marcado")).ToContainTextAsync("Efectivo");
        await Task.Delay(300); // con el kit, un Enter pegado al anterior no registra el pago (data-sin-rebote)
        await TeclaAsync("Enter");
        await Expect(cobro.Locator(conElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr")).ToHaveCountAsync(1);
        await Expect(cobro.Locator(".cobro-completo")).ToBeVisibleAsync();
        await CursorEnAsync("#factura-cobro-confirmar", "Enter en el medio");

        // ---- F10 confirma: la pantalla se queda con el resultado y el cursor en «Nueva factura» ----
        await TeclaAsync("F10");
        // El cursor se mira primero: lo demás se comprueba a pasos de hasta un segundo y alargaría la medida.
        await CursorEnAsync("#factura-nueva", "F10 (confirmar)");
        var confirmada = Pagina.Locator(".e-toast", new() { HasTextRegex = new Regex(@"Factura .+ confirmada\.") }).First;
        await confirmada.WaitForAsync();
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(titulo).ToContainTextAsync("Factura ");
        await Expect(contenido.Locator(".info-card.ventana-aviso")).ToContainTextAsync("confirmada.");
        await CursorEnAsync("#factura-nueva", "con la factura ya confirmada");
        await ListaAsync();
        // El número de la factura depende de cuántas ventas hizo antes la corrida (el punto de venta usa el mismo tipo).
        await CapturaAsync(Foto("factura-confirmada"), [titulo, contenido.Locator(".info-card.ventana-aviso p"), .. Fechas(contenido)]);

        // ---- Enter abre una nueva ----
        await TeclaAsync("Enter");
        await Expect(titulo).ToContainTextAsync("Nueva factura de venta");
        await Expect(lineas).ToHaveCountAsync(0);

        tiempos.Guardar(Salida);
        SinErrores();
    }
}
