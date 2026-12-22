using System.Globalization;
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
/// Los caminos del punto de venta que el recorrido de la etapa 1 no pisa (feature 036, T450): varios medios con vueltas y descuentos, la venta a
/// crédito que espera aprobación, los rechazos, la respuesta que se demora o se pierde, el punto sin caja o sin POS, imprimir y reimprimir, suspender,
/// recuperar, quitar y descartar, la cotización, el lector en cada momento y la ventana independiente. Además de lo que se ve, comprueba lo que se
/// manda: la ruta, el cuerpo y la clave de operación. La versión con el kit (T451) hace estos mismos recorridos en
/// <see cref="CobroDelPuntoDeVentaConElKitRecorrido"/>: cambia cómo se encuentra cada cosa, no lo que se espera.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public class CobroDelPuntoDeVentaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "cobro-del-punto-de-venta")
{
    private const string Lectura = "#pos-lectura";
    private const string ValorDelAbono = "input[id^='valor-del-abono']";
    private const string Barra = "[id^='barra-de-medios']";
    private const string BotonDeConfirmar = "#pos-confirmar";
    private const string NuevaVenta = "#pos-nueva-venta";

    private static readonly Regex Cobro = new(@"/pos/drafts/[0-9a-f-]{36}/checkout$");
    private static readonly Regex Apertura = new(@"/pos/drafts$");
    private static readonly Regex DeUnaLinea = new(@"/pos/drafts/[0-9a-f-]{36}/lines/[0-9a-f-]{36}$");
    private static readonly Regex Cabecera = new(@"/pos/drafts/[0-9a-f-]{36}$");
    private static readonly Regex MisSesiones = new(@"/cash-sessions\?.*mine=true");

    private PilotoComercial _coop = null!;
    private Escrituras _mandado = null!;

    /// <summary>Si se recorre la versión con el kit, detrás del interruptor «punto-de-venta».</summary>
    protected virtual bool ConElKit => false;

    private string FilasDeLaVenta => ConElKit ? ".pos-lineas-del-kit tbody tr" : "table.pos-lineas tbody tr";
    private ILocator Contenido => Pagina.Locator(".pos-contenido");
    private ILocator Derecha => Pagina.Locator(".pos-columna-derecha");
    private ILocator Lineas => Pagina.Locator(FilasDeLaVenta);
    private ILocator PagosRegistrados => Dialogo.Locator(ConElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr");
    private ILocator SinVentanas => Pagina.Locator(".e-dialog.e-popup-open");

    // ------------------------------------------------------------------------------------------ lo común --

    private async Task AbrirElPosAsync(Func<Task>? antes = null, bool seVende = true)
    {
        _coop = await PilotoComercial.DeLosCobrosAsync(Producto, "pv");
        await SinBorradoresAsync();
        await VentanasDelUsuarioAsync(_coop, ConElKit ? "[\"punto-de-venta\"]" : "[]");
        await EntrarAsync(_coop.Administrador);
        _mandado = new Escrituras(Pagina);
        if (antes is not null) await antes();
        await IrAsync("/pos");
        if (seVende) await CursorEnAsync(Lectura, "al abrir el punto de venta");
        await ListaAsync();
    }

    /// <summary>La venta que dejó a medias un recorrido anterior se descarta: el punto de venta la volvería a abrir.</summary>
    private async Task SinBorradoresAsync()
    {
        using var http = Producto.Api.CreateClient();
        foreach (var venta in (await InventarioE2E.GetAsync(http, _coop.Token, "/api/inventory/pos/drafts")).EnumerateArray())
            await InventarioE2E.ExitoAsync(http, _coop.Token, HttpMethod.Post, $"/api/inventory/pos/drafts/{venta.GetProperty("draftPublicId").GetGuid()}/discard",
                new { reason = "Quedó de otro recorrido." });
    }

    private async Task LeerAsync(string producto)
    {
        var cuantas = await Lineas.CountAsync();
        await CursorEnAsync(Lectura, $"antes de leer {producto}");
        await LectorAsync(_coop.Ventas.Inv.P(producto).CodigoDeBarras);
        await Expect(Lineas).ToHaveCountAsync(cuantas + 1);
        await ListaAsync();
    }

    private async Task<ILocator> VentanaAsync(string tecla, string titulo)
    {
        await TeclaAsync(tecla);
        var ventana = await DialogoAbiertoAsync(tecla);
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync(titulo);
        return ventana;
    }

    private Task<ILocator> AbrirElCobroAsync() => VentanaAsync("F10", "Medios de pago · venta");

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

    /// <summary>Un Enter a propósito. Con el kit, el que llega pegado al que movió el cursor no cuenta (<c>data-sin-rebote</c>).</summary>
    private async Task EnterPensadoAsync()
    {
        if (ConElKit) await Task.Delay(300);
        await TeclaAsync("Enter");
    }

    private string Foto(string nombreDeLaFoto) => ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;

    private void Guardar(string nombre) => _mandado.Guardar(ConElKit ? nombre + "-kit" : nombre);

    private async Task EfectivoAsync()
    {
        await AbrirElCobroAsync();
        await AbonoAsync("", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
    }

    private async Task DatoDelPagoAsync(string etiqueta, string valor)
    {
        var campo = ConElKit ? CamposDelKit.Entrada(Dialogo.Locator(".pago-de-medio"), etiqueta, empieza: true) : Dialogo.Locator(".pago-de-medio label.campo", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(etiqueta)) }).Locator("input").First;
        await campo.FillAsync(valor);
        await campo.BlurAsync();
    }

    private async Task VendidaAsync()
    {
        await Expect(Derecha.Locator(".tirilla")).ToBeVisibleAsync();
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync(NuevaVenta, "la venta cerrada");
        await ListaAsync();
    }

    private Task ImpresionesAsync(int cuantas) => Pagina.WaitForFunctionAsync("n => (window.__impresiones || 0) === n", cuantas);

    private static decimal Cifra(JsonNode? valor) => valor!.GetValue<JsonElement>().GetDecimal();

    private static string Pesos(decimal valor) => valor.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static Task RechazarAsync(IRoute ruta, int estado, string codigo, string mensaje, object? datos = null) => ruta.FulfillAsync(new()
    {
        Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(new { code = codigo, message = mensaje, data = datos }),
    });

    /// <summary>La respuesta de la API, cambiada antes de que llegue a la pantalla.</summary>
    private Task ConRespuestaAsync(Regex ruta, Action<JsonNode> cambiar) => Pagina.RouteAsync(ruta, async r =>
    {
        if (r.Request.Method != "GET") { await r.ContinueAsync(); return; }
        var respuesta = await r.FetchAsync();
        var cuerpo = JsonNode.Parse(await respuesta.TextAsync())!;
        cambiar(cuerpo);
        await r.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = cuerpo.ToJsonString() });
    });

    // ------------------------------------------------------------------------------------------ recorridos --

    [Fact]
    public async Task Varios_medios_descuentos_vueltas_e_impresion()
    {
        await AbrirElPosAsync();
        await LeerAsync("P3");
        await LeerAsync("P7");

        // F7: el descuento de la línea elegida y, otra vez, el del total.
        var descuento = await VentanaAsync("F7", "Descuento (F7)");
        await CursorEnAsync("#pos-dialogo", "F7");
        await DigitarAsync("5", "el descuento de la línea");
        await descuento.GetByRole(AriaRole.Button, new() { Name = "Aplicar" }).ClickAsync();
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync(Lectura, "«Aplicar» el descuento");
        descuento = await VentanaAsync("F7", "Descuento (F7)");
        if (ConElKit) await CamposDelKit.ElegirAsync(descuento, "Se aplica", "Al total");
        else await descuento.Locator("input[name='alcance']").Nth(1).CheckAsync();
        await PonerCursorAsync("#pos-dialogo");
        await DigitarAsync("10", "el descuento del total");
        await descuento.GetByRole(AriaRole.Button, new() { Name = "Aplicar" }).ClickAsync();
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await ListaAsync();
        Cifra(_mandado.De("PATCH", DeUnaLinea)[^1].Cuerpo!["discount"]!["percent"]).Should().Be(0.05m);
        Cifra(_mandado.De("PATCH", Cabecera)[^1].Cuerpo!["documentDiscount"]!["percent"]).Should().Be(0.1m);

        var cobro = await AbrirElCobroAsync();
        var aPagar = decimal.Parse(Regex.Replace(await cobro.Locator(".cobro-a-pagar strong").InnerTextAsync(), @",|(\.\d+)?\s*$", ""), CultureInfo.InvariantCulture);

        // Tarjeta con su datáfono, transferencia con su referencia, un bono que se quita y efectivo con vueltas.
        await AbonoAsync("20000", "Visa Redeban");
        await CursorEnAsync(ValorDelAbono, "Enter en la tarjeta");
        await DatoDelPagoAsync("Aprobación", "A-778");
        await DatoDelPagoAsync("Lote", "12");
        await DatoDelPagoAsync("Últimos 4", "4321");
        await PonerCursorAsync(ValorDelAbono);
        await AbonoAsync("10000", "Transferencia");
        await CursorDentroDeAsync(ConElKit ? ".kit-campo" : "label", "Referencia", "Enter en la transferencia");
        await Expect(PagosRegistrados.Nth(1)).ToContainTextAsync("Falta la referencia");
        await DigitarAsync("TR-9001", "referencia de la transferencia");
        await TeclaAsync("Enter");
        await CursorEnAsync(ValorDelAbono, "Enter en la referencia");
        await AbonoAsync("900000", "Bono de mercancía");
        await Expect(cobro.Locator(".aviso-info")).ToContainTextAsync("no da vueltas");
        await PagosRegistrados.Nth(2).Locator("button[title='Quitar este pago']").ClickAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(2);
        await PonerCursorAsync(ValorDelAbono);
        await AbonoAsync("200000", "Efectivo");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        var vueltas = 30_000m + 200_000m - aPagar;
        await Expect(cobro.Locator(".cobro-vueltas strong")).ToHaveTextAsync(Pesos(vueltas));
        await CapturaDeAsync(cobro, Foto("varios-medios"));

        // Esc vuelve a la venta sin perder los pagos, también con el cursor en «Cerrar la venta»; F10 los encuentra.
        await CerrarConEscAsync("los medios de pago");
        await CursorEnAsync(Lectura, "Esc en el cobro");
        await AbrirElCobroAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(3);
        await TeclaAsync("F10");
        await VendidaAsync();

        var cobrada = _mandado.De("POST", Cobro).Should().ContainSingle().Subject;
        cobrada.Clave.Should().NotBeEmpty();
        Cifra(cobrada.Cuerpo!["expectedAmountDue"]).Should().BeInRange(aPagar - 1m, aPagar + 1m);
        var pagos = cobrada.Cuerpo["payments"]!.AsArray();
        pagos.Should().HaveCount(3);
        (pagos[0]!["authorizationCode"]!.ToString(), pagos[0]!["batchNumber"]!.ToString(), pagos[0]!["last4"]!.ToString()).Should().Be(("A-778", "12", "4321"));
        pagos[0]!["cardTerminalPublicId"]!.ToString().Should().Be(_coop.Ventas.DatafonoRedeban.ToString());
        pagos[1]!["reference"]!.ToString().Should().Be("TR-9001");
        Cifra(pagos[2]!["tendered"]).Should().Be(200_000m);
        pagos.Should().OnlyContain(p => p!["cashSessionPublicId"] != null, "los tres van a la caja abierta");

        // Cerrar imprime una vez; «Imprimir» la repite y el cursor vuelve a «Nueva venta».
        await ImpresionesAsync(1);
        await Derecha.GetByRole(AriaRole.Button, new() { Name = "Imprimir", Exact = true }).ClickAsync();
        await ImpresionesAsync(2);
        await CursorEnAsync(NuevaVenta, "al volver de la impresión");
        await EnterPensadoAsync();
        await CursorEnAsync(Lectura, "Enter en «Nueva venta»");
        await Expect(Lineas).ToHaveCountAsync(0);

        // Ctrl+Alt+R reimprime la última y Ctrl+Alt+H busca cualquiera del día.
        var reimprimir = await VentanaAsync("Control+Alt+R", "Reimprimir la última venta");
        await reimprimir.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Tirilla") }).First.ClickAsync();
        await ImpresionesAsync(3);
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await ListaAsync();
        await CursorEnAsync(Lectura, "al cerrar la reimpresión");
        var ventas = await VentanaAsync("Control+Alt+H", "Ventas para reimprimir");
        await Expect(ventas).ToContainTextAsync("No hay ventas con esos filtros.");
        if (ConElKit) await CamposDelKit.ElegirAsync(ventas, "Tipo", "Todas las ventas");
        else await ventas.Locator("select").First.SelectOptionAsync("todas");
        await Expect(ventas.Locator("table.data-grid tbody")).ToContainTextAsync(Pesos(aPagar));
        await CerrarConEscAsync("las ventas para reimprimir");
        await CursorEnAsync(Lectura, "al cerrar las ventas");
        Guardar("pos-varios-medios");
        SinErrores();
    }

    [Fact]
    public async Task Venta_a_credito_que_espera_aprobacion()
    {
        await AbrirElPosAsync();
        await LeerAsync("P7");

        // Al consumidor final no se le vende a crédito: el medio no se le ofrece.
        var cobro = await AbrirElCobroAsync();
        await Expect(cobro.Locator(ConElKit ? ".panel-de-medios .e-btn" : ".boton-de-medio", new() { HasText = "Efectivo" })).ToBeVisibleAsync();
        await Expect(cobro.Locator(ConElKit ? ".panel-de-medios .e-btn" : ".boton-de-medio", new() { HasText = "Crédito de asociado" })).ToHaveCountAsync(0);
        await CerrarConEscAsync("el cobro");
        await CursorEnAsync(Lectura, "Esc en el cobro");

        await VentanaAsync("F4", "Cliente (F4)");
        await DigitarAsync(PilotoComercial.DocumentoDelAsociado, "documento del cliente");
        await Dialogo.Locator("[role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Pagina.Locator(".pos-barra")).ToContainTextAsync(PilotoComercial.NombreDelAsociado);
        await CursorEnAsync(Lectura, "al elegir el cliente");
        await ListaAsync();

        cobro = await AbrirElCobroAsync();
        await AbonoAsync("", "Crédito de asociado");
        await ListaAsync();
        await Expect(cobro.Locator(".pago-de-medio")).ToContainTextAsync("Crédito provisional a");
        await DatoDelPagoAsync("Cuotas", "4");
        await ListaAsync();
        await TeclaAsync("F10");
        await Expect(Derecha).ToContainTextAsync("Esperando aprobación");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Pagina.Locator(Lectura)).ToBeDisabledAsync();
        // Mientras espera no se empieza otra cosa encima: F9 dice por qué.
        await TeclaAsync("F9");
        await AvisoAsync("La venta espera una aprobación: termine con ella antes de ver las suspendidas.");
        await CapturaDeAsync(Derecha, Foto("esperando-aprobacion"));
        var credito = _mandado.De("POST", Cobro).Should().ContainSingle().Subject.Cuerpo!["payments"]![0]!["credit"]!;
        credito["installments"]!.ToString().Should().Be("4");
        credito["suggestedLineCode"]!.ToString().Should().Be("CONSUMO");
        Guardar("pos-a-credito");
        SinErrores();
    }

    [Fact]
    public async Task El_servidor_rechaza_y_se_reintenta()
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        Func<IRoute, Task>? contestar = null;
        await Pagina.RouteAsync(Cobro, ruta => contestar is { } f ? f(ruta) : ruta.ContinueAsync());
        await EfectivoAsync();

        contestar = ruta => RechazarAsync(ruta, 422, "Inventory.Prevalidation.NotPostable", "La venta no se puede contabilizar: corrija lo indicado.", new
        {
            errors = new[] { new { lineNumber = 1, message = "Falta la cuenta del ingreso.", account = "41359501", whoFixes = new { module = "Contabilidad", page = "Inventario › Matriz" } } },
        });
        await TeclaAsync("F10");
        await Expect(Dialogo.Locator("#cobro-rechazo-contable")).ToContainTextAsync("Línea 1: Falta la cuenta del ingreso. (cuenta 41359501)");
        await AvisoAsync("La venta no se puede contabilizar: corrija lo indicado.");
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await CapturaDeAsync(Dialogo, Foto("rechazo-contable"));

        // El total cambió: se dice, se relee la venta y se vuelve a ella con los pagos.
        contestar = ruta => RechazarAsync(ruta, 422, "Inventory.Document.TotalChanged", "El total cambió.", new { amountDue = 6_000m });
        await TeclaAsync("F10");
        await AvisoAsync("El total cambió: revise la venta y cobre de nuevo.");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await CursorEnAsync(Lectura, "el total cambió");
        await AbrirElCobroAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(1);

        // Sin red: avisa, los pagos siguen y el reintento cobra. (El navegador anota la petición cortada: se miran los errores antes.)
        SinErrores();
        contestar = ruta => ruta.AbortAsync();
        await TeclaAsync("F10");
        await ListaAsync();
        await Expect(SinVentanas).ToHaveCountAsync(1);
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        contestar = null;
        await TeclaAsync("F10");
        await VendidaAsync();

        var cobros = _mandado.De("POST", Cobro);
        cobros.Should().HaveCount(4);
        for (var i = 1; i < cobros.Count; i++)
            (cobros[i].Clave == cobros[i - 1].Clave).Should().Be(JsonNode.DeepEquals(cobros[i].Cuerpo, cobros[i - 1].Cuerpo), "la clave se conserva mientras no cambie lo que se manda");

        // La venta siguiente es otra operación: otra clave al abrirla.
        await TeclaAsync("Enter");
        await LeerAsync("P2");
        _mandado.De("POST", Apertura).Select(e => e.Clave).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        Guardar("pos-rechazos");
    }

    [Theory]
    [InlineData("F10")]
    [InlineData("Enter")]
    [InlineData("clic")]
    public async Task La_respuesta_se_demora_y_se_cobra_una_sola_vez(string como)
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        await Pagina.RouteAsync(Cobro, async ruta => { await Task.Delay(1_500); await ruta.ContinueAsync(); });
        await EfectivoAsync();
        await ListaAsync();

        // Dos veces casi juntas y una más mientras el servidor contesta.
        if (como == "clic") await Dialogo.Locator(BotonDeConfirmar).DblClickAsync();
        else await DosVecesAsync(como);
        await Task.Delay(500);
        if (como != "clic") await Pagina.Keyboard.PressAsync(como);
        await Expect(Derecha.Locator(".tirilla")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await ListaAsync();
        Salida.WriteLine(string.Join("\n", _mandado.Todas.Select(e => $"{e.Metodo} {e.Ruta} {e.Clave}")));
        _mandado.De("POST", Cobro).Select(e => e.Clave).Distinct().Should().ContainSingle("una venta se cobra una sola vez");
        SinErrores();
    }

    [Fact]
    public async Task La_respuesta_se_pierde_y_se_reintenta()
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        var perder = true;
        // El servidor sí la cobró, pero la respuesta no llegó.
        await Pagina.RouteAsync(Cobro, async ruta =>
        {
            if (!perder) { await ruta.ContinueAsync(); return; }
            perder = false;
            await ruta.FetchAsync();
            await ruta.AbortAsync();
        });
        await EfectivoAsync();
        await TeclaAsync("F10");
        await ListaAsync();
        await TeclaAsync("F10");
        await VendidaAsync();
        _mandado.De("POST", Cobro).Select(e => e.Clave).Distinct().Should().ContainSingle("la venta ya cobrada no se cobra otra vez");
    }

    /// <summary>Dos Enter casi juntos en el valor del abono y en el medio: ninguno cobra la venta (arreglo del 2026-12-19, después de T450).</summary>
    [Theory]
    [InlineData("valor", 15)]
    [InlineData("valor", 60)]
    [InlineData("valor", 150)]
    [InlineData("medio", 15)]
    [InlineData("medio", 60)]
    [InlineData("medio", 150)]
    public async Task Dos_Enter_casi_juntos(string donde, int separacionMs)
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        await AbrirElCobroAsync();
        await CursorEnAsync(ValorDelAbono, "F10");
        if (donde == "medio")
        {
            await TeclaAsync("Enter");
            await CursorEnAsync(Barra, "Enter en el valor");
            await Task.Delay(300);
        }
        await DosVecesAsync("Enter", separacionMs);
        await Task.Delay(1_500);
        await ListaAsync();
        var cobros = _mandado.De("POST", Cobro).Count;
        var pagos = await SinVentanas.CountAsync() == 0 ? "cobro cerrado" : $"{await PagosRegistrados.CountAsync()} pago(s)";
        Salida.WriteLine($"Dos Enter en el {donde}, a {separacionMs} ms: {cobros} cobro(s), {pagos}; el cursor, en «{await Teclado.FocoAsync(Pagina)}».");
        // 036 (arreglo del 2026-12-19): el Enter pegado al que llevó el cursor a «Cerrar la venta» no cobra, en las dos versiones (data-sin-rebote).
        cobros.Should().Be(0, "el Enter pegado al anterior no cobra la venta");
        if (donde == "medio") await Expect(PagosRegistrados).ToHaveCountAsync(1);
        if (!ConElKit) return;
        await Expect(PagosRegistrados).ToHaveCountAsync(donde == "medio" ? 1 : 0);
    }

    [Fact]
    public async Task Sin_caja_abierta_o_sin_punto_de_venta()
    {
        var como = "sin caja";
        await AbrirElPosAsync(seVende: false, antes: () => ConRespuestaAsync(MisSesiones, p =>
        {
            var sesiones = (p["items"] ?? p["data"]!["items"])!.AsArray();
            if (como == "sin caja") sesiones.Clear();
            else if (como == "sin POS") sesiones[0]!["pointOfSale"]!["posEnabled"] = false;
            else sesiones[0]!["operatingDate"] = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");
        }));
        await Expect(Contenido).ToContainTextAsync("No tiene una sesión de caja abierta. Abra la caja para vender.");
        await Expect(ConElKit ? Contenido.GetByRole(AriaRole.Button, new() { Name = "Abrir la caja" }) : Contenido.Locator("a[href='/pos/sesiones']")).ToBeVisibleAsync();
        await TeclaAsync("F10");
        await Expect(SinVentanas).ToHaveCountAsync(0);

        como = "sin POS";
        await IrAsync("/pos");
        await Expect(Contenido).ToContainTextAsync("no vende en el POS: cobra en oficina.");

        como = "la de ayer";
        await IrAsync("/pos");
        await CursorEnAsync(Lectura, "con la caja de ayer");
        await Expect(Contenido.Locator("a[href*='/cierre']")).ToBeVisibleAsync();
        SinErrores();
    }

    [Fact]
    public async Task Con_impresion_directa_queda_lista_para_la_siguiente()
    {
        await AbrirElPosAsync(antes: () => ConRespuestaAsync(new Regex(@"/points-of-sale/[0-9a-f-]{36}$"), p =>
        {
            foreach (var caja in (p["cashRegisters"] ?? p["data"]!["cashRegisters"])!.AsArray()) (caja!["directPrint"], caja["printCopies"]) = (true, 2);
        }));
        await LeerAsync("P2");
        await EfectivoAsync();
        await TeclaAsync("F10");
        await ImpresionesAsync(2);
        await Expect(Lineas).ToHaveCountAsync(0);
        await Expect(Derecha.Locator(".tirilla")).ToHaveCountAsync(0);
        await Expect(Pagina.Locator(Lectura)).ToBeEnabledAsync();
        await ListaAsync();
        // Medido y reportado (T450): hoy el cursor no siempre vuelve al campo; el lector vende igual, porque la ráfaga se atiende sin él.
        Salida.WriteLine($"Con impresión directa, el cursor queda en «{await Teclado.FocoAsync(Pagina)}».");
        await LectorAsync(_coop.Ventas.Inv.P("P3").CodigoDeBarras);
        await Expect(Lineas).ToHaveCountAsync(1);
        SinErrores();
    }

    [Fact]
    public async Task Suspender_recuperar_quitar_y_descartar()
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        await VentanaAsync("F8", "Suspender la venta (F8)");
        await CursorEnAsync("#pos-dialogo", "F8");
        await DigitarAsync("Mesa 4", "el rótulo");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Suspender", "Enter en el rótulo");
        await TeclaAsync("Enter");
        await AvisoAsync("Venta suspendida: se recupera con F9 en cualquier caja del punto.");
        await Expect(Lineas).ToHaveCountAsync(0);
        await CursorEnAsync(Lectura, "la venta suspendida");
        await Expect(Pagina.Locator(".pos-barra .pos-insignia")).ToHaveTextAsync("1");

        // Con una venta en curso, F9 ofrece suspenderla y abre la lista con las dos.
        await LeerAsync("P3");
        var suspender = await VentanaAsync("F9", "Suspender y ver las suspendidas (F9)");
        await suspender.GetByRole(AriaRole.Button, new() { Name = "Suspender y ver las suspendidas" }).ClickAsync();
        await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Recuperar una venta (F9)");
        await CursorEnAsync("#pos-dialogo", "la lista de suspendidas");
        var opciones = Dialogo.Locator("[role=option]");
        await Expect(opciones).ToHaveCountAsync(2);
        await ListaAsync();
        if (!(await opciones.First.InnerTextAsync()).Contains("Mesa 4", StringComparison.Ordinal)) await TeclaAsync("ArrowDown");
        await Expect(Dialogo.Locator("[role=option][aria-selected=true]")).ToContainTextAsync("Mesa 4");
        await TeclaAsync("Enter");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(1);
        await Expect(Lineas.First).ToContainTextAsync("P2");
        await CursorEnAsync(Lectura, "la venta recuperada");
        await ListaAsync();

        // Supr quita la elegida; quitar la última descarta la venta.
        await LeerAsync("P7");
        await TeclaAsync("Delete");
        await Expect(Lineas).ToHaveCountAsync(1);
        await ListaAsync();
        await TeclaAsync("Delete");
        await Expect(Contenido).ToContainTextAsync("Lea el primer producto para empezar la venta.");
        await ListaAsync();

        // Se recupera la otra y se descarta con su motivo.
        await VentanaAsync("F9", "Recuperar una venta (F9)");
        await CursorEnAsync("#pos-dialogo", "F9");
        await TeclaAsync("Enter");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(1);
        await CursorEnAsync(Lectura, "la otra venta recuperada");
        await ListaAsync();
        var descartar = await VentanaAsync("Control+Alt+D", "Descartar la venta");
        await CursorEnAsync("#pos-dialogo", "Ctrl+Alt+D");
        var boton = descartar.GetByRole(AriaRole.Button, new() { Name = "Descartar la venta" });
        await Expect(boton).ToBeDisabledAsync();
        await DigitarAsync("El cliente se fue", "el motivo");
        await Pagina.Locator("#pos-dialogo").BlurAsync();
        await boton.ClickAsync();
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(0);
        await CursorEnAsync(Lectura, "la venta descartada");
        _mandado.Todas.Should().OnlyContain(e => e.Clave.Length > 0 || !e.Ruta.Contains("/inventory/"), "toda escritura lleva su clave");
        Guardar("pos-suspendidas");
        SinErrores();
    }

    [Fact]
    public async Task El_lector_en_cada_momento()
    {
        await AbrirElPosAsync();
        var inventario = _coop.Ventas.Inv;

        // «3*» multiplica la lectura siguiente.
        await DigitarAsync("3*", "el multiplicador");
        await TeclaAsync("Enter");
        await Expect(Contenido.Locator(ConElKit ? ".pos-lectura label" : ".pos-multiplicador")).ToContainTextAsync("3");
        await LectorAsync(inventario.P("P2").CodigoDeBarras);
        await Expect(Lineas).ToHaveCountAsync(1);
        await Expect(Lineas.First.Locator("td").Nth(3)).ToHaveTextAsync("3");
        await ListaAsync();

        // Una ráfaga con el cursor fuera del campo también es una lectura.
        await Pagina.EvaluateAsync("() => document.activeElement.blur()");
        await LectorAsync(inventario.P("P3").CodigoDeBarras);
        await Expect(Lineas).ToHaveCountAsync(2);
        await ListaAsync();

        // Un código que no existe abre la búsqueda con él.
        await PonerCursorAsync(Lectura);
        await DigitarAsync("NOEXISTE9", "un código desconocido");
        await TeclaAsync("Enter");
        await AvisoAsync("«NOEXISTE9» no es un código conocido: búsquelo.");
        await DialogoAbiertoAsync("el código desconocido");
        await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Buscar producto (F2)");
        await CerrarConEscAsync("la búsqueda");
        await CursorEnAsync(Lectura, "Esc en la búsqueda");

        // F2 busca por nombre y elige.
        await VentanaAsync("F2", "Buscar producto (F2)");
        await DigitarAsync("PRODUCTO 7", "el nombre");
        await Dialogo.Locator("tr[aria-selected=true]").WaitForAsync();
        await ListaAsync();
        await TeclaAsync("Enter");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(3);
        await CursorEnAsync(Lectura, "el producto elegido");
        await ListaAsync();

        // Con la tirilla en pantalla, la lectura empieza la venta siguiente con ese producto.
        await EfectivoAsync();
        await TeclaAsync("F10");
        await VendidaAsync();
        await LectorAsync(inventario.P("P2").CodigoDeBarras);
        await Expect(Lineas).ToHaveCountAsync(1);
        await Expect(Derecha.Locator(".tirilla")).ToHaveCountAsync(0);
        Guardar("pos-lector");
        SinErrores();
    }

    [Fact]
    public async Task Vendedor_y_cotizacion()
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        await VentanaAsync("F6", "Vendedor (F6)");
        await CerrarConEscAsync("el vendedor");
        await CursorEnAsync(Lectura, "Esc en el vendedor");

        var cotizacion = await CotizacionAsync();
        var buscar = await VentanaAsync("Control+Alt+O", "Cargar cotización");
        await CursorEnAsync("#pos-dialogo", "Ctrl+Alt+O");
        await buscar.Locator("table.data-grid tbody tr").Filter(new() { Has = Pagina.Locator("td", new() { HasTextRegex = new Regex($"^\\s*{Regex.Escape(cotizacion)}\\s*$") }) }).GetByRole(AriaRole.Button, new() { Name = "Cargar" }).ClickAsync();
        await AvisoAsync($"Se cargó la cotización {cotizacion} con sus precios");
        await Expect(SinVentanas).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Pagina.Locator(".pos-barra")).ToContainTextAsync(PilotoComercial.NombreDelCliente);
        await CursorEnAsync(Lectura, "la cotización cargada");
        Guardar("pos-cotizacion");
        SinErrores();
    }

    private async Task<string> CotizacionAsync()
    {
        using var http = Producto.Api.CreateClient();
        var inv = _coop.Ventas.Inv;
        var borrador = await InventarioE2E.BorradorAsync(http, _coop.Token, "/api/inventory/sales/quotes", new
        {
            documentTypePublicId = inv.Tipos["COT"], warehousePublicId = inv.Bodega("PV1"), counterpartyPersonPublicId = _coop.Cliente,
            validUntil = InventarioE2E.HoyEnColombia.AddDays(10).ToString("yyyy-MM-dd"), payments = Array.Empty<object>(),
            lines = new[] { new { productPublicId = inv.P("P5").Id, unitPublicId = inv.P("P5").Unidad, quantity = 1m } },
        });
        var id = borrador.TryGetProperty("documentPublicId", out var d) ? d.GetGuid() : borrador.GetProperty("publicId").GetGuid();
        return (await InventarioE2E.ConfirmarAsync(http, _coop.Token, "/api/inventory/sales/quotes", id)).GetProperty("displayNumber").GetString()!;
    }

    /// <summary>En otra ventana, con la sesión puesta, la venta es la misma: el borrador vive en el servidor.</summary>
    [Fact]
    public async Task La_otra_ventana_sigue_la_misma_venta()
    {
        await AbrirElPosAsync();
        await LeerAsync("P2");
        var punto = Pagina.Url;
        await IrAsync("/ventas/documentos");
        var otra = await Pagina.Context.RunAndWaitForPageAsync(() => Pagina.GetByLabel("Abrir esta pantalla en una ventana nueva").ClickAsync());
        await Expect(otra.Locator(".erp-content")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await otra.GotoAsync(punto);
        await Expect(otra.Locator(Lectura)).ToBeFocusedAsync(new() { Timeout = 60_000 });
        await Expect(otra.Locator(FilasDeLaVenta)).ToHaveCountAsync(1);
        await otra.CloseAsync();
        await IrAsync("/pos");
        await Expect(Lineas).ToHaveCountAsync(1);
        await LeerAsync("P3");
        SinErrores();
    }

    private async Task DosVecesAsync(string tecla, int separacionMs = 15)
    {
        var primera = Pagina.Keyboard.PressAsync(tecla);
        await Task.Delay(separacionMs);
        await Task.WhenAll(primera, Pagina.Keyboard.PressAsync(tecla));
    }
}
