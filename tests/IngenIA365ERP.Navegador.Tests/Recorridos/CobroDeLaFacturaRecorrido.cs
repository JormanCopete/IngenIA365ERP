using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los caminos del cobro de la factura de oficina que el recorrido de la etapa 1 no pisa (feature 036, T445): varios medios con vueltas y descuentos,
/// la venta a crédito, los rechazos, la respuesta que se demora o se pierde, la caja sin abrir, la impresión, los documentos que se traen y la ventana
/// independiente. Además de lo que se ve, comprueba lo que se manda: la ruta, el cuerpo y la clave de operación. La versión con el kit (T446) hace los
/// mismos recorridos en <see cref="CobroDeLaFacturaConElKitRecorrido"/>: cambia cómo se encuentra cada cosa, no lo que se espera.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public class CobroDeLaFacturaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "cobro-de-la-factura")
{
    private const string CampoDelProducto = "#factura-producto";
    private const string ValorDelAbono = "input[id^='valor-del-abono']";
    private const string Barra = "[id^='barra-de-medios']";
    private const string BotonDeConfirmar = "#factura-cobro-confirmar";

    private static readonly Regex Borrador = new(@"/sales/invoices(/[0-9a-f-]{36})?$");
    private static readonly Regex Confirmacion = new(@"/sales/invoices/[0-9a-f-]{36}/confirm$");

    private PilotoComercial _coop = null!;
    private Escrituras _mandado = null!;

    /// <summary>Si se recorre la versión con el kit, detrás del interruptor «nueva-factura».</summary>
    protected virtual bool ConElKit => false;

    private ILocator Contenido => Pagina.Locator(".erp-content");
    private ILocator Titulo => Contenido.Locator(".page-header h1, .page-header h3");
    private ILocator Lineas => Contenido.Locator(".lineas-comerciales table.data-grid tbody tr[data-linea]");
    private ILocator Pie => Contenido.Locator(".ventana-pie");
    private ILocator PagosRegistrados => Dialogo.Locator(ConElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr");
    private ILocator SinVentanas => Pagina.Locator(".e-dialog.e-popup-open");

    // ------------------------------------------------------------------------------------------ lo común --

    private async Task AbrirLaFacturaAsync(Func<Task>? antes = null, bool conCaja = true)
    {
        _coop = await PilotoComercial.DeLosCobrosAsync(Producto, "nf");
        await VentanasDelUsuarioAsync(_coop, ConElKit ? "[\"nueva-factura\"]" : "[]");
        await EntrarAsync(_coop.Administrador);
        _mandado = new Escrituras(Pagina);
        if (antes is not null) await antes();
        await IrAsync("/ventas/facturas/nueva");
        // Sin caja abierta, recién entrado, hoy el cursor no llega solo al producto: la factura carga antes que los permisos (reportado en el PR).
        if (conCaja) await CursorEnAsync(CampoDelProducto, "al llegar a la factura");
        else await ListaAsync();
        if (ConElKit) await CamposDelKit.ElegirAsync(Contenido, "Bodega", "PV1 · Punto de venta 1");
        else await Contenido.Locator("label", new() { HasText = "Bodega *" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Label = "PV1 · Punto de venta 1" });
        await PonerCursorAsync(CampoDelProducto);
    }

    /// <summary>Una línea por código con su cantidad; el cursor vuelve al producto y el borrador queda guardado.</summary>
    private async Task LineaAsync(string codigo, string cantidad = "1", string? descuento = null)
    {
        var indice = await Lineas.CountAsync();
        await CursorEnAsync(CampoDelProducto, $"antes de {codigo}");
        await DigitarAsync(codigo, "código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync($"#linea-{indice}-cantidad", $"Enter con {codigo}");
        await DigitarValorAsync(cantidad, $"cantidad de {codigo}");
        await TeclaAsync("Enter");
        await CursorEnAsync($"#linea-{indice}-precio", "Enter en la cantidad");
        await TeclaAsync("Enter");
        await CursorEnAsync($"#linea-{indice}-descuento", "Enter en el precio");
        if (descuento is not null) await DigitarValorAsync(descuento, "descuento de la línea");
        await TeclaAsync("Enter");
        await CursorEnAsync(CampoDelProducto, "Enter en el descuento");
        await GuardadaAsync();
    }

    private async Task GuardadaAsync()
    {
        await Expect(Titulo.Locator(".estado-guardado")).ToHaveTextAsync("Borrador guardado");
        await ListaAsync();
    }

    private async Task ClienteAsync(string documento, string nombre)
    {
        await TeclaAsync("F4");
        var buscar = await DialogoAbiertoAsync("F4 (cliente)");
        await DigitarAsync(documento, "documento del cliente");
        await buscar.Locator("[role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Contenido).ToContainTextAsync(nombre);
        await CursorEnAsync(CampoDelProducto, "al elegir el cliente");
    }

    private async Task<ILocator> AbrirElCobroAsync()
    {
        await TeclaAsync("F10");
        var cobro = await DialogoAbiertoAsync("F10 (medios de pago)");
        await Expect(cobro.Locator(".e-dlg-header")).ToContainTextAsync("Medios de pago · factura");
        return cobro;
    }

    /// <summary>Registra un abono con el teclado: el valor (vacío, lo que falta), → hasta el medio y Enter.</summary>
    private async Task AbonoAsync(string valor, string medio)
    {
        await CursorEnAsync(ValorDelAbono, $"antes del abono con {medio}");
        if (valor.Length > 0) await DigitarValorAsync(valor, $"valor con {medio}");
        await TeclaAsync("Enter");
        await CursorEnAsync(Barra, "Enter en el valor");
        var marcado = Dialogo.Locator(ConElKit ? "[data-medio=marcado]" : ".boton-de-medio.marcado");
        for (var i = 0; i < 12 && !(await marcado.InnerTextAsync()).Trim().EndsWith(medio, StringComparison.Ordinal); i++)
        {
            var antes = await marcado.InnerTextAsync();
            await TeclaAsync("ArrowRight");
            await Expect(marcado).Not.ToHaveTextAsync(antes);
        }
        await Expect(marcado).ToContainTextAsync(medio);
        var cuantos = await PagosRegistrados.CountAsync();
        await EnterPensadoAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(cuantos + 1);
    }

    /// <summary>Esc vuelve a la factura. Se pulsa con el cursor en los medios: con él en «Confirmar», hoy Esc no hace nada, y con él en los medios, F10
    /// tampoco (los dos, reportados en el PR).</summary>
    private async Task VolverALaFacturaAsync()
    {
        await PonerCursorAsync(Barra);
        await CerrarConEscAsync("los medios de pago");
    }

    /// <summary>Un Enter a propósito. Con el kit, el que llega pegado al que movió el cursor no cuenta (<c>data-sin-rebote</c>).</summary>
    private async Task EnterPensadoAsync()
    {
        if (ConElKit) await Task.Delay(300);
        await TeclaAsync("Enter");
    }

    private async Task DatoDelPagoAsync(string etiqueta, string valor)
    {
        var campo = ConElKit ? CamposDelKit.Entrada(Dialogo.Locator(".pago-de-medio"), etiqueta, empieza: true) : Dialogo.Locator(".pago-de-medio label.campo", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(etiqueta)) }).Locator("input").First;
        await campo.FillAsync(valor);
        await campo.BlurAsync();
    }

    private async Task ConfirmadaAsync()
    {
        await Expect(Contenido.Locator(".info-card.ventana-aviso")).ToContainTextAsync("confirmada.");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync("#factura-nueva", "la factura confirmada");
    }

    private string Foto(string nombreDeLaFoto) => ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;

    private static decimal Cifra(JsonNode? valor) => valor!.GetValue<JsonElement>().GetDecimal();

    private Task ContestarLaConfirmacionAsync(Func<IRoute, Task> contestar) => Pagina.RouteAsync(Confirmacion, contestar);

    private static Task RechazarAsync(IRoute ruta, int estado, string codigo, string mensaje, object? datos = null) => ruta.FulfillAsync(new()
    {
        Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(new { code = codigo, message = mensaje, data = datos }),
    });

    // ------------------------------------------------------------------------------------------ recorridos --

    [Fact]
    public async Task Varios_medios_descuentos_vueltas_e_impresion()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P3", "2", descuento: "5");
        await LineaAsync("P7");

        // El descuento al total, en «Más datos».
        await Contenido.Locator("details.mas-datos summary").ClickAsync();
        var alTotal = ConElKit ? CamposDelKit.Entrada(Contenido, "Descuento al total (%)") : Contenido.Locator("label", new() { HasText = "Descuento al total (%)" }).Locator("input");
        await alTotal.FillAsync("10");
        await alTotal.BlurAsync();
        await GuardadaAsync();
        await PonerCursorAsync(CampoDelProducto);

        var cobro = await AbrirElCobroAsync();
        var aPagar = decimal.Parse(Regex.Replace(await cobro.Locator(".cobro-a-pagar strong").InnerTextAsync(), @"\.|(,\d+)?\s*$", ""));
        aPagar.Should().BeInRange(100_000m, 123_800m, "dos líneas con descuento de línea y al total");

        // Tarjeta: trae su datáfono y el cursor vuelve al valor, que es lo que falta.
        await AbonoAsync("20000", "Visa Redeban");
        await CursorEnAsync(ValorDelAbono, "Enter en la tarjeta");
        await DatoDelPagoAsync("Aprobación", "A-778");
        await DatoDelPagoAsync("Lote", "12");
        await DatoDelPagoAsync("Últimos 4", "4321");
        await Expect(PagosRegistrados.First).ToContainTextAsync("aprob. A-778");
        await PonerCursorAsync(ValorDelAbono);

        // Transferencia: exige la referencia y el cursor cae en ella.
        await AbonoAsync("30000", "Transferencia");
        await CursorDentroDeAsync(ConElKit ? ".kit-campo" : "label", "Referencia", "Enter en la transferencia");
        await Expect(PagosRegistrados.Nth(1)).ToContainTextAsync("Falta la referencia");
        await Expect(cobro.Locator(".aviso-alerta")).ToContainTextAsync("Faltan");
        await DigitarAsync("TR-9001", "referencia de la transferencia");
        await TeclaAsync("Enter");
        await CursorEnAsync(ValorDelAbono, "Enter en la referencia");
        await Expect(cobro.Locator(".cobro-falta strong")).ToHaveTextAsync((aPagar - 50_000m).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("es-CO")));

        // Un bono por más de lo que falta: no da vueltas, queda por lo que faltaba y lo dice. Se quita con Supr en los medios.
        await AbonoAsync("900000", "Bono de mercancía");
        await Expect(cobro.Locator(".aviso-info")).ToContainTextAsync("no da vueltas");
        await PonerCursorAsync(Barra);
        await TeclaAsync("Delete");
        await Expect(PagosRegistrados).ToHaveCountAsync(2);
        await CursorEnAsync(ValorDelAbono, "Supr en los medios");

        // Efectivo con vueltas; Alt+0 lo deja exacto y el primer billete (Alt+1) lo cambia.
        await AbonoAsync("100000", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await Expect(cobro.Locator(".cobro-vueltas strong")).ToHaveTextAsync((50_000m + 100_000m - aPagar).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("es-CO")));
        await CapturaDeAsync(cobro, Foto("varios-medios"));
        var efectivo = PagosRegistrados.Nth(2).Locator("input");
        await efectivo.FocusAsync();
        await TeclaAsync("Alt+0");
        await Expect(cobro.Locator(".cobro-completo")).ToBeVisibleAsync();
        await efectivo.FillAsync("100000");
        await efectivo.BlurAsync();
        await Expect(cobro.Locator(".cobro-vueltas")).ToBeVisibleAsync();

        // Esc vuelve a la factura sin perder los pagos, y F10 los encuentra.
        await VolverALaFacturaAsync();
        await Expect(Pie).ToContainTextAsync("Transferencia 30.000");
        await Expect(Pie).ToContainTextAsync("vueltas");
        cobro = await AbrirElCobroAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(3);
        await PonerCursorAsync(BotonDeConfirmar);

        await TeclaAsync("F10");
        await ConfirmadaAsync();
        await ListaAsync();

        // Lo que se mandó.
        var guardada = _mandado.De("PUT", Borrador)[^1];
        guardada.Clave.Should().NotBeEmpty();
        Cifra(guardada.Cuerpo!["documentDiscount"]!["percent"]).Should().Be(0.1m);
        Cifra(guardada.Cuerpo["lines"]![0]!["quantity"]).Should().Be(2m);
        var pagos = guardada.Cuerpo["payments"]!.AsArray();
        pagos.Should().HaveCount(3);
        Cifra(pagos[0]!["amount"]).Should().Be(20_000m);
        (pagos[0]!["authorizationCode"]!.ToString(), pagos[0]!["batchNumber"]!.ToString(), pagos[0]!["last4"]!.ToString()).Should().Be(("A-778", "12", "4321"));
        pagos[0]!["cardTerminalPublicId"]!.ToString().Should().Be(_coop.Ventas.DatafonoRedeban.ToString());
        pagos[1]!["reference"]!.ToString().Should().Be("TR-9001");
        Cifra(pagos[2]!["amount"]).Should().Be(aPagar - 50_000m);
        Cifra(pagos[2]!["tendered"]).Should().Be(100_000m);
        pagos.Should().OnlyContain(p => p!["cashSessionPublicId"] != null, "los tres van a la caja abierta");
        var confirmada = _mandado.De("POST", Confirmacion).Should().ContainSingle().Subject;
        Cifra(confirmada.Cuerpo!["expectedAmountDue"]).Should().Be(aPagar);
        confirmada.Clave.Should().NotBeEmpty().And.NotBe(guardada.Clave, "confirmar es otra operación");

        // La tirilla: se imprime una vez; la segunda dice que ya se entregó. La carta se descarga con otra clave.
        await TeclaAsync("Control+Alt+T");
        await Pagina.WaitForFunctionAsync("() => (window.__impresiones || 0) === 1");
        await ListaAsync();
        await TeclaAsync("Control+Alt+T");
        await AvisoAsync("Ya se entregó en tirilla: reimprímala desde el documento.");
        await ListaAsync();
        await TeclaAsync("Control+P");
        await ListaAsync();
        var entregas = _mandado.Todas.Where(e => e.Ruta.Contains("/deliver", StringComparison.Ordinal)).ToList();
        entregas.Should().HaveCount(3);
        entregas[0].Cuerpo!["format"]!.ToString().Should().Be("Ticket80");
        entregas[0].Cuerpo!["waitForValidation"]!.ToString().Should().Be("true");
        entregas[2].Cuerpo!["format"]!.ToString().Should().NotBe("Ticket80");
        entregas[2].Clave.Should().NotBe(entregas[0].Clave);

        // Enter abre una nueva, limpia y con el cursor en el producto.
        await PonerCursorAsync("#factura-nueva");
        await EnterPensadoAsync();
        await CursorEnAsync(CampoDelProducto, "Enter en «Nueva factura»");
        await Expect(Lineas).ToHaveCountAsync(0);
        _mandado.Guardar("factura-varios-medios");
        SinErrores();
    }

    [Fact]
    public async Task Venta_a_credito()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P7", "3");

        // Al consumidor final no se le vende a crédito: lo dice y no deja confirmar.
        var cobro = await AbrirElCobroAsync();
        await AbonoAsync("", "Crédito de asociado");
        await Expect(cobro.Locator(".panel-de-medios > .aviso-alerta")).ToContainTextAsync("Al consumidor final no se le vende a crédito.");
        await Expect(cobro.Locator(BotonDeConfirmar)).ToBeDisabledAsync();
        await ListaAsync();
        await VolverALaFacturaAsync();

        await PonerCursorAsync(CampoDelProducto);
        await ClienteAsync(PilotoComercial.DocumentoDelAsociado, PilotoComercial.NombreDelAsociado);
        await GuardadaAsync();
        cobro = await AbrirElCobroAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await PagosRegistrados.First.ClickAsync();
        await ListaAsync();
        var datos = cobro.Locator(".pago-de-medio");
        await Expect(datos).ToContainTextAsync("Crédito provisional a");
        await DatoDelPagoAsync("Cuotas", "4");
        await ListaAsync();
        await Expect(datos).ToContainTextAsync("Cuotas cada 30 días");
        await CapturaDeAsync(cobro, Foto("a-credito"), [datos.Locator("input[type=date], .e-date-wrapper"), RenglonesConFecha(datos)]);

        await TeclaAsync("F10");
        await Expect(Contenido.Locator(".info-card.ventana-aviso")).ToContainTextAsync("El crédito quedó esperando la aprobación");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync("#factura-nueva", "la venta a crédito en aprobación");
        await ListaAsync();

        var credito = _mandado.De("PUT", Borrador)[^1].Cuerpo!["payments"]![0]!["credit"]!;
        credito["installments"]!.ToString().Should().Be("4");
        credito["suggestedLineCode"]!.ToString().Should().Be("CONSUMO");
        _mandado.De("POST", Confirmacion).Should().ContainSingle();
        _mandado.Guardar("factura-a-credito");
        SinErrores();
    }

    [Fact]
    public async Task El_servidor_rechaza_y_se_reintenta()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        Func<IRoute, Task>? contestar = null;
        await ContestarLaConfirmacionAsync(ruta => contestar is { } f ? f(ruta) : ruta.ContinueAsync());

        var cobro = await AbrirElCobroAsync();
        await AbonoAsync("", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");

        // Contabilidad no puede contabilizarla: el detalle sale en el cobro y, al volver, en la factura.
        contestar = ruta => RechazarAsync(ruta, 422, "Inventory.Prevalidation.NotPostable", "La venta no se puede contabilizar: corrija lo indicado.", new
        {
            errors = new[] { new { lineNumber = 1, message = "Falta la cuenta del ingreso.", account = "41359501", whoFixes = new { module = "Contabilidad", page = "Inventario › Matriz" } } },
        });
        await TeclaAsync("F10");
        await Expect(cobro.Locator("#cobro-rechazo-contable")).ToContainTextAsync("Línea 1: Falta la cuenta del ingreso. (cuenta 41359501) · Lo corrige: Contabilidad, en Inventario › Matriz");
        await AvisoAsync("La venta no se puede contabilizar: corrija lo indicado.");
        await ListaAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await CapturaDeAsync(cobro, Foto("rechazo-contable"));
        await VolverALaFacturaAsync();
        await Expect(Contenido.Locator(".ventana-aviso")).ToContainTextAsync("Contabilidad no puede contabilizar esta factura:");

        // El total cambió: se dice y no se confirma nada.
        await PonerCursorAsync(CampoDelProducto);
        await AbrirElCobroAsync();
        await PonerCursorAsync(BotonDeConfirmar);
        contestar = ruta => RechazarAsync(ruta, 422, "Inventory.Document.TotalChanged", "El total cambió: ahora son 6.000.", new { amountDue = 6_000m });
        await TeclaAsync("F10");
        await AvisoAsync("El total cambió: ahora son 6.000.");
        await ListaAsync();
        await Expect(SinVentanas).ToHaveCountAsync(1);

        // Sin red: avisa, los pagos siguen y el reintento confirma. (El navegador anota la petición cortada: se miran los errores antes.)
        SinErrores();
        contestar = ruta => ruta.AbortAsync();
        await TeclaAsync("F10");
        await ListaAsync();
        await Expect(SinVentanas).ToHaveCountAsync(1);
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        contestar = null;
        await TeclaAsync("F10");
        await ConfirmadaAsync();

        var confirmaciones = _mandado.De("POST", Confirmacion);
        confirmaciones.Should().HaveCount(4);
        for (var i = 1; i < confirmaciones.Count; i++)
        {
            var igual = JsonNode.DeepEquals(confirmaciones[i].Cuerpo, confirmaciones[i - 1].Cuerpo);
            Salida.WriteLine($"Intento {i + 1}: {(igual ? "mismo contenido" : "otro contenido")}, {(confirmaciones[i].Clave == confirmaciones[i - 1].Clave ? "misma clave" : "otra clave")}");
            (confirmaciones[i].Clave == confirmaciones[i - 1].Clave).Should().Be(igual, "la clave se conserva mientras no cambie lo que se manda");
        }
        _mandado.Guardar("factura-rechazos");
    }

    [Theory]
    [InlineData("F10")]
    [InlineData("Enter")]
    [InlineData("clic")]
    public async Task La_respuesta_se_demora_y_se_confirma_una_sola_vez(string como)
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        await ContestarLaConfirmacionAsync(async ruta => { await Task.Delay(1_500); await ruta.ContinueAsync(); });
        await AbrirElCobroAsync();
        await AbonoAsync("", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await ListaAsync();

        // Dos veces casi juntas y una más mientras el servidor contesta.
        if (como == "clic") await Dialogo.Locator(BotonDeConfirmar).DblClickAsync();
        else await DosVecesAsync(como);
        await Task.Delay(500);
        if (como != "clic") await Pagina.Keyboard.PressAsync(como);
        await Expect(Contenido.Locator(".info-card.ventana-aviso")).ToContainTextAsync("confirmada.", new() { Timeout = 15_000 });
        await ListaAsync();

        Salida.WriteLine(string.Join("\n", _mandado.Todas.Select(e => $"{e.Metodo} {e.Ruta} {e.Clave}")));
        _mandado.De("POST", Confirmacion).Select(e => e.Clave).Distinct().Should().ContainSingle("una venta se confirma una sola vez");
        SinErrores();
    }

    [Fact]
    public async Task La_respuesta_se_pierde_y_se_reintenta()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        var perder = true;
        // El servidor sí la confirmó, pero la respuesta no llegó.
        await ContestarLaConfirmacionAsync(async ruta =>
        {
            if (!perder) { await ruta.ContinueAsync(); return; }
            perder = false;
            await ruta.FetchAsync();
            await ruta.AbortAsync();
        });
        await AbrirElCobroAsync();
        await AbonoAsync("", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await TeclaAsync("F10");
        await ListaAsync();
        await TeclaAsync("F10");
        // 036 (arreglo del 2026-12-19): el reintento no vuelve a guardar el borrador, que ya está confirmado: manda la misma confirmación y termina.
        await ConfirmadaAsync();
        _mandado.De("POST", Confirmacion).Should().HaveCount(2, "el reintento se manda");
        _mandado.De("POST", Confirmacion).Select(e => e.Clave).Distinct().Should().ContainSingle("la venta ya confirmada no se confirma otra vez");
        _mandado.Todas.SkipWhile(e => !(e.Metodo == "POST" && e.Ruta.Contains("/confirm"))).Count(e => e.Metodo == "PUT").Should().Be(0, "el borrador confirmado no se guarda otra vez");
    }

    /// <summary>La sesión de caja del usuario como la responde la API, cambiada: ninguna abierta, o la de ayer.</summary>
    private Task ConLaCajaAsync(Action<JsonNode> cambiar) => Pagina.RouteAsync(new Regex(@"/cash-sessions\?.*mine=true"), async ruta =>
    {
        var respuesta = await ruta.FetchAsync();
        var sesiones = JsonNode.Parse(await respuesta.TextAsync())!;
        cambiar(sesiones["items"] is null ? sesiones["data"]! : sesiones);
        await ruta.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = sesiones.ToJsonString() });
    });

    [Fact]
    public async Task Sin_caja_abierta()
    {
        await AbrirLaFacturaAsync(antes: () => ConLaCajaAsync(p => p["items"] = new JsonArray()), conCaja: false);
        await Expect(Contenido.Locator(".ventana-aviso")).ToContainTextAsync("No tiene una sesión de caja abierta");
        await LineaAsync("P2");
        await AbrirElCobroAsync();
        await AbonoAsync("", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await TeclaAsync("F10");
        // La pantalla no manda sesión y decide el servidor, que aquí sí tiene una abierta.
        await ConfirmadaAsync();
        _mandado.De("PUT", Borrador)[^1].Cuerpo!["payments"]![0]!["cashSessionPublicId"].Should().BeNull();
        SinErrores();
    }

    [Fact]
    public async Task Con_la_caja_de_ayer()
    {
        await AbrirLaFacturaAsync(antes: () => ConLaCajaAsync(p => p["items"]![0]!["operatingDate"] = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd")));
        var aviso = Contenido.Locator(".ventana-aviso");
        await Expect(aviso.Locator("a[href*='/cierre']")).ToBeVisibleAsync();
        await Expect(aviso).Not.ToContainTextAsync("No tiene una sesión de caja abierta");
        SinErrores();
    }

    /// <summary>
    /// Dos Enter casi juntos (el rebote de una tecla) en el valor del abono y en el medio. En la pantalla de hoy el primero registra el pago y cobra la
    /// venta: el diálogo pulsa su botón principal con cada Enter de un campo, y si el pago alcanzó a entrar, el botón ya está encendido. Se midió
    /// al partirla (T445) y se arregló aparte el 2026-12-19: el botón de confirmar no cuenta el Enter pegado al que le llevó el cursor.
    /// </summary>
    [Theory]
    [InlineData(15)]
    [InlineData(60)]
    [InlineData(150)]
    public async Task Dos_Enter_casi_juntos_en_el_valor(int separacionMs)
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        await AbrirElCobroAsync();
        await CursorEnAsync(ValorDelAbono, "F10");
        await ListaAsync();
        await DosVecesAsync("Enter", separacionMs);
        await ContarLoQuePasoAsync($"Dos Enter en el valor, a {separacionMs} ms", pagosConElKit: 0);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(60)]
    [InlineData(150)]
    public async Task Dos_Enter_casi_juntos_en_el_medio(int separacionMs)
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        await AbrirElCobroAsync();
        await CursorEnAsync(ValorDelAbono, "F10");
        await TeclaAsync("Enter");
        await CursorEnAsync(Barra, "Enter en el valor");
        await Task.Delay(300);
        await DosVecesAsync("Enter", separacionMs);
        await ContarLoQuePasoAsync($"Dos Enter en el medio, a {separacionMs} ms", pagosConElKit: 1);
    }

    private async Task ContarLoQuePasoAsync(string que, int pagosConElKit)
    {
        await Task.Delay(1_500);
        await ListaAsync();
        var confirmadas = _mandado.De("POST", Confirmacion).Count;
        var pagos = await SinVentanas.CountAsync() == 0 ? "cobro cerrado" : $"{await PagosRegistrados.CountAsync()} pago(s)";
        Salida.WriteLine($"{que}: {confirmadas} confirmación(es), {pagos}; el cursor, en «{await Teclado.FocoAsync(Pagina)}».");
        // 036 (arreglo del 2026-12-19): el Enter pegado al que llevó el cursor a «Confirmar» no confirma, en las dos versiones (data-sin-rebote).
        confirmadas.Should().Be(0, "el Enter pegado al anterior no confirma la venta");
        if (!ConElKit) return;
        await Expect(PagosRegistrados).ToHaveCountAsync(pagosConElKit);
    }

    [Fact]
    public async Task El_borrador_falla_se_reintenta_y_se_recarga()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        Func<IRoute, Task>? contestar = null;
        await Pagina.RouteAsync(Borrador, ruta => contestar is { } f && ruta.Request.Method == "PUT" ? f(ruta) : ruta.ContinueAsync());

        // El guardado automático que falla lo dice, y F9 lo repite con la misma clave.
        var antes = _mandado.De("PUT", Borrador).Count;
        contestar = ruta => RechazarAsync(ruta, 422, "Inventory.Document.Invalid", "No se guardó: intente de nuevo.");
        await PonerCursorAsync("#linea-0-cantidad");
        await DigitarValorAsync("3", "la cantidad cambiada");
        await TeclaAsync("Enter");
        await AvisoAsync("No se guardó: intente de nuevo.");
        await Expect(Titulo.Locator(".estado-guardado")).ToHaveTextAsync("Sin guardar");
        contestar = null;
        await TeclaAsync("F9");
        await GuardadaAsync();
        var intentos = _mandado.De("PUT", Borrador).Skip(antes).ToList();
        intentos.Should().HaveCount(2);
        intentos[1].Clave.Should().Be(intentos[0].Clave, "el reintento de lo mismo lleva la misma clave");
        Cifra(intentos[1].Cuerpo!["lines"]![0]!["quantity"]).Should().Be(3m);

        // Alguien más la cambió: se recarga con lo que tiene el servidor y lo dice.
        contestar = ruta => RechazarAsync(ruta, 409, "Generic.Concurrency", "Otra persona la cambió.");
        await PonerCursorAsync("#linea-0-cantidad");
        await DigitarValorAsync("7", "la cantidad que se pierde");
        await TeclaAsync("Enter");
        await AvisoAsync("Alguien más cambió la factura: se recargó.");
        contestar = null;
        await GuardadaAsync();
        await Expect(Pagina.Locator("#linea-0-cantidad")).ToHaveValueAsync(new Regex("^3(,0+)?$"));

        // F3 lleva al producto; Ctrl+Supr quita la línea donde está el cursor y el borrador queda sin líneas.
        await TeclaAsync("F3");
        await CursorEnAsync(CampoDelProducto, "F3");
        await LineaAsync("P3");
        await PonerCursorAsync("#linea-1-cantidad");
        await TeclaAsync("Control+Delete");
        await CursorEnAsync(CampoDelProducto, "Ctrl+Supr");
        await Expect(Lineas).ToHaveCountAsync(1);
        await GuardadaAsync();
        _mandado.De("PUT", Borrador)[^1].Cuerpo!["lines"]!.AsArray().Should().ContainSingle();
        _mandado.Guardar("factura-borrador");
        SinErrores();
    }

    [Fact]
    public async Task Trae_una_cotizacion_y_una_remision()
    {
        await AbrirLaFacturaAsync();
        var (cotizacion, remision) = await CotizacionYRemisionAsync();

        // Sin cliente, F8 abre las remisiones; la pestaña de cotizaciones carga la elegida con sus precios.
        await TeclaAsync("F8");
        var traer = await DialogoAbiertoAsync("F8 (traer documento)");
        await traer.Locator("[role=tab]", new() { HasText = "Cotizaciones" }).ClickAsync();
        await ListaAsync();
        // En el kit la otra pestaña sigue en la página, escondida; mientras una se desliza y llega la otra se ven las dos.
        var fila = traer.Locator("table.data-grid:visible tbody tr").Filter(new() { Has = Pagina.Locator("td", new() { HasTextRegex = new Regex($"^\\s*{Regex.Escape(cotizacion)}\\s*$") }) });
        await Expect(fila).ToHaveCountAsync(1);
        // «Doble clic o Enter sobre una fila la carga»: en la factura de hoy Enter no la carga, se lo queda el atajo «nueva factura» (reportado en el PR).
        if (ConElKit)
        {
            await fila.FocusAsync();
            await TeclaAsync("Enter");
        }
        else await fila.Locator("td").First.DblClickAsync();
        await AvisoAsync("con sus precios (1 línea(s)). Puede cambiar lo que necesite.");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync(CampoDelProducto, "la cotización cargada");
        await Expect(Lineas).ToHaveCountAsync(1);
        await Expect(Contenido).ToContainTextAsync(PilotoComercial.NombreDelCliente);

        // Las remisiones van en una factura nueva, con sus líneas de sólo lectura: la cantidad se baja y no se sube.
        await TeclaAsync("F8");
        traer = await DialogoAbiertoAsync("F8 (traer documento)");
        await traer.Locator("[role=tab]", new() { HasText = "Remisiones" }).ClickAsync();
        await ListaAsync();
        // Mientras la pestaña se desliza se ven las dos tablas y la casilla todavía se mueve: se pulsa cuando queda una.
        await Expect(traer.Locator("table.data-grid:visible")).ToHaveCountAsync(1);
        var casilla = traer.Locator("table.data-grid:visible tbody tr").Filter(new() { Has = Pagina.Locator("td", new() { HasTextRegex = new Regex($"^\\s*{Regex.Escape(remision)}\\s*$") }) }).Locator(ConElKit ? ".e-frame" : "input[type=checkbox]");
        await Expect(casilla).ToHaveCountAsync(1);
        // Si es la única remisión, la lista la trae marcada: se marca sólo si no lo está (un clic la desmarcaría).
        if (!ConElKit) await casilla.CheckAsync();
        else if (!(await casilla.GetAttributeAsync("class") ?? "").Contains("e-check")) await casilla.ClickAsync();
        await traer.Locator("button.e-primary", new() { HasText = "Traer las elegidas (1)" }).ClickAsync();
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync("#linea-0-cantidad", "la remisión traída");
        await GuardadaAsync();
        await Expect(Contenido.Locator(".ventana-aviso")).ToContainTextAsync($"Factura desde las remisiones {remision}");
        await Expect(Pagina.Locator("#linea-0-precio")).ToBeDisabledAsync();
        await DigitarValorAsync("9", "más de lo pendiente");
        await TeclaAsync("Enter");
        await AvisoAsync("De esta línea quedan 2 por facturar: la cantidad se puede bajar, no subir.");
        await Expect(Pagina.Locator("#linea-0-cantidad")).ToHaveValueAsync(new Regex("^2(,0+)?$"));
        await TeclaAsync("Control+A");
        await DigitarValorAsync("1", "se factura en parte");
        await TeclaAsync("Enter");
        await GuardadaAsync();
        // Hasta aquí: confirmarla pide una resolución de facturación, que esta cooperativa no tiene (la prueba CicloComercialTests, por la API).
        var guardada = _mandado.De("PUT", Borrador)[^1];
        guardada.Cuerpo!["originPublicIds"]!.AsArray().Should().ContainSingle();
        Cifra(guardada.Cuerpo["lines"]![0]!["quantity"]).Should().Be(1m);
        _mandado.Guardar("factura-traer-documentos");
        SinErrores();
    }

    /// <summary>Una cotización vigente y una remisión por facturar del cliente, confirmadas por la API; devuelve sus números.</summary>
    private async Task<(string Cotizacion, string Remision)> CotizacionYRemisionAsync()
    {
        using var http = Producto.Api.CreateClient();
        var inv = _coop.Ventas.Inv;
        object Lineas(string producto, decimal cantidad) => new[]
        {
            new { productPublicId = inv.P(producto).Id, unitPublicId = inv.P(producto).Unidad, quantity = cantidad, originLinePublicId = (Guid?)null },
        };
        async Task<string> ConfirmadaAsync(string ruta, object cuerpo)
        {
            var borrador = await InventarioE2E.BorradorAsync(http, _coop.Token, ruta, cuerpo);
            var id = borrador.TryGetProperty("documentPublicId", out var d) ? d.GetGuid() : borrador.GetProperty("publicId").GetGuid();
            return (await InventarioE2E.ConfirmarAsync(http, _coop.Token, ruta, id)).GetProperty("displayNumber").GetString()!;
        }
        return (await ConfirmadaAsync("/api/inventory/sales/quotes", new
        {
            documentTypePublicId = inv.Tipos["COT"], warehousePublicId = inv.Bodega("PV1"), counterpartyPersonPublicId = _coop.Cliente,
            validUntil = InventarioE2E.HoyEnColombia.AddDays(10).ToString("yyyy-MM-dd"), lines = Lineas("P5", 1m), payments = Array.Empty<object>(),
        }), await ConfirmadaAsync("/api/inventory/sales/shipments", new
        {
            documentTypePublicId = inv.Tipos["REM"], warehousePublicId = inv.Bodega("PV1"), counterpartyPersonPublicId = _coop.Cliente,
            lines = Lineas("P5", 2m), payments = Array.Empty<object>(),
        }));
    }

    /// <summary>El botón de la barra abre la factura en otra ventana, con la sesión puesta, y las dos trabajan a la vez.</summary>
    [Fact]
    public async Task La_ventana_independiente_vende_por_su_cuenta()
    {
        await AbrirLaFacturaAsync();
        await LineaAsync("P2");
        var otra = await Pagina.Context.RunAndWaitForPageAsync(() => Pagina.GetByLabel("Abrir esta pantalla en una ventana nueva").ClickAsync());
        await otra.WaitForURLAsync(u => u.Contains("/ventas/facturas/nueva", StringComparison.Ordinal));
        await Expect(otra.Locator(CampoDelProducto)).ToBeVisibleAsync(new() { Timeout = 60_000 });
        otra.Url.Should().NotContain("login");

        // La otra se abre con el mismo borrador; una nueva en ella no toca la primera.
        await otra.GotoAsync(new Uri(new Uri(Pagina.Url), "/ventas/facturas/nueva").ToString());
        await Expect(otra.Locator(CampoDelProducto)).ToBeFocusedAsync(new() { Timeout = 60_000 });
        await otra.Keyboard.TypeAsync("P3");
        await otra.Keyboard.PressAsync("Enter");
        await Expect(otra.Locator("#linea-0-cantidad")).ToBeFocusedAsync();
        await Expect(otra.Locator(".estado-guardado")).ToHaveTextAsync("Borrador guardado", new() { Timeout = 10_000 });
        otra.Url.Should().NotBe(Pagina.Url);
        await otra.CloseAsync();

        await PonerCursorAsync(CampoDelProducto);
        await LineaAsync("P3");
        await Expect(Lineas).ToHaveCountAsync(2);
        SinErrores();
    }

    private async Task DosVecesAsync(string tecla, int separacionMs = 15)
    {
        var primera = Pagina.Keyboard.PressAsync(tecla);
        await Task.Delay(separacionMs);
        await Task.WhenAll(primera, Pagina.Keyboard.PressAsync(tecla));
    }
}
