using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T431): la compra directa y la factura de proveedor con el interruptor encendido, sobre la versión hecha con el kit: las mismas
/// teclas, esperas y documentos de <see cref="ComprasRecorrido"/>, contra el servidor de la prueba. Al terminar, el interruptor queda apagado.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ComprasConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeComprasConElKit(producto, salida, "compras-kit")
{
    private const string Tabla = "table.data-grid";

    [Fact]
    public async Task Con_el_kit_compra_directa_con_el_lector_y_factura_que_se_recibe_al_confirmar()
    {
        var coop = await PilotoComercial.DeLaCompraConElKitAsync(Producto);
        await ConElKitAsync(coop, () => RecorrerAsync(coop));
    }

    private async Task RecorrerAsync(PilotoComercial coop)
    {
        var inventario = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSeManda();
        var tiempos = Cronometro = new Tiempos("compras-kit");

        var contenido = Pagina.Locator(".erp-content");
        var lineas = contenido.Locator(Tabla).First.Locator("tbody tr");

        // =====================================================================================================================
        // La compra directa
        // =====================================================================================================================
        await tiempos.MedirAsync("abrir «Compra directa»", async () =>
        {
            await IrAsync("/compras/compra-directa");
            await Expect(contenido).ToContainTextAsync("Paso 1 de 3");
        });
        // Al llegar, el cursor queda en el buscador del proveedor (036: antes no quedaba en ningún campo).
        await CursorEnAsync(BuscadorDelProveedor, "al llegar a la compra directa");
        await CapturaAsync("compra-directa-paso-1", Fechas(contenido));

        // ---- Paso 1: el proveedor por su documento, la bodega y los datos de la factura, con Enter de campo en campo ----
        await DigitarAsync(coop.DocumentoDelProveedor, "documento del proveedor");
        await Pagina.Locator(".lista-de-busqueda [role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        await Expect(contenido.Locator(".persona-chip")).ToContainTextAsync(PilotoComercial.NombreDelProveedor);
        await ListaAsync();

        // Al elegir al proveedor, el cursor pasa a la bodega (036: antes se perdía, porque el buscador se cambia por la persona).
        await CursorEnEtiquetaAsync("Bodega que recibe", "al elegir el proveedor");
        await ElegirAsync(contenido, "Bodega que recibe", "PRIN · Bodega principal");
        await ListaAsync();
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Tipo de recepción", "Enter en la bodega");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Tipo de factura", "Enter en el tipo de recepción");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Fecha", "Enter en el tipo de factura");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Prefijo de la factura", "Enter en la fecha");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Número de la factura", "Enter en el prefijo");
        await DigitarAsync("1001", "número de la factura");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("CUFE", "Enter en el número");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Emisión", "Enter en el CUFE");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Forma de pago", "Enter en la emisión");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Factura electrónica", "Enter en la forma de pago");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Remisión o guía", "Enter en la casilla de factura electrónica");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Leer los productos", "Enter en la remisión");
        await TeclaAsync("Enter");

        // ---- Paso 2: el cursor nace en el campo del producto ----
        await CursorEnAsync("#compra-producto", "Enter en «Leer los productos»");
        await Expect(contenido).ToContainTextAsync("Paso 2 de 3");

        // Línea 1, por código: el producto tiene dos unidades y la ventana pregunta cuál; Enter toma la propuesta.
        await DigitarAsync("P1", "código del producto");
        await TeclaAsync("Enter");
        var unidades = await DialogoAbiertoAsync("Enter con el código de un producto de dos unidades");
        await CursorEnBotonAsync("CAJA12", "la ventana de unidades");
        await CapturaDeAsync(unidades, "compra-directa-unidad");
        await TeclaAsync("Enter");
        await CursorEnAsync("#compra-linea-0-cantidad", "Enter en la unidad");
        await Expect(lineas).ToHaveCountAsync(1);
        await DigitarValorAsync("5", "cantidad de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 1, 4, "Enter en la cantidad");
        await DigitarValorAsync("1500", "precio de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 1, 5, "Enter en el precio");
        await TeclaAsync("Enter");
        await CursorEnAsync("#compra-producto", "Enter en el descuento");

        // Línea 2, con el lector sobre el campo del producto: la ráfaga agrega la línea y deja el cursor en su cantidad.
        await LectorAsync(inventario.P("P2").CodigoDeBarras);
        await CursorEnAsync("#compra-linea-1-cantidad", "el lector sobre el campo del producto");
        await Expect(lineas).ToHaveCountAsync(2);

        // Línea 3, con el lector cuando el cursor está en una cantidad: la ráfaga no se queda en la cantidad, agrega la línea.
        await LectorAsync(inventario.P("P3").CodigoDeBarras);
        await CursorEnAsync("#compra-linea-2-cantidad", "el lector sobre una cantidad");
        await Expect(lineas).ToHaveCountAsync(3);
        await Expect(contenido.Locator("#compra-linea-1-cantidad")).ToHaveValueAsync("1");
        await DigitarValorAsync("2", "cantidad de la línea 3");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 3, 4, "Enter en la cantidad de la línea 3");
        await DigitarValorAsync("800", "precio de la línea 3");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 3, 5, "Enter en el precio de la línea 3");
        await TeclaAsync("Enter");
        await CursorEnAsync("#compra-producto", "Enter en el descuento de la línea 3");

        // 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal, como la coma, y los miles se escriben sin separar. Se
        // prueba en la línea 2 y se le devuelve su cantidad.
        var cantidadDeLaLinea2 = contenido.Locator("#compra-linea-1-cantidad");
        foreach (var (escrito, mostrado) in new[] { ("0.125", "0.1250"), ("1.500", "1.5000"), ("15.680", "15.6800"), ("1,5", "1.5000"), ("1500", "1500") })
        {
            await PonerCursorAsync("#compra-linea-1-cantidad");
            await TeclaAsync("Control+A");
            await DigitarAsync(escrito, $"cantidad «{escrito}» en la línea 2");
            await TeclaAsync("Enter");
            await Expect(cantidadDeLaLinea2).ToHaveValueAsync(mostrado);
        }
        // Ida y vuelta: corregir el último dígito de lo que muestra el campo cambia ese dígito y nada más.
        await PonerCursorAsync("#compra-linea-1-cantidad");
        await TeclaAsync("End");
        await TeclaAsync("Backspace");
        await Pagina.Keyboard.TypeAsync("5");
        await TeclaAsync("Enter");
        await Expect(cantidadDeLaLinea2).ToHaveValueAsync("1505");
        await PonerCursorAsync("#compra-linea-1-cantidad");
        await TeclaAsync("Control+A");
        await DigitarValorAsync("1", "la cantidad de la línea 2 vuelve a 1");
        await TeclaAsync("Enter");
        await Expect(cantidadDeLaLinea2).ToHaveValueAsync("1");

        // El precio de la línea 2, volviendo a ella.
        await PonerCursorAsync("#compra-linea-1-cantidad");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 2, 4, "Enter en la cantidad de la línea 2");
        await DigitarValorAsync("1200", "precio de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 2, 5, "Enter en el precio de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnAsync("#compra-producto", "Enter en el descuento de la línea 2");

        await ListaAsync();
        await Expect(contenido).ToContainTextAsync(new Regex(@"3 líneas · cantidad 8 · subtotal 10[.,]300"));
        await Expect(contenido).ToContainTextAsync(new Regex(@"Impuestos 1[.,]957[.,]00\s*·\s*Total 12[.,]257"));
        await CapturaAsync("compra-directa-lineas");

        // ---- F10 confirma: paso 3, el resultado ----
        await tiempos.MedirAsync("F10 en la compra directa", async () =>
        {
            await TeclaAsync("F10");
            await Expect(contenido).ToContainTextAsync("Paso 3 de 3");
        });
        await Expect(contenido).ToContainTextAsync("Compra confirmada.");
        await Expect(contenido).ToContainTextAsync("Recepción 1 · factura 1 del proveedor 1001");
        var compra = Ultimo("/direct");
        compra.Clave.Should().NotBeNullOrEmpty("toda escritura lleva su clave");
        compra.Cuerpo!["receipt"]!["lines"]!.AsArray().Select(l => ((Guid)l!["productPublicId"]!, (decimal)l["quantity"]!, (decimal)l["unitPrice"]!)).Should()
            .Equal((inventario.P("P1").Id, 5m, 1500m), (inventario.P("P2").Id, 1m, 1200m), (inventario.P("P3").Id, 2m, 800m));
        await Expect(contenido.Locator("button", new() { HasText = "Otra compra" })).ToBeVisibleAsync();
        await CapturaAsync("compra-directa-resultado");

        // =====================================================================================================================
        // La factura de proveedor
        // =====================================================================================================================
        await tiempos.MedirAsync("abrir «Factura de proveedor»", async () =>
        {
            await IrAsync("/compras/facturas-proveedor/nueva");
            await Expect(contenido.Locator("h1").First).ToHaveTextAsync("Registrar factura de proveedor");
        });
        // Al llegar, el cursor queda en el buscador del proveedor (036: antes no quedaba en ningún campo).
        await CursorEnAsync(BuscadorDelProveedor, "al llegar a la factura de proveedor");
        await CapturaAsync("factura-vacia", Fechas(contenido));

        // ---- F4 busca al proveedor entre todas las personas, como el campo «Proveedor» (decisión del dueño, 2026-12-14) ----
        await tiempos.MedirAsync("F4 abre «Buscar proveedor»", async () =>
        {
            await TeclaAsync("F4");
            await Expect(Dialogo.Locator(".e-dlg-header")).ToBeVisibleAsync();
        });
        var buscar = await DialogoAbiertoAsync("F4");
        await Expect(buscar.Locator(".e-dlg-header")).ToHaveTextAsync("Buscar proveedor (F4)");
        // El cliente no tiene la marca «Proveedor» y sale igual (antes la ventana sólo buscaba entre los marcados).
        await DigitarAsync(coop.DocumentoDelCliente, "documento del cliente en la ventana F4");
        await Expect(buscar.Locator("[role=option]").First).ToContainTextAsync(PilotoComercial.NombreDelCliente);
        await TeclaAsync("Control+A");
        await DigitarAsync(coop.DocumentoDelProveedor, "documento del proveedor en la ventana F4");
        await Expect(buscar.Locator("[role=option]").First).ToContainTextAsync(PilotoComercial.NombreDelProveedor);
        await TeclaAsync("Enter");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(contenido.Locator(".persona-chip")).ToContainTextAsync(PilotoComercial.NombreDelProveedor);
        // Elegido con F4, el cursor queda en el campo del producto (036: antes se perdía al cerrarse la ventana).
        await CursorEnAsync("#factura-producto", "al elegir el proveedor con F4");
        await ListaAsync();

        // ---- El encabezado con Enter, del tipo al campo del producto ----
        // La persona vuelve al encabezado (con el ratón) para llenarlo; desde ahí todo es con Enter.
        await PonerCursorAsync(".erp-content .kit-campo:has(label:has-text('Tipo')) .e-ddl");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Fecha de registro", "Enter en el tipo");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Prefijo", "Enter en la fecha de registro");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Número", "Enter en el prefijo");
        await DigitarAsync("2001", "número de la factura");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("CUFE", "Enter en el número");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Emisión", "Enter en el CUFE");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Forma de pago", "Enter en la emisión");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Vencimiento", "Enter en la forma de pago");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Electrónica", "Enter en el vencimiento");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Municipio (DANE)", "Enter en la casilla de electrónica");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Notas", "Enter en el municipio");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Recepción del proveedor", "Enter en las notas");
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-producto", "Enter en la recepción del proveedor");

        // ---- Las líneas: una por código y otra con el lector ----
        await DigitarAsync("P4", "código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-linea-0-cantidad", "Enter con el código del producto");
        await DigitarValorAsync("4", "cantidad de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 1, 5, "Enter en la cantidad");
        await DigitarValorAsync("2500", "precio de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 1, 6, "Enter en el precio");
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-producto", "Enter en el descuento");

        await LectorAsync(inventario.P("P5").CodigoDeBarras);
        await CursorEnAsync("#factura-linea-1-cantidad", "el lector sobre el campo del producto");
        await Expect(lineas).ToHaveCountAsync(2);
        await DigitarValorAsync("2", "cantidad de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 2, 5, "Enter en la cantidad de la línea 2");
        await DigitarValorAsync("900", "precio de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(Tabla, 2, 6, "Enter en el precio de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-producto", "Enter en el descuento de la línea 2");

        // ---- El punto es siempre decimal en la cantidad, el precio y el descuento: digitado o pegado, y al salir con Enter o con Tab ----
        // En el precio y el descuento caben dos decimales: «1.500» no es ni 1,50 ni mil quinientos, se pide corregir.
        foreach (var (celda, escrito, muestra, ceros, sinEntender, queda) in new[]
        {
            ("cantidad", "1.500", "1.5000", "000", "1.2.3", "2"),
            ("precio", "15.68", "15.68", "0", "1.500", "900"),
            ("descuento", "15.68", "15.68", "0", "1.500", "0"),
        })
        {
            var campo = contenido.Locator($"#factura-linea-1-{celda}");
            foreach (var salir in new[] { "Enter", "Tab" })
            {
                await PegarAsync(campo, "2.5");
                await TeclaAsync(salir);
                await Expect(campo).ToHaveValueAsync("2.5" + ceros);
                await EscribirEnAsync(campo, escrito);
                await TeclaAsync(salir);
                await Expect(campo).ToHaveValueAsync(muestra);
            }
            // Lo que no se entiende no se adivina: ni Enter, ni F9, ni F10 hacen nada.
            await EscribirEnAsync(campo, sinEntender);
            foreach (var tecla in new[] { "Enter", "F9", "F10" })
            {
                await TeclaAsync(tecla);
                await Expect(campo).ToHaveAttributeAsync("data-sin-entender", new Regex("."));
                await NoSeHizoNadaAsync(campo, (await campo.GetAttributeAsync("data-sin-entender"))!, $"{tecla} en {celda}");
            }
            await EscribirEnAsync(campo, queda);
            await TeclaAsync("Tab");
        }
        Enviados.Where(e => e.Ruta.EndsWith("/supplier-invoices", StringComparison.Ordinal)).Should().BeEmpty("con un valor sin entender no se guarda");
        await PonerCursorAsync("#factura-producto");

        await ListaAsync();
        await Expect(contenido).ToContainTextAsync(new Regex(@"2 líneas · cantidad 6 · subtotal 11[.,]800"));
        await Expect(contenido).ToContainTextAsync(new Regex(@"Total a pagar 14[.,]042"));
        await Expect(contenido).ToContainTextAsync("2 productos no tienen recepción");
        await NadaEncimadoAsync("con las líneas");
        await CapturaAsync("factura-con-lineas", Fechas(contenido));

        // ---- F2 busca el producto por nombre desde una cantidad; con Esc el cursor vuelve a ella ----
        await PonerCursorAsync("#factura-linea-0-cantidad");
        await tiempos.MedirAsync("F2 abre la búsqueda del producto", async () =>
        {
            await TeclaAsync("F2");
            await Expect(Dialogo.Locator(".e-dlg-header")).ToBeVisibleAsync();
        });
        await DialogoAbiertoAsync("F2 desde una cantidad");
        await CerrarConEscAsync("Esc en la búsqueda del producto");
        await CursorEnAsync("#factura-linea-0-cantidad", "Esc en la búsqueda del producto");
        await PonerCursorAsync("#factura-producto");

        // ---- F9 guarda el borrador y el cursor no se mueve ----
        await tiempos.MedirAsync("F9 guarda el borrador", async () =>
        {
            await TeclaAsync("F9");
            await AvisoAsync("Borrador guardado.");
        });
        await Pagina.WaitForURLAsync(new Regex("/compras/facturas-proveedor/[0-9a-f-]{36}$"));
        await Expect(contenido.Locator("h1").First).ToContainTextAsync("Borrador");
        await CursorEnAsync("#factura-producto", "F9 (guardar)");

        // ---- F10 confirma: como nada tiene recepción, pregunta la bodega y recibe y confirma en una operación ----
        await ListaAsync();
        await tiempos.MedirAsync("F10 abre «Recibir y confirmar» (dos listas)", async () =>
        {
            await TeclaAsync("F10");
            await Expect(Dialogo.Locator(".e-dlg-header")).ToBeVisibleAsync();
        });
        var recibir = await DialogoAbiertoAsync("F10 (confirmar)");
        await Expect(recibir.Locator(".e-dlg-header")).ToHaveTextAsync("Recibir y confirmar");
        await CursorEnEtiquetaAsync("Bodega que recibe", "al abrir «Recibir y confirmar»");
        await Expect(recibir).ToContainTextAsync("P4 · PRODUCTO 4 · 4 UND");
        await Expect(recibir).ToContainTextAsync("P5 · PRODUCTO 5 · 2 UND");
        await CapturaDeAsync(recibir, "factura-recibir-y-confirmar");
        await TeclaAsync("Enter");
        await CursorEnEtiquetaAsync("Tipo de recepción", "Enter en la bodega");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Recibir y confirmar", "Enter en el tipo de recepción");
        await tiempos.MedirAsync("recibir y confirmar", async () =>
        {
            await TeclaAsync("Enter");
            await AvisoAsync("Recepción 2 y factura 2 confirmadas.");
        });
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(contenido.Locator("h1").First).ToHaveTextAsync("Factura de proveedor 2 · Confirmado");
        await Expect(contenido.Locator("button", new() { HasText = "Anular la compra" })).ToBeVisibleAsync();
        await NadaEncimadoAsync("confirmada");
        await CapturaAsync("factura-confirmada", Fechas(contenido));

        SinErrores();
        tiempos.Guardar(Salida);
    }

    private const string BuscadorDelProveedor = ".erp-content input[id^='buscador-persona']";
}
