using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los caminos de la Caja de Recaudo que el recorrido de la etapa 1 no pisa (feature 036, T455): varios medios con vueltas, la impresión y el correo, cada
/// clase de cosa que se paga con sus campos, la mora, las cuotas elegidas, repartir, los rechazos, los avisos de cumplimiento, la respuesta que se demora o
/// se pierde, la caja sin abrir o de ayer, cancelar y la ventana independiente. Además de lo que se ve, comprueba lo que se manda. La API de la caja la
/// contesta <see cref="CajaFingida"/>; el cobro de verdad es <see cref="CajaDeRecaudoRecorrido"/>. La versión con el kit (T456) hace estos mismos recorridos
/// en <see cref="CobroDeLaCajaConElKitRecorrido"/>: cambia cómo se encuentra cada cosa, no lo que se espera.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public class CobroDeLaCajaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "cobro-de-la-caja")
{
    /// <summary>Si se recorre la versión con el kit, detrás del interruptor «caja-de-recaudo».</summary>
    protected virtual bool ConElKit => false;

    private const string Buscador = "input[id^='buscador-persona']";
    private const string Lista = "#lista-pagable";
    private const string ValorDelAbono = "input[id^='valor-del-abono']";
    private const string Barra = "[id^='barra-de-medios']";
    private const string BotonDeConfirmar = "#caja-confirmar";
    private const string NuevaOperacion = "#pago-registrado-nueva";

    private static readonly Regex Confirmacion = new(@"/cash-operations/[0-9a-f-]{36}/confirm$");
    private static readonly Regex Apertura = new(@"/cash-operations$");
    private static readonly Regex Simulacion = new(@"/cash-operations/[0-9a-f-]{36}/items$");
    private static readonly Regex Medios = new(@"/cash-operations/[0-9a-f-]{36}/means$");
    private static readonly Regex Abandono = new(@"/cash-operations/[0-9a-f-]{36}/abandon$");
    private static readonly Regex MiSesion = new(@"/api/receipts/sessions/current");

    private PilotoDeCartera _coop = null!;
    private Escrituras _mandado = null!;
    private CajaFingida _caja = null!;

    private ILocator Persona => Pagina.Locator(".caja-zona-persona");
    private ILocator QuePaga => Pagina.Locator(".caja-zona-que-paga");
    private ILocator ZonaDeMedios => Pagina.Locator(".caja-zona-medios");
    private ILocator Items => QuePaga.Locator(".item-de-caja");
    private ILocator PagosRegistrados => Dialogo.Locator(ConElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr");
    private ILocator Ventanas => Pagina.Locator(".e-dialog.e-popup-open");

    // ------------------------------------------------------------------------------------------ lo común --

    private async Task AbrirLaCajaAsync(Func<Task>? antes = null, bool seCobra = true)
    {
        _coop = ConElKit ? await PilotoDeCartera.DeLaCajaConElKitAsync(Producto) : await PilotoDeCartera.DeLaCajaAsync(Producto);
        _caja = new CajaFingida(_coop.Caja.Persona);
        await EntrarAsync(_coop.Administrador);
        _mandado = new Escrituras(Pagina);
        await _caja.PonerAsync(Pagina);
        if (antes is not null) await antes();
        await IrAsync("/recaudo/caja");
        if (seCobra) await CursorEnAsync(Buscador, "al abrir la caja");
        await ListaAsync();
    }

    private async Task ConLaPersonaAsync()
    {
        await CursorEnAsync(Buscador, "antes de buscar a la persona");
        await DigitarAsync(_coop.DocumentoDelAsociado, "documento de la persona");
        await Expect(Pagina.Locator(".lista-de-busqueda:not(#lista-pagable) [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await CursorEnAsync(Lista, "Enter en el buscador");
        await ListaAsync();
    }

    private ILocator EnLaLista(string texto) => Pagina.Locator(Lista + " [role=option]", new() { HasText = texto });

    private ILocator Item(string texto) => Items.Filter(new() { HasText = texto });

    private async Task AgregarAsync(string texto)
    {
        var cuantos = await Items.CountAsync();
        await SimulandoAsync($"agregar {texto}", async () =>
        {
            await EnLaLista(texto).ClickAsync();
            await Expect(Items).ToHaveCountAsync(cuantos + 1);
        });
    }

    private ILocator Campo(ILocator zona, string etiqueta, string control = "input") => ConElKit
        ? CamposDelKit.Campo(zona, etiqueta, empieza: true).Locator(control == "input" ? "input:not([type=hidden])" : control).First
        : zona.Locator("label.campo", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(etiqueta)) }).Locator(control).First;

    private async Task EscribirAsync(ILocator campo, string valor)
    {
        await campo.FillAsync(valor);
        await campo.BlurAsync();
        await ListaAsync();
    }

    /// <summary>Lo mismo en un ítem de «Qué paga»: cada cambio se simula.</summary>
    private Task CambiarAsync(ILocator campo, string valor) => SimulandoAsync($"escribir {valor}", () => EscribirAsync(campo, valor));

    private Task ElegirAsync(ILocator item, string etiqueta, string opcion) =>
        SimulandoAsync($"{etiqueta}: {opcion}", () => Campo(item, etiqueta, "select").SelectOptionAsync(new SelectOptionValue { Label = opcion }));

    private Task MarcarAsync(ILocator item, string texto, bool marcada = true) => SimulandoAsync(texto, () => PonerAsync(Casilla(item, texto), marcada));

    private static ILocator Casilla(ILocator zona, string texto) => zona.Locator("label", new() { HasText = texto }).Locator("input[type=checkbox]");

    /// <summary>La casilla del kit dibuja su marco encima del control: se pulsa ahí, como una persona.</summary>
    private async Task PonerAsync(ILocator casilla, bool marcada = true)
    {
        if (!ConElKit)
        {
            await casilla.SetCheckedAsync(marcada);
            return;
        }
        if (await casilla.IsCheckedAsync() != marcada) await casilla.Locator("xpath=..").Locator(".e-frame").ClickAsync();
        await Expect(casilla).ToBeCheckedAsync(new() { Checked = marcada });
    }

    /// <summary>Un Enter a propósito. Con el kit, el que llega pegado al que movió el cursor no cuenta (<c>data-sin-rebote</c>).</summary>
    private async Task EnterPensadoAsync()
    {
        if (ConElKit) await Task.Delay(300);
        await TeclaAsync("Enter");
    }

    private Task AlConfirmarAsync(string valor, string texto) => ConElKit
        ? CamposDelKit.ElegirAsync(Pagina.Locator(".caja-impresion"), "Al confirmar", texto)
        : Pagina.Locator(".caja-impresion select").SelectOptionAsync(valor);

    private string Foto(string nombreDeLaFoto) => ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;

    private void Guardar(string nombre) => _mandado.Guardar(ConElKit ? nombre + "-kit" : nombre);

    private async Task<ILocator> AbrirElCobroAsync()
    {
        await TeclaAsync("F10");
        var cobro = await DialogoAbiertoAsync("F10 (cobrar)");
        await Expect(cobro.Locator(".e-dlg-header")).ToContainTextAsync("Medios de pago");
        return cobro;
    }

    /// <summary>
    /// Vuelve a abrir el cobro con los pagos completos. Hoy el cursor queda en la barra de medios y con él ahí F10 no hace nada (se reporta con T455): se
    /// lleva a «Confirmar».
    /// </summary>
    private async Task ReabrirElCobroAsync()
    {
        await AbrirElCobroAsync();
        await Expect(Dialogo.Locator(BotonDeConfirmar)).ToBeEnabledAsync();
        await PonerCursorAsync(BotonDeConfirmar);
    }

    private async Task AbonoAsync(string valor, string medio)
    {
        await CursorEnAsync(ValorDelAbono, $"antes del abono con {medio}");
        if (valor.Length > 0) await DigitarValorAsync(valor, $"valor con {medio}");
        await TeclaAsync("Enter");
        await CursorEnAsync(Barra, "Enter en el valor");
        var marcado = Dialogo.Locator(ConElKit ? "[data-medio=marcado]" : ".boton-de-medio.marcado");
        for (var i = 0; i < 6 && !(await marcado.InnerTextAsync()).Trim().EndsWith(medio, StringComparison.Ordinal); i++)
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

    /// <summary>La cuota de un crédito al día, con el efectivo ya registrado: falta confirmar.</summary>
    private async Task ListaParaConfirmarAsync()
    {
        await ConLaPersonaAsync();
        await AgregarAsync(CajaFingida.AlDia);
        await AbrirElCobroAsync();
        await AbonoAsync("", "EFCJ");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await ListaAsync();
    }

    private async Task RegistradoAsync()
    {
        await Pagina.Locator(ConElKit ? ".kit-dialogo.e-popup-open:has(#pago-registrado-nueva)" : ".e-dialog.e-popup-open.dialogo-pago-registrado").WaitForAsync();
        await CursorEnAsync(NuevaOperacion, "el pago registrado");
        await ListaAsync();
    }

    private Task ImpresionesAsync(int cuantas) => Pagina.WaitForFunctionAsync("n => (window.__impresiones || 0) === n", cuantas);

    private async Task DosVecesAsync(string tecla, int separacionMs = 15)
    {
        var primera = Pagina.Keyboard.PressAsync(tecla);
        await Task.Delay(separacionMs);
        await Task.WhenAll(primera, Pagina.Keyboard.PressAsync(tecla));
    }

    private static decimal Cifra(JsonNode? valor) => valor!.GetValue<JsonElement>().GetDecimal();

    /// <summary>Hace el cambio y espera la simulación que sale sola 400 ms después: la pantalla queda en reposo antes de que salga.</summary>
    private async Task SimulandoAsync(string que, Func<Task> cambio)
    {
        var antes = _mandado.De("PUT", Simulacion).Count;
        await cambio();
        for (var i = 0; i < 100 && _mandado.De("PUT", Simulacion).Count == antes; i++) await Task.Delay(50);
        _mandado.De("PUT", Simulacion).Count.Should().BeGreaterThan(antes, $"«{que}» se simula solo");
        await ListaAsync();
    }

    private JsonArray UltimosItems() => _mandado.De("PUT", Simulacion)[^1].Cuerpo!["items"]!.AsArray();

    private void UnaClavePorCobro(string porque) => _mandado.De("POST", Confirmacion).Select(e => e.Clave).Distinct().Should().ContainSingle(porque);

    // ------------------------------------------------------------------------------------------ recorridos --

    [Fact]
    public async Task Varios_medios_vueltas_impresion_y_correo()
    {
        await AbrirLaCajaAsync();
        await ConLaPersonaAsync();
        await AgregarAsync(CajaFingida.AlDia);
        var cobro = await AbrirElCobroAsync();
        await CursorEnAsync(ValorDelAbono, "F10");
        await AbonoAsync("30000", "TRCJ");
        await DigitarEnLaReferenciaAsync("TR-9001");
        await AbonoAsync("10000", "TRCJ");
        await PagosRegistrados.Nth(1).Locator("button[title='Quitar este pago']").ClickAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await PonerCursorAsync(ValorDelAbono);
        await AbonoAsync("50000", "EFCJ");
        await CursorEnAsync(BotonDeConfirmar, "Enter en el efectivo");
        await Expect(cobro.Locator(".cobro-vueltas strong")).ToHaveTextAsync("5,600");
        await CapturaDeAsync(cobro, Foto("varios-medios"));

        // Esc vuelve a la caja sin perder los pagos; F10 los encuentra y otro F10 confirma. Se pulsa con el cursor en los medios: con él en «Confirmar»,
        // hoy Esc no hace nada (se reporta con T455).
        await PonerCursorAsync(Barra);
        await CerrarConEscAsync("los medios de pago");
        await Expect(ZonaDeMedios.Locator(".pos-vueltas")).ToContainTextAsync("5,600");
        await ReabrirElCobroAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(2);
        await TeclaAsync("F10");
        await RegistradoAsync();

        var medios = _mandado.De("PUT", Medios).Should().ContainSingle().Subject.Cuerpo!["means"]!.AsArray();
        medios.Should().HaveCount(2);
        medios[0]!["reference"]!.ToString().Should().Be("TR-9001");
        medios[0]!["ownBankAccountPublicId"].Should().NotBeNull("la transferencia entra a una cuenta propia");
        Cifra(medios[1]!["amount"]).Should().Be(50_000m, "el efectivo viaja por lo recibido");
        _mandado.De("POST", Confirmacion).Should().ContainSingle().Subject.Clave.Should().NotBeEmpty();

        // «Sólo mostrar los botones»: nada se imprime solo. La tirilla y la carta, con sus teclas o sus botones.
        await Pagina.EvaluateAsync("() => new Promise(r => setTimeout(r, 300))");
        await ImpresionesAsync(0);
        await TeclaAsync("Control+P");
        await ImpresionesAsync(1);
        await CerrarConEscAsync("el pago registrado");
        await CursorEnAsync("#caja-nueva", "Esc en «Pago registrado»");
        await EscribirAsync(Campo(ZonaDeMedios, "Correo (opcional)"), "persona@correo.test");
        await ZonaDeMedios.GetByRole(AriaRole.Button, new() { Name = "Enviar por correo" }).ClickAsync();
        await AvisoAsync("El recibo se envió a");
        _mandado.De("/notify").Should().ContainSingle().Subject.Cuerpo!["email"]!.ToString().Should().Be("persona@correo.test");
        await CapturaDeAsync(ZonaDeMedios, Foto("recibo-en-la-caja"));
        await ZonaDeMedios.GetByRole(AriaRole.Button, new() { Name = "Ver el pago" }).ClickAsync();
        await RegistradoAsync();

        // La siguiente es otra operación: otra clave. Con «Imprimir tirilla», sale sola al confirmar.
        await Task.Delay(1_600);
        await TeclaAsync("Enter");
        await CursorEnAsync(Buscador, "Enter en «Nueva operación»");
        await AlConfirmarAsync("tirilla", "Imprimir tirilla");
        await ListaAsync();
        await PonerCursorAsync(Buscador);
        await ListaParaConfirmarAsync();
        await TeclaAsync("F10");
        await RegistradoAsync();
        await ImpresionesAsync(2);
        await Expect(Dialogo).ToContainTextAsync("Se envió a imprimir en tirilla.");
        _mandado.De("POST", Confirmacion).Select(e => e.Clave).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        _mandado.De("POST", Apertura).Select(e => e.Clave).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        await Dialogo.GetByRole(AriaRole.Button, new() { Name = "Cerrar", Exact = true }).ClickAsync();
        await AlConfirmarAsync("preguntar", "Sólo mostrar los botones");
        await ListaAsync();
        _mandado.Todas.Should().OnlyContain(e => e.Clave.Length > 0 || !e.Ruta.Contains("/receipts/"), "toda escritura lleva su clave");
        Guardar("caja-varios-medios");
        SinErrores();
    }

    private async Task DigitarEnLaReferenciaAsync(string referencia)
    {
        // La cuenta propia ya viene elegida (hay una sola), pero el cursor pasa por ella.
        await CursorDentroDeAsync(ConElKit ? ".kit-campo" : "label", "Cuenta propia", "Enter en la transferencia");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync(ConElKit ? ".kit-campo" : "label", "Referencia", "Enter en la cuenta propia");
        await DigitarAsync(referencia, "la referencia");
        await TeclaAsync("Enter");
        await CursorEnAsync(ValorDelAbono, "Enter en la referencia");
    }

    /// <summary>Cada clase de ítem, con los campos que pide y lo que dice «Antes de cobrar».</summary>
    [Fact]
    public async Task Cada_cosa_que_se_paga_con_sus_campos()
    {
        await AbrirLaCajaAsync();
        _caja.ConAvisos = true;
        await ConLaPersonaAsync();
        await Expect(Persona).ToContainTextAsync("Aviso de la persona.");
        await Expect(Persona).ToContainTextAsync("Anticipo de compra 12,000 (se cruza con el medio Cruce de anticipo)");
        await Expect(Persona).ToContainTextAsync("8,000 disponibles");
        // Reportado (T455): con los tres avisos y la distribución apilada, en 1366 × 768 la lista queda sin alto y no se le puede hacer clic.
        Salida.WriteLine($"Con avisos, anticipos y saldo a favor, el alto de la lista es {await Pagina.Locator(Lista).EvaluateAsync<double>("e => Math.round(e.getBoundingClientRect().height)")} px.");
        _caja.ConAvisos = false;
        await PonerAsync(Casilla(Persona, "También como codeudor"));
        await ListaAsync();
        await PonerAsync(Casilla(Persona, "También como codeudor"), false);
        await ListaAsync();
        await Expect(Persona.Locator(".grupo-pagable")).ToHaveTextAsync(["Cartera · créditos", "Aportes y ahorros", "Contabilidad y Comercial · facturas", "Conceptos varios"]);

        // Un crédito bloqueado no entra, y uno que ya está no entra dos veces.
        await EnLaLista(CajaFingida.Bloqueado).ClickAsync(new() { Force = true });
        await AvisoAsync("No se puede pagar: en proceso de insolvencia.");
        await AgregarAsync(CajaFingida.AlDia);
        await EnLaLista(CajaFingida.AlDia).ClickAsync();
        await AvisoAsync("ya está en «Qué paga»");
        await Expect(Items).ToHaveCountAsync(1);
        await Expect(Item(CajaFingida.AlDia)).ToContainTextAsync("Abona: Capital 59,520 · Interés corriente 14,880");

        // Con mora sólo se ofrece lo exigible, la cancelación o una cuota vencida; sin mora, todas.
        await AgregarAsync(CajaFingida.EnMora);
        var enMora = Item(CajaFingida.EnMora);
        await Expect(Campo(enMora, "Modalidad", "select").Locator("option")).ToHaveTextAsync(["Lo vencido", "Cancelación total", "Cuota específica"]);
        await CambiarAsync(Campo(enMora, "Valor"), "100000");
        await Expect(enMora).ToContainTextAsync("paga menos de lo exigible (220,000): el crédito sigue en mora por 120,000.");

        // El abono extraordinario pide la elección del deudor; el anticipo, que acepte el aviso; la cuota específica, su número.
        var alDia = Item(CajaFingida.AlDia);
        await ElegirAsync(alDia, "Modalidad", "Abono extraordinario a capital");
        await Expect(ZonaDeMedios.Locator(".caja-problemas")).ToContainTextAsync("el deudor tiene que elegir si el abono reduce el plazo o la cuota.");
        await TeclaAsync("F10");
        await AvisoAsync("Antes de cobrar:");
        await Expect(Ventanas).ToHaveCountAsync(0);
        await ElegirAsync(alDia, "Elección del deudor", "Reducir la cuota");
        UltimosItems()[0]!["choice"]!.ToString().Should().Be("2");
        await ElegirAsync(alDia, "Modalidad", "Anticipo");
        await MarcarAsync(alDia, "El deudor acepta que el anticipo no abona a capital");
        ((bool)UltimosItems()[0]!["advanceNoticeAccepted"]!).Should().BeTrue();
        await ElegirAsync(alDia, "Modalidad", "Cuota específica");
        await CambiarAsync(Campo(alDia, "Cuota"), "5");
        UltimosItems()[0]!["installmentNumber"]!.ToString().Should().Be("5");
        await ElegirAsync(alDia, "Modalidad", "Cuota del ciclo");
        await CambiarAsync(Campo(alDia, "Valor"), "1000");
        await Expect(alDia).ToContainTextAsync("sin nada exigible se paga al menos una cuota completa: 74,400.");
        await CambiarAsync(Campo(alDia, "Valor"), "74400");
        Cifra(UltimosItems()[0]!["amount"]).Should().Be(74_400m);

        // La cuota que ya va en la pagaduría: el cajero la deja o la incluye.
        await AgregarAsync(CajaFingida.Enviada);
        var enviada = Item(CajaFingida.Enviada);
        await ElegirAsync(enviada, "Modalidad", "Cancelación total");
        await MarcarAsync(enviada, "Dejar la cuota enviada para que la pague su canal");
        UltimosItems()[2]!["loanModality"]!.ToString().Should().Be("8");
        Cifra(UltimosItems()[2]!["amount"]).Should().Be(915_000m);
        await CapturaDeAsync(QuePaga, Foto("creditos"));
        Guardar("caja-creditos");

        // «Quitar» un ítem y Ctrl+Supr los quita todos.
        await SimulandoAsync("quitar", () => enviada.Locator("button[title='Quitar']").ClickAsync());
        await Expect(Items).ToHaveCountAsync(2);
        await TeclaAsync("Control+Delete");
        await AvisoAsync("Se quitaron los 2 ítems de «Qué paga».");
        await Expect(Items).ToHaveCountAsync(0);

        // Los conceptos: con lista de terceros y descuento, con un tercero que se busca y con el tercero del concepto.
        await AgregarAsync("SOAT");
        var soat = Item("SOAT");
        await ElegirAsync(soat, "Tercero", "ASEGURADORA DOS · 801");
        await CambiarAsync(Campo(soat, "Documento cruce"), "PZ-1");
        await ElegirAsync(soat, "Descuento", "Mitad de precio · 50 % · sólo asociados");
        await Expect(soat).ToContainTextAsync("−300,000 · paga 300,000");
        await Expect(QuePaga).ToContainTextAsync("Descuentos");
        await AgregarAsync("DONA");
        var dona = Item("DONA");
        await Expect(dona).ToContainTextAsync("escriba el valor que paga.");
        await CambiarAsync(Campo(dona, "Valor"), "15000");
        await Expect(dona).ToContainTextAsync("elija el tercero del concepto.");
        await dona.Locator(Buscador).FillAsync(_coop.DocumentoDelAsociado);
        await dona.Locator("[role=option]").First.WaitForAsync();
        await SimulandoAsync("el tercero", () => dona.Locator("[role=option]").First.ClickAsync());
        await Expect(dona.Locator(".persona-chip")).ToBeVisibleAsync();
        await ListaAsync();
        await AgregarAsync("POLIZA");
        await Expect(Item("POLIZA")).ToContainTextAsync("Tercero: ASEGURADORA UNO");
        await AgregarAsync("FV-900");
        await AgregarAsync("AP-000201");
        await Expect(ZonaDeMedios).ToContainTextAsync("Todo listo para cobrar.");
        var items = UltimosItems();
        items.Should().HaveCount(5);
        (items[0]!["beneficiaryPersonPublicId"]!.ToString(), items[0]!["crossDocument"]!.ToString(), items[0]!["discountOptionCode"]!.ToString())
            .Should().Be((CajaFingida.Id(502).ToString(), "PZ-1", "MITAD"));
        items[1]!["beneficiaryPersonPublicId"]!.ToString().Should().Be(_coop.Caja.Persona.ToString());
        items[4]!["installmentPublicIds"]!.AsArray().Should().HaveCount(2);
        await CapturaDeAsync(QuePaga, Foto("conceptos"), dona.Locator(".persona-chip"));
        Guardar("caja-conceptos");
        SinErrores();
    }

    [Fact]
    public async Task Lo_exigible_repartir_y_elegir_cuotas()
    {
        await AbrirLaCajaAsync();
        await ConLaPersonaAsync();

        // F4: todo lo exigible.
        await TeclaAsync("F4");
        await Expect(Items).ToHaveCountAsync(2);
        await Expect(QuePaga).ToContainTextAsync("Total a pagar · 2 ítem(s)");
        await ListaAsync();

        // F6: lo que entrega se reparte con la prelación (aportes antes que créditos).
        await Expect(QuePaga).ToContainTextAsync("Prelación de la cooperativa: aportes → créditos.");
        await EscribirAsync(Campo(QuePaga, "Valor que entrega"), "150000");
        await Expect(QuePaga).ToContainTextAsync("Lo repartido pasa lo que entrega en 170,000.");
        await SimulandoAsync("F6", () => TeclaAsync("F6"));
        UltimosItems().Select(i => Cifra(i!["amount"])).Should().Equal(50_000m, 100_000m);

        // F7: todo lo que debe, cada crédito por su cancelación.
        await SimulandoAsync("F7", () => TeclaAsync("F7"));
        await Expect(Items).ToHaveCountAsync(5);
        UltimosItems().Select(i => Cifra(i!["amount"])).Should().Equal(1_950_000m, 2_800_000m, 1_000_000m, 100_000m, 35_000m);
        await TeclaAsync("Control+Delete");
        await Expect(Items).ToHaveCountAsync(0);
        await ListaAsync();

        // F3 muestra el crédito marcado por dentro; las cuotas elegidas entran una por una, con su descuento.
        await AgregarAsync(CajaFingida.AlDia);
        await PonerCursorAsync(Lista);
        await TeclaAsync("F3");
        var detalle = await DialogoAbiertoAsync("F3 (por dentro)");
        await Expect(detalle.Locator(".e-dlg-header")).ToContainTextAsync("Obligación " + CajaFingida.AlDia);
        await PonerAsync(detalle.Locator("input[type=checkbox]").Nth(1));
        await PonerAsync(Casilla(detalle, "Aplicar descuento por pago anticipado"));
        await SimulandoAsync("las cuotas elegidas", () => detalle.GetByRole(AriaRole.Button, new() { Name = "Agregar a «Qué paga»" }).ClickAsync());
        await Expect(Ventanas).ToHaveCountAsync(0);
        await Expect(Items).ToHaveCountAsync(3);
        await ListaAsync();
        var conDescuento = Item("cuota 5");
        await Expect(conDescuento).ToContainTextAsync("Descuento por pago anticipado");
        await MarcarAsync(conDescuento, "Descuento por pago anticipado", marcada: false);
        ((bool)UltimosItems()[2]!["applyAdvanceDiscount"]!).Should().BeFalse();

        // Las cuotas de la cuenta se marcan en orden: quitar la primera quita la segunda.
        await EnLaLista("AP-000201").Locator("button", new() { HasText = "Cuotas" }).ClickAsync();
        var cuotas = await DialogoAbiertoAsync("«Cuotas»");
        await Expect(cuotas.Locator(".e-dlg-header")).ToContainTextAsync("Cuotas pendientes · AP-000201");
        await CapturaDeAsync(cuotas, Foto("cuotas-de-la-cuenta"));
        await PonerAsync(cuotas.Locator("tbody input[type=checkbox]").Nth(1), false);
        await Expect(ConElKit ? cuotas.Locator("p", new() { HasText = "Marcadas" }) : cuotas.Locator("tfoot")).ToContainTextAsync("50,000");
        await SimulandoAsync("las cuotas de la cuenta", () => cuotas.GetByRole(AriaRole.Button, new() { Name = "Agregar a «Qué paga»" }).ClickAsync());
        await Expect(Ventanas).ToHaveCountAsync(0);
        await Expect(Item("AP-000201")).ToContainTextAsync("2098-11");
        await ListaAsync();
        UltimosItems()[3]!["installmentPublicIds"]!.AsArray().Should().ContainSingle();

        // En mora, por dentro se marca hasta qué cuota vencida se abona.
        await EnLaLista(CajaFingida.EnMora).Locator("button", new() { HasText = "Detalle" }).ClickAsync();
        detalle = await DialogoAbiertoAsync("«Detalle»");
        await PonerAsync(detalle.Locator("input[type=checkbox]").First);
        await SimulandoAsync("las cuotas elegidas", () => detalle.GetByRole(AriaRole.Button, new() { Name = "Agregar a «Qué paga»" }).ClickAsync());
        await Expect(Item(CajaFingida.EnMora)).ToContainTextAsync("lo exigible");
        await ListaAsync();
        Cifra(UltimosItems()[4]!["amount"]).Should().Be(110_000m);
        Guardar("caja-cuotas");
        SinErrores();
    }

    [Fact]
    public async Task El_servidor_rechaza_y_se_reintenta()
    {
        await AbrirLaCajaAsync();
        await ListaParaConfirmarAsync();
        var item = UltimosItems()[0]!["itemId"]!.ToString();
        var rechazo = new { items = new[] { new { itemId = item, code = "Lending.Payment.Locked", message = "El crédito está en revisión." } } };

        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(422, "Receipts.Receipt.ItemRejected", "Un ítem no se puede cobrar.", rechazo));
        await TeclaAsync("F10");
        await AvisoAsync("Un ítem no se puede cobrar.");
        await Expect(Ventanas).ToHaveCountAsync(1);
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await ListaAsync();
        // Tras el rechazo el cursor no queda en ninguna parte y Esc no cierra (se reporta con T455): se vuelve con el botón.
        Salida.WriteLine($"Tras un rechazo, el cursor queda en «{await Teclado.FocoAsync(Pagina)}».");
        await Dialogo.GetByRole(AriaRole.Button, new() { Name = "Volver a la caja" }).ClickAsync();
        await Expect(Ventanas).ToHaveCountAsync(0);
        await Expect(Items.First).ToContainTextAsync("El crédito está en revisión.");
        await CapturaDeAsync(QuePaga, Foto("rechazado"));

        // La distribución cambió: se vuelve a simular y la misma clave sirve para repetir.
        await CambiarAsync(Campo(Items.First, "Valor"), "80000");
        await CambiarAsync(Campo(Items.First, "Valor"), "74400");
        await ReabrirElCobroAsync();
        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(409, "Receipts.Receipt.DistributionChanged", "La distribución cambió: revísela y confirme de nuevo."));
        await TeclaAsync("F10");
        await AvisoAsync("La distribución cambió");
        await ListaAsync();

        // La simulación que falla tampoco cobra.
        _caja.Simulaciones.Enqueue(CajaFingida.Rechazo(422, "Receipts.Receipt.ItemRejected", "El valor pasa lo que debe.", rechazo));
        await TeclaAsync("F10");
        await AvisoAsync("El valor pasa lo que debe.");
        await ListaAsync();
        var confirmadas = _mandado.De("POST", Confirmacion).Count;
        confirmadas.Should().Be(2);

        // Sin red: avisa y los pagos siguen. (El navegador anota la petición cortada: se miran los errores antes.)
        SinErrores();
        _caja.Confirmaciones.Enqueue(ruta => ruta.AbortAsync());
        await TeclaAsync("F10");
        await Expect(Dialogo.Locator(BotonDeConfirmar)).ToBeEnabledAsync();
        await ListaAsync();
        await Expect(PagosRegistrados).ToHaveCountAsync(1);
        await TeclaAsync("F10");
        await RegistradoAsync();
        UnaClavePorCobro("la clave se conserva hasta que el cobro se registra");
        Guardar("caja-rechazos");
    }

    [Fact]
    public async Task Los_avisos_de_cumplimiento()
    {
        await AbrirLaCajaAsync();
        await ListaParaConfirmarAsync();

        // Origen de los fondos: sin el soporte no se registra.
        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(422, "Receipts.Compliance.DeclarationRequired", "Falta la declaración del origen de los fondos."));
        await TeclaAsync("F10");
        await AvisoAsync("Falta la declaración del origen de los fondos.");
        await EscribirAsync(Campo(Dialogo, "Origen de los fondos"), "Venta de una moto");
        // Con el kit, el texto sale seleccionado o no según cuándo llega el foco: End lo deja siempre igual en la captura.
        if (ConElKit) await Campo(Dialogo, "Origen de los fondos").PressAsync("End");
        await CapturaDeAsync(Dialogo, Foto("origen-de-los-fondos"));
        await Dialogo.GetByRole(AriaRole.Button, new() { Name = "Registrar la declaración" }).ClickAsync();
        await AvisoAsync("Escriba el origen y adjunte el soporte.");
        _mandado.De("/declaration").Should().BeEmpty();

        // Quién efectúa el pago: se elige y se confirma de una vez.
        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(422, "Receipts.Compliance.DeliveredByRequired", "Diga quién entrega el dinero."));
        await Dialogo.Locator(BotonDeConfirmar).ClickAsync();
        await Expect(Dialogo).ToContainTextAsync("Diga quién entrega el dinero.");
        await CursorEnAsync(Buscador, "quién efectúa el pago");
        await ListaAsync();
        // Una operación que exige a otra persona presente lo dice y se puede cancelar.
        // Hoy el Enter que elige a quién efectúa el pago ya confirma, sin haberlo registrado (se reporta con T455): esa confirmación es la que pide
        // la aprobación. «Registrar y confirmar» registra después a la persona y confirma otra vez.
        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(428, "Approvals.PresenceRequired", "Necesita aprobación.", new { approvalRequestPublicId = CajaFingida.Id(700), contentSha256 = "abc" }));
        await DigitarAsync(_coop.DocumentoDelAsociado, "quién efectúa");
        await Dialogo.Locator("[role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        var aprobacion = Pagina.Locator(".info-card", new() { HasText = "Aprobación de otra persona" });
        if (ConElKit)
        {
            // Con el kit, ese Enter sólo elige a la persona: el cursor queda en «Registrar y confirmar», que registra y confirma.
            await CursorEnAsync("#caja-registrar-quien", "Enter en quién efectúa el pago");
            _mandado.De("POST", Confirmacion).Should().HaveCount(2, "el Enter que elige a la persona no confirma");
            _mandado.De("/delivered-by").Should().BeEmpty();
            await EnterPensadoAsync();
            await Expect(aprobacion).ToContainTextAsync("Recibo con fecha valor anterior");
            _mandado.De("/delivered-by").Should().ContainSingle();
        }
        else
        {
            await Expect(aprobacion).ToContainTextAsync("Recibo con fecha valor anterior");
            _mandado.De("/delivered-by").Should().BeEmpty();
        }
        _mandado.De("POST", Confirmacion).Should().HaveCount(3);
        // Hoy la tarjeta queda detrás de los medios de pago y no se puede pulsar (se reporta con T455): el clic se manda sin ratón.
        var cancelarla = aprobacion.Locator("button", new() { HasText = "Cancelar" });
        if (ConElKit) await cancelarla.ClickAsync();
        else await cancelarla.DispatchEventAsync("click");
        await Expect(aprobacion).ToHaveCountAsync(0);

        // Retenida: el efectivo queda en custodia.
        _caja.Confirmaciones.Enqueue(CajaFingida.Rechazo(422, "Receipts.Compliance.WithholdRequired", "Coincidencia en listas."));
        // Con el kit, quién efectúa el pago ya quedó registrado: se confirma el recibo.
        if (ConElKit) await Dialogo.Locator(BotonDeConfirmar).ClickAsync();
        else await Dialogo.GetByRole(AriaRole.Button, new() { Name = "Registrar y confirmar" }).ClickAsync();
        await AvisoAsync("La operación quedó retenida por cumplimiento");
        _mandado.De("/delivered-by").Should().ContainSingle().Subject.Cuerpo!["deliveredByPersonPublicId"]!.ToString().Should().Be(_coop.Caja.Persona.ToString());
        _mandado.De("/withhold").Should().ContainSingle();
        UnaClavePorCobro("es la misma operación");
        Guardar("caja-cumplimiento");
        SinErrores();
    }

    [Theory]
    [InlineData("F10")]
    [InlineData("Enter")]
    [InlineData("clic")]
    public async Task La_respuesta_se_demora_y_se_cobra_una_sola_vez(string como)
    {
        await AbrirLaCajaAsync();
        await ListaParaConfirmarAsync();
        await Pagina.RouteAsync(Confirmacion, async ruta => { await Task.Delay(1_500); await ruta.FallbackAsync(); });

        // Dos veces casi juntas y una más mientras el servidor contesta.
        if (como == "clic") await Dialogo.Locator(BotonDeConfirmar).DblClickAsync();
        else await DosVecesAsync(como);
        await Task.Delay(500);
        if (como != "clic") await Pagina.Keyboard.PressAsync(como);
        await RegistradoAsync();
        Salida.WriteLine(string.Join("\n", _mandado.Todas.Select(e => $"{e.Metodo} {e.Ruta} {e.Clave}")));
        _mandado.De("POST", Confirmacion).Should().ContainSingle("mientras procesa el pago no se manda otra vez");
        SinErrores();
    }

    [Fact]
    public async Task La_respuesta_se_pierde_y_se_reintenta()
    {
        await AbrirLaCajaAsync();
        await ListaParaConfirmarAsync();
        _caja.Confirmaciones.Enqueue(ruta => ruta.AbortAsync());
        await TeclaAsync("F10");
        await Expect(Dialogo.Locator(BotonDeConfirmar)).ToBeEnabledAsync();
        await ListaAsync();
        await TeclaAsync("F10");
        await RegistradoAsync();
        _mandado.De("POST", Confirmacion).Should().HaveCount(2);
        UnaClavePorCobro("el reintento lleva la misma clave: el servidor no lo cobra dos veces");
    }

    /// <summary>Dos Enter casi juntos en el valor del abono y en el medio: ninguno confirma el recibo (arreglo del 2026-12-19, después de T455).</summary>
    [Theory]
    [InlineData("valor", 15)]
    [InlineData("valor", 60)]
    [InlineData("valor", 150)]
    [InlineData("medio", 15)]
    [InlineData("medio", 60)]
    [InlineData("medio", 150)]
    public async Task Dos_Enter_casi_juntos(string donde, int separacionMs)
    {
        await AbrirLaCajaAsync();
        await ConLaPersonaAsync();
        await AgregarAsync(CajaFingida.AlDia);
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
        var cobros = _mandado.De("POST", Confirmacion).Count;
        var pagos = await Dialogo.Locator(".cobro-resumen").CountAsync() == 0 ? "cobro cerrado" : $"{await PagosRegistrados.CountAsync()} pago(s)";
        Salida.WriteLine($"Dos Enter en el {donde}, a {separacionMs} ms: {cobros} cobro(s), {pagos}; el cursor, en «{await Teclado.FocoAsync(Pagina)}».");
        // 036 (arreglo del 2026-12-19): el Enter pegado al que llevó el cursor a «Confirmar el recibo» no lo confirma (data-sin-rebote).
        cobros.Should().Be(0, "el Enter pegado al anterior no confirma el recibo");
        if (donde == "medio") await Expect(PagosRegistrados).ToHaveCountAsync(1);
        if (!ConElKit) return;
        await Expect(PagosRegistrados).ToHaveCountAsync(donde == "medio" ? 1 : 0);
    }

    [Fact]
    public async Task Sin_caja_abierta_o_con_la_de_ayer()
    {
        var deAyer = false;
        await AbrirLaCajaAsync(seCobra: false, antes: () => Pagina.RouteAsync(MiSesion, async ruta =>
        {
            if (!deAyer)
            {
                await CajaFingida.Rechazo(404, "Receipts.Session.NotFound", "No hay una sesión abierta.")(ruta);
                return;
            }
            var respuesta = await ruta.FetchAsync();
            var sesion = JsonNode.Parse(await respuesta.TextAsync())!;
            sesion["businessDate"] = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");
            await CajaFingida.ContestarAsync(ruta, sesion);
        }));
        await Expect(Pagina.Locator(".pos-contenido")).ToContainTextAsync("No tiene una sesión de caja abierta.");
        await Expect(ConElKit ? Pagina.Locator(".pos-contenido button") : Pagina.Locator(".pos-contenido a[href='/recaudo/sesiones']")).ToHaveTextAsync("Abrir la caja");
        await TeclaAsync("F10");
        await Expect(Ventanas).ToHaveCountAsync(0);

        deAyer = true;
        await IrAsync("/recaudo/caja");
        await CursorEnAsync(Buscador, "con la caja de ayer");
        await Expect(Pagina.Locator(".pos-contenido .aviso a[href*='/recaudo/sesiones']").First).ToBeVisibleAsync();
        SinErrores();
    }

    [Fact]
    public async Task Buscar_por_numero_codeudor_cancelar_y_columnas()
    {
        await AbrirLaCajaAsync();

        // El número de un crédito también sirve; con «También como codeudor» salen los de otro.
        await DigitarAsync("000101", "número del crédito");
        await Pagina.Locator("[role=option]", new() { HasText = "Crédito o cuenta N.º" }).ClickAsync();
        await Expect(Persona.Locator(".caja-quien")).ToContainTextAsync(CajaFingida.NombreDeLaPersona);
        await Expect(EnLaLista(CajaFingida.DeOtro)).ToHaveCountAsync(0);
        await PonerAsync(Casilla(Persona, "También como codeudor"));
        await Expect(EnLaLista(CajaFingida.DeOtro)).ToContainTextAsync("(codeudor)");
        await ListaAsync();

        // Las tres columnas se recuerdan en el equipo.
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Columnas" }).ClickAsync();
        await Expect(Pagina.Locator(".caja-recaudo.caja-columnas")).ToBeVisibleAsync();
        await AgregarAsync(CajaFingida.AlDia);
        await CapturaAsync(Foto("columnas"), Pagina.Locator(".pos-contexto"));

        // Ctrl+Alt+X pregunta; «No» y Esc la dejan como estaba y «Sí, cancelar» abandona la operación en el servidor.
        await TeclaAsync("Control+Alt+X");
        var cancelar = await DialogoAbiertoAsync("Ctrl+Alt+X");
        await cancelar.GetByRole(AriaRole.Button, new() { Name = "No", Exact = true }).ClickAsync();
        await Expect(Ventanas).ToHaveCountAsync(0);
        await Expect(Items).ToHaveCountAsync(1);
        await TeclaAsync("Control+Alt+X");
        cancelar = await DialogoAbiertoAsync("Ctrl+Alt+X");
        await cancelar.GetByRole(AriaRole.Button, new() { Name = "Sí, cancelar" }).ClickAsync();
        await Expect(Items).ToHaveCountAsync(0);
        await Expect(QuePaga).ToContainTextAsync("Primero elija a la persona.");
        await CursorEnAsync(Buscador, "la operación cancelada");
        _mandado.De("POST", Abandono).Should().ContainSingle();

        // Cambiar de persona con algo sin confirmar también abandona la operación.
        await ConLaPersonaAsync();
        await AgregarAsync(CajaFingida.AlDia);
        await TeclaAsync("F2");
        await CursorEnAsync(Buscador, "F2");
        await DigitarAsync("000102", "otro número");
        await Pagina.Locator("[role=option]", new() { HasText = "Crédito o cuenta N.º" }).ClickAsync();
        await Expect(Items).ToHaveCountAsync(0);
        await ListaAsync();
        _mandado.De("POST", Abandono).Should().HaveCount(2);
        Guardar("caja-cancelar");

        // Otra ventana con la sesión puesta abre la misma caja, con las columnas que se eligieron y sin la operación de ésta.
        await IrAsync("/recaudo/sesiones");
        var otra = await Pagina.Context.RunAndWaitForPageAsync(() => Pagina.GetByLabel("Abrir esta pantalla en una ventana nueva").ClickAsync());
        await otra.WaitForURLAsync(u => u.Contains("/recaudo/sesiones", StringComparison.Ordinal));
        await Expect(otra.Locator(".erp-content")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await _caja.PonerAsync(otra);
        await otra.GotoAsync(new Uri(new Uri(Pagina.Url), "/recaudo/caja").ToString());
        await Expect(otra.Locator(Buscador)).ToBeFocusedAsync(new() { Timeout = 60_000 });
        await Expect(otra.Locator(".caja-recaudo.caja-columnas")).ToBeVisibleAsync();
        await Expect(otra.Locator(".item-de-caja")).ToHaveCountAsync(0);
        await otra.CloseAsync();
        SinErrores();
    }
}
