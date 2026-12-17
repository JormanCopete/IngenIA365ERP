using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T431): lo mismo de <see cref="VentanasDeComprasRecorrido"/> con el interruptor encendido, sobre la versión hecha con el kit: el
/// XML, la línea que no se reconoce, la nota, la recepción de cada línea, salir con cambios, descartar, anular, los eventos RADIAN y el proveedor
/// sin IVA. Comprueba que la pantalla manda lo mismo que la de hoy.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class VentanasDeComprasConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeComprasConElKit(producto, salida, "ventanas-de-compras-kit")
{
    [Fact]
    public async Task Con_el_kit_la_compra_directa_desde_el_xml_pide_el_producto_y_la_nota()
    {
        var coop = await PilotoComercial.DeLasVentanasDeComprasConElKitAsync(Producto);
        await ConElKitAsync(coop, () => DesdeElXmlAsync(coop));
    }

    private async Task DesdeElXmlAsync(PilotoComercial coop)
    {
        var inv = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSeManda();
        var xml = Xml(coop.DocumentoDelProveedor, "XC", "3001", 100m,
            new LineaXml("PROV-2", "PRODUCTO DOS DEL PROVEEDOR", 2m, 1000m, inv.P("P2").CodigoDeBarras),
            new LineaXml("PROV-X", "ARTICULO QUE NADIE CONOCE", 3m, 500m));

        // ---- El XML llena el proveedor, la factura y las líneas ----
        await IrAsync("/compras/compra-directa");
        await LeerXmlAsync(xml);
        await AvisoAsync("Factura XC3001 leída: 2 línea(s)");
        await Expect(Contenido.Locator(".persona-chip")).ToContainTextAsync(coop.DocumentoDelProveedor);
        await Expect(Entrada(Contenido, "Prefijo de la factura")).ToHaveValueAsync("XC");
        await Expect(Entrada(Contenido, "Número de la factura")).ToHaveValueAsync("3001");
        await Expect(Entrada(Contenido, "CUFE")).ToHaveValueAsync(Cufe("3001"));
        await Expect(Entrada(Contenido, "Forma de pago")).ToHaveValueAsync("Crédito");
        await Expect(Entrada(Contenido, "Vencimiento")).ToHaveValueAsync(new Regex(@"^\d{2}/\d{2}/\d{4}$"));
        await CapturaAsync("directa-xml-paso-1", Fechas(Contenido));
        await ElegirAsync(Contenido, "Bodega que recibe", "PRIN · Bodega principal");
        await ListaAsync();
        await BotonAsync(Contenido, "Leer los productos");

        // ---- La línea que no se reconoce pide su producto, y sin él no se confirma ----
        await CursorEnAsync("#compra-producto", "al llegar a los productos");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Lineas.Nth(0)).ToContainTextAsync("P2 · PRODUCTO 2");
        await Expect(Lineas.Nth(1)).ToContainTextAsync("Sin producto: ARTICULO QUE NADIE CONOCE");
        await CapturaAsync("directa-xml-lineas");
        await TeclaAsync("F10");
        await AvisoAsync("Elija el producto de las líneas del XML que no se reconocieron, o quítelas.");
        await BotonAsync(Lineas.Nth(1), "Elegir producto");
        await CursorEnAsync("#compra-producto", "«Elegir producto»");
        await Expect(Contenido).ToContainTextAsync("Elija el producto para la línea del XML «ARTICULO QUE NADIE CONOCE» (código del proveedor PROV-X)");
        await DigitarAsync("P3", "código del producto de la línea del XML");
        await TeclaAsync("Enter");
        await Expect(Lineas.Nth(1)).ToContainTextAsync("P3 · PRODUCTO 3");
        await CursorEnAsync("#compra-producto", "al elegir el producto de la línea");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Lineas.Nth(1).Locator("input[type=checkbox]")).ToBeCheckedAsync();

        // ---- El descuento de la factura pide la nota ----
        await ListaAsync();
        await TeclaAsync("F10");
        await AvisoAsync("Escriba la nota aclaratoria");
        Enviados.Should().BeEmpty("hasta aquí no se ha guardado nada");
        await Expect(Contenido).ToContainTextAsync(new Regex(@"un descuento de 100[.,]00 a nivel de la factura"));
        await Expect(Contenido).ToContainTextAsync("Frente al XML: IVA");
        await Entrada(Contenido, "Nota aclaratoria").FillAsync("Descuento por volumen");
        await CapturaAsync("directa-xml-nota");
        await Contenido.Locator("#compra-producto").FocusAsync();
        await TeclaAsync("F10");
        await Expect(Contenido).ToContainTextAsync("Compra confirmada.");
        var compra = Ultimo("/direct");
        compra.Clave.Should().NotBeNullOrEmpty("toda escritura lleva su clave");
        var cuerpo = compra.Cuerpo!;
        ((Guid)cuerpo["receipt"]!["supplierPersonPublicId"]!).Should().Be(coop.Proveedor);
        ((Guid)cuerpo["receipt"]!["warehousePublicId"]!).Should().Be(inv.Bodega("PRIN"));
        cuerpo["receipt"]!["lines"]!.AsArray().Select(l => ((Guid)l!["productPublicId"]!, (decimal)l["quantity"]!, (decimal)l["unitPrice"]!)).Should()
            .Equal((inv.P("P2").Id, 2m, 1000m), (inv.P("P3").Id, 3m, 500m));
        ((string?)cuerpo["invoice"]!["supplier"]!["number"]).Should().Be("3001");
        ((string?)cuerpo["invoice"]!["supplier"]!["cufe"]).Should().Be(Cufe("3001"));
        ((string?)cuerpo["invoice"]!["supplier"]!["paymentForm"]).Should().Be("Credit");
        ((string?)cuerpo["xml"]!["clarificationNote"]).Should().Be("Descuento por volumen");
        ((decimal)cuerpo["xml"]!["headerDiscount"]!).Should().Be(100m);
        ((bool)cuerpo["xml"]!["lines"]![1]!["remember"]!).Should().BeTrue("lo elegido a mano se propone recordar");

        // ---- La misma factura otra vez: avisa que ya está y no deja seguir; lo elegido quedó recordado ----
        await BotonAsync(Contenido, "Otra compra");
        await Expect(Contenido).ToContainTextAsync("Paso 1 de 3");
        await Expect(Entrada(Contenido, "Número de la factura")).ToHaveValueAsync("");
        await LeerXmlAsync(xml);
        await Expect(Contenido.Locator("[role=alert]").First).ToContainTextAsync("XC");
        await Expect(Contenido.GetByRole(AriaRole.Button, new() { Name = "Leer los productos" })).ToBeDisabledAsync();

        // ---- Otra factura con el mismo código: ya lo reconoce. Salir con líneas sin confirmar pregunta ----
        await LeerXmlAsync(Xml(coop.DocumentoDelProveedor, "XC", "3002", 0m, new LineaXml("PROV-X", "ARTICULO QUE NADIE CONOCE", 1m, 500m)));
        await AvisoAsync("Factura XC3002 leída: 1 línea(s)");
        await ListaAsync();
        await BotonAsync(Contenido, "Leer los productos");
        await Expect(Lineas.First).ToContainTextAsync("P3 · PRODUCTO 3");
        await ListaAsync();
        await BotonAsync(Contenido, "Recepciones");
        var salir = await DialogoAbiertoAsync("salir con líneas sin confirmar");
        await Expect(salir).ToContainTextAsync("La compra no se ha confirmado. Si sale ahora, se pierde lo digitado.");
        await BotonAsync(salir, "Seguir aquí");
        await Expect(Lineas).ToHaveCountAsync(1);

        SinErrores();
    }

    [Fact]
    public async Task Con_el_kit_la_factura_enlaza_las_recepciones_se_descarta_y_se_anula()
    {
        var coop = await PilotoComercial.DeLasVentanasDeComprasConElKitAsync(Producto);
        await ConElKitAsync(coop, () => LaFacturaAsync(coop));
    }

    private async Task LaFacturaAsync(PilotoComercial coop)
    {
        var inv = coop.Ventas.Inv;
        var recepcion = await RecepcionAsync(coop, "P4", 4m, 2500m);
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSeManda();

        // ---- El XML enlaza la mercancía con su recepción y dice en qué se diferencia ----
        await IrAsync("/compras/facturas-proveedor/nueva");
        await LeerXmlAsync(Xml(coop.DocumentoDelProveedor, "XF", "4001", 0m,
            new LineaXml("PROV-4", "PRODUCTO CUATRO DEL PROVEEDOR", 3m, 2600m, inv.P("P4").CodigoDeBarras),
            new LineaXml("PROV-Y", "OTRO QUE NADIE CONOCE", 1m, 700m)));
        await AvisoAsync("Factura XF4001 leída: 2 línea(s)");
        await Expect(Contenido.Locator(".persona-chip")).ToContainTextAsync(coop.DocumentoDelProveedor);
        await Expect(Lineas).ToHaveCountAsync(2);
        var origen = Lineas.Nth(0).Locator(".kit-campo:has([aria-label='Recepción de la línea'])");
        await Expect(origen.Locator("select option:checked")).ToHaveTextAsync(new Regex(Regex.Escape(recepcion) + ".*por facturar 4 UND"));
        await Expect(Lineas.Nth(0)).ToContainTextAsync(new Regex(@"queda por facturar 4 UND .*recibido a 2[.,]500"));
        await Expect(Lineas.Nth(1)).ToContainTextAsync("Elija el producto");
        await NadaEncimadoAsync("con el XML leído");
        // El número de la recepción depende de cuántas hayan hecho antes los demás recorridos.
        await CapturaAsync("factura-xml", [.. Fechas(Contenido), RenglonesConFecha(Contenido), origen, Contenido.Locator(".kit-campo").Filter(new() { HasText = "Recepción del proveedor" })]);

        await Contenido.Locator("#factura-linea-1-cantidad").ScrollIntoViewIfNeededAsync();
        await CapturaAsync("factura-xml-lineas", [.. Fechas(Contenido), RenglonesConFecha(Contenido), origen, Contenido.Locator(".kit-campo").Filter(new() { HasText = "Recepción del proveedor" })]);

        // ---- Sin el producto de la línea no guarda ----
        await TeclaAsync("F9");
        await AvisoAsync("La línea del XML «OTRO QUE NADIE CONOCE» no tiene producto");
        Enviados.Should().BeEmpty();
        await BotonAsync(Lineas.Nth(1), "Elegir producto");
        await CursorEnAsync("#factura-producto", "«Elegir producto» en la factura");
        await DigitarAsync("P6", "código del producto de la línea del XML");
        await TeclaAsync("Enter");
        await Expect(Lineas.Nth(1)).ToContainTextAsync("P6 · PRODUCTO 6");
        await Expect(Contenido).ToContainTextAsync("Un producto no tiene recepción");

        // ---- «Sin recepción» a mano y de vuelta ----
        await ElegirEnAsync(origen, "Sin recepción");
        await Expect(Contenido).ToContainTextAsync("2 productos no tienen recepción");
        await ElegirEnAsync(origen, "por facturar 4 UND");
        await Expect(Contenido).ToContainTextAsync("Un producto no tiene recepción");

        // ---- Esc con cambios pregunta; se sigue aquí ----
        await ListaAsync();
        await TeclaAsync("Escape");
        var salir = await DialogoAbiertoAsync("Esc con cambios sin guardar");
        await Expect(salir.Locator(".e-dlg-header")).ToHaveTextAsync("Hay cambios sin guardar");
        await BotonAsync(salir, "Seguir aquí");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);

        // ---- F9 guarda lo que está en pantalla, y el cursor sigue en la línea aunque vuelva a traerlas ----
        await PonerCursorAsync("#factura-linea-1-cantidad");
        await TeclaAsync("F9");
        await AvisoAsync("Borrador guardado.");
        await Pagina.WaitForURLAsync(new Regex("/compras/facturas-proveedor/[0-9a-f-]{36}$"));
        await ListaAsync();
        await CursorEnAsync("#factura-linea-1-cantidad", "el primer F9, desde una línea");
        var borrador = Ultimo("/supplier-invoices");
        borrador.Metodo.Should().Be("POST");
        borrador.Clave.Should().NotBeNullOrEmpty("toda escritura lleva su clave");
        ((string?)borrador.Cuerpo!["supplier"]!["number"]).Should().Be("4001");
        var lineas = borrador.Cuerpo["lines"]!.AsArray();
        ((Guid?)lineas[0]!["receiptLinePublicId"]).Should().NotBeNull("va contra su recepción");
        ((Guid)lineas[0]!["productPublicId"]!).Should().Be(Guid.Empty, "el producto lo pone la línea recibida");
        ((decimal)lineas[0]!["quantity"]!).Should().Be(3m);
        ((Guid?)lineas[1]!["receiptLinePublicId"]).Should().BeNull();
        ((Guid)lineas[1]!["productPublicId"]!).Should().Be(inv.P("P6").Id);

        await Pagina.RunAndWaitForResponseAsync(() => TeclaAsync("F9"),
            r => r.Request.Method == "PUT" && r.Url.Contains("/supplier-invoices/", StringComparison.Ordinal));
        await ListaAsync();
        await CursorEnAsync("#factura-linea-1-cantidad", "F9 sobre el borrador, desde una línea");

        // ---- Descartar pide el motivo ----
        await ListaAsync();
        await BotonAsync(Contenido, "Descartar");
        var descartar = await DialogoAbiertoAsync("Descartar");
        await Expect(descartar.Locator(".e-dlg-header")).ToHaveTextAsync("Descartar el borrador");
        await Expect(descartar.GetByRole(AriaRole.Button, new() { Name = "Aceptar" })).ToBeDisabledAsync();
        await CapturaDeAsync(descartar, "factura-descartar");
        await DigitarAsync("Leida por error", "motivo del descarte");
        await TeclaAsync("Tab");
        await BotonAsync(descartar, "Aceptar");
        await AvisoAsync("Borrador descartado.");
        await Expect(Contenido.Locator("h1").First).ToContainTextAsync("Descartado");
        ((string?)Ultimo("/discard").Cuerpo!["reason"]).Should().Be("Leida por error");

        // ---- Otra, con lo pendiente de la recepción: a crédito exige el vencimiento ----
        await IrAsync("/compras/facturas-proveedor/nueva");
        await ElegirProveedorConF4Async(coop.DocumentoDelProveedor, PilotoComercial.NombreDelProveedor);
        await ElegirAsync(Contenido, "Recepción del proveedor", "por facturar");
        await ListaAsync();
        await BotonAsync(Contenido, "Facturar lo pendiente de la recepción");
        await Expect(Lineas).ToHaveCountAsync(1);
        await Expect(Lineas.First.Locator("#factura-linea-0-cantidad")).ToHaveValueAsync("4");
        await BotonAsync(Contenido, "Facturar lo pendiente de la recepción");
        await AvisoAsync("no tiene nada pendiente por facturar");
        await Entrada(Contenido, "Número").FillAsync("4002");
        await Entrada(Contenido, "CUFE").FillAsync(Cufe("4002"));
        await ElegirAsync(Contenido, "Forma de pago", "Crédito");
        await CampoDelKit(Contenido, "Electrónica (exige CUFE)").Locator("label").First.ClickAsync();
        await ListaAsync();
        await TeclaAsync("F10");
        await AvisoAsync("La factura es a crédito: indique su vencimiento.");
        await Entrada(Contenido, "Vencimiento").FillAsync(DateTime.Today.AddDays(30).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
        await Entrada(Contenido, "Vencimiento").BlurAsync();
        await ListaAsync();
        await TeclaAsync("F10");
        await AvisoAsync("registrada.");
        await Expect(Contenido.Locator("h1").First).ToContainTextAsync("Confirmado");
        Ultimo("/confirm").Clave.Should().NotBeNullOrEmpty();

        // ---- Los eventos RADIAN: uno emitido por fuera ----
        // Sin volver a abrir: al confirmar un borrador ya guardado, «Preguntando a Contabilidad…» se quedaba encendido (2026-12-16).
        await Expect(Contenido.Locator(".zona-cargable.esta-cargando")).ToHaveCountAsync(0);
        await Expect(Contenido).ToContainTextAsync("Eventos RADIAN");
        await BotonAsync(Contenido, "Registrar que se emitió por fuera");
        var evento = await DialogoAbiertoAsync("Registrar que se emitió por fuera");
        await Expect(evento).ToContainTextAsync("Acuse de recibo (030)");
        await CapturaDeAsync(evento, "factura-evento", Fechas(evento));
        await ElegirAsync(evento, "Fuente", "Portal del proveedor");
        await Entrada(evento, "Notas").FillAsync("Emitido en el portal");
        await Entrada(evento, "Notas").BlurAsync();
        await BotonAsync(evento, "Registrar");
        await AvisoAsync("Evento registrado.");
        var registrado = Ultimo("/radian-events");
        ((int)registrado.Cuerpo!["eventCode"]!).Should().Be(30);
        ((string?)registrado.Cuerpo["source"]).Should().Be("SupplierPortal");
        ((string?)registrado.Cuerpo["notes"]).Should().Be("Emitido en el portal");
        await Expect(Contenido).ToContainTextAsync("Registrado por fuera");

        // ---- Anular el registro pide el motivo ----
        await ListaAsync();
        await BotonAsync(Contenido, "Anular el registro");
        var anular = await DialogoAbiertoAsync("Anular el registro");
        await Expect(anular.Locator(".e-dlg-header")).ToHaveTextAsync("Anular el registro de la factura");
        await DigitarAsync("Factura repetida", "motivo de la anulación");
        await TeclaAsync("Tab");
        await BotonAsync(anular, "Aceptar");
        await AvisoAsync("Registro anulado con");
        ((string?)Ultimo("/void").Cuerpo!["reason"]).Should().Be("Factura repetida");
        await Expect(Contenido.Locator("h1").First).ToContainTextAsync("Anulado");

        SinErrores();
    }

    [Fact]
    public async Task Con_el_kit_el_proveedor_que_no_es_responsable_de_iva_se_acepta_antes_de_confirmar()
    {
        var coop = await PilotoComercial.DeLasVentanasDeComprasConElKitAsync(Producto);
        await ConElKitAsync(coop, () => SinIvaAsync(coop));
    }

    private async Task SinIvaAsync(PilotoComercial coop)
    {
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSeManda();

        await IrAsync("/compras/facturas-proveedor/nueva");
        await ElegirProveedorConF4Async(coop.DocumentoDelCliente, PilotoComercial.NombreDelCliente);
        await Entrada(Contenido, "Número").FillAsync("5001");
        await PonerCursorAsync("#factura-producto");
        await DigitarAsync("P5", "código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-linea-0-cantidad", "Enter con el código del producto");
        await TeclaAsync("Enter");
        await DigitarValorAsync("900", "precio de la línea");
        await TeclaAsync("Enter");
        await Expect(Contenido.Locator("[role=alert]").Last).ToContainTextAsync("La factura del proveedor no trae IVA: confirmarla sin IVA.");
        await NadaEncimadoAsync("con el aviso sin IVA");
        await CapturaAsync("factura-sin-iva", Fechas(Contenido));
        await Contenido.Locator(".kit-campo", new() { HasText = "confirmarla sin IVA" }).Locator("label").First.ClickAsync();
        await ListaAsync();
        await TeclaAsync("F10");
        var recibir = await DialogoAbiertoAsync("F10 (confirmar)");
        await BotonAsync(recibir, "Recibir y confirmar");
        await AvisoAsync("confirmadas.");
        await Expect(Contenido.Locator("h1").First).ToContainTextAsync("Confirmado");
        var enviado = Ultimo("/receive-and-confirm");
        ((bool)enviado.Cuerpo!["acknowledgeWithoutVat"]!).Should().BeTrue("quien registra aceptó que va sin IVA");
        ((Guid)enviado.Cuerpo["warehousePublicId"]!).Should().Be(coop.Ventas.Inv.Bodega("PRIN"));
        enviado.Clave.Should().NotBeNullOrEmpty();

        SinErrores();
    }

    private async Task ElegirProveedorConF4Async(string documento, string nombre)
    {
        await ListaAsync();
        await TeclaAsync("F4");
        var buscar = await DialogoAbiertoAsync("F4");
        await DigitarAsync(documento, "documento en la ventana F4");
        await Expect(buscar.Locator("[role=option]").First).ToContainTextAsync(nombre);
        await TeclaAsync("Enter");
        await Expect(Contenido.Locator(".persona-chip")).ToContainTextAsync(nombre);
        await CursorEnAsync("#factura-producto", "al elegir el proveedor con F4");
        await ListaAsync();
    }
}
