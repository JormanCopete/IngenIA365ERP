using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 10 — Caja de Recaudo (<c>/recaudo/caja</c>): buscar al asociado, agregar una cuota, cobrarla en efectivo con vueltas
/// y emitir el recibo, todo con el teclado. El asociado del piloto tiene dos créditos recién desembolsados: nada es exigible
/// todavía (F4 lo dice) y se paga la cuota que la caja propone.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public class CajaDeRecaudoRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "caja-de-recaudo")
{
    /// <summary>Si se recorre la versión con el kit (T456), detrás del interruptor «caja-de-recaudo».</summary>
    protected virtual bool ConElKit => false;

    private string Foto(string nombreDeLaFoto) => ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;

    private const string Buscador = "input[id^='buscador-persona']";

    [Fact]
    public async Task Cobrar_una_cuota_en_efectivo_con_el_teclado()
    {
        var coop = ConElKit ? await PilotoDeCartera.DeLaCajaConElKitAsync(Producto) : await PilotoDeCartera.DeLaCajaAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, ConElKit ? "[\"caja-de-recaudo\"]" : "[]");
        await EntrarAsync(coop.Administrador);
        var tiempos = Cronometro = new Tiempos(ConElKit ? "caja-de-recaudo-kit" : "caja-de-recaudo");
        await IrAsync("/recaudo/caja");

        var contexto = Pagina.Locator(".pos-contexto");
        var persona = Pagina.Locator(".caja-zona-persona");
        var quePaga = Pagina.Locator(".caja-zona-que-paga");
        var medios = Pagina.Locator(".caja-zona-medios");
        var pagables = Pagina.Locator("#lista-pagable [role=option]");

        // ---- La caja vacía: el cursor nace en el buscador ----
        await Expect(contexto).ToContainTextAsync("Abierta");
        await CursorEnAsync(Buscador, "al abrir la caja");
        await CapturaAsync(Foto("caja-vacia"), contexto);

        // ---- Documento completo + Enter elige al asociado y el cursor pasa a lo que puede pagar ----
        await DigitarAsync(coop.DocumentoDelAsociado, "documento del asociado");
        await Expect(Pagina.Locator(".lista-de-busqueda:not(#lista-pagable) [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await Expect(persona.Locator(".persona-chip")).ToContainTextAsync(coop.DocumentoDelAsociado);
        await Expect(pagables).ToHaveCountAsync(2);
        await CursorEnAsync("#lista-pagable", "Enter en el buscador");

        // F4 agrega lo exigible; a un crédito recién desembolsado no se le debe nada todavía y la caja lo dice.
        await TeclaAsync("F4");
        await AvisoAsync("La persona no tiene nada exigible.");
        await Expect(quePaga.Locator(".item-de-caja")).ToHaveCountAsync(0);

        // ↑ ↓ recorren lo que puede pagar; Enter agrega lo elegido con el valor que la caja propone.
        await Expect(pagables.Nth(0)).ToHaveAttributeAsync("aria-selected", "true");
        await TeclaAsync("ArrowDown");
        await Expect(pagables.Nth(1)).ToHaveAttributeAsync("aria-selected", "true");
        await TeclaAsync("ArrowUp");
        await Expect(pagables.Nth(0)).ToHaveAttributeAsync("aria-selected", "true");
        await TeclaAsync("Enter");
        await Expect(quePaga.Locator(".item-de-caja")).ToHaveCountAsync(1);
        await Expect(quePaga.Locator(".item-de-caja").First).ToContainTextAsync("Crédito CR-");
        await Expect(quePaga).ToContainTextAsync("Total a pagar · 1 ítem(s)");
        await Expect(quePaga).ToContainTextAsync("Queda: para cancelar");
        await Expect(medios).ToContainTextAsync("Todo listo para cobrar.");
        await ListaAsync();
        // El documento del asociado depende de cuántas personas sembraron antes otros recorridos: se tapa donde sale.
        await CapturaAsync(Foto("con-items"), contexto, persona.Locator(".persona-chip"), persona.Locator(".caja-quien"));

        // ---- F10 abre los medios de pago con el cursor en el valor del abono ----
        await TeclaAsync("F10");
        var cobro = await DialogoAbiertoAsync("F10 (cobrar)");
        await Expect(cobro.Locator(".e-dlg-header")).ToContainTextAsync("Medios de pago");
        await CursorEnAsync("input[id^='valor-del-abono']", "F10");
        var aPagar = (await cobro.Locator(".cobro-a-pagar strong").InnerTextAsync()).Trim();
        aPagar.Should().MatchRegex(@"^\d{2}\.\d{3}$", "la cuota de un crédito de dos millones a 36 meses");
        await Expect(cobro.Locator(".cobro-falta strong")).ToHaveTextAsync(aPagar);
        await CapturaDeAsync(cobro, Foto("medios"));

        // Recibe 80.000 en efectivo: Enter pasa a los medios y otro Enter registra el que está marcado (el efectivo).
        await DigitarValorAsync("80000", "lo que entrega en efectivo");
        await TeclaAsync("Enter");
        await CursorEnAsync("[id^='barra-de-medios']", "Enter en el valor del abono");
        await Expect(cobro.Locator(ConElKit ? "[data-medio=marcado]" : ".boton-de-medio.marcado")).ToHaveTextAsync("EFCJ");
        if (ConElKit) await Task.Delay(300); // el Enter pegado al que movió el cursor no cuenta (data-sin-rebote)
        await TeclaAsync("Enter");
        await Expect(cobro.Locator(ConElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr")).ToHaveCountAsync(1);
        await Expect(cobro.Locator(".cobro-resumen")).ToContainTextAsync("Vueltas");
        await CursorEnAsync("#caja-confirmar", "Enter en el medio");
        await CapturaDeAsync(cobro, Foto("medios-con-pago"));

        // ---- F10 confirma el recibo ----
        await TeclaAsync("F10");
        await AvisoAsync("Pago registrado: recibo");
        var registrado = Pagina.Locator(ConElKit ? ".kit-dialogo.e-popup-open:has(#pago-registrado-nueva)" : ".e-dialog.e-popup-open.dialogo-pago-registrado");
        await registrado.WaitForAsync();
        await Expect(registrado).ToContainTextAsync("El pago quedó registrado");
        await Expect(registrado).ToContainTextAsync(new System.Text.RegularExpressions.Regex(@"Recibido\s*80\.000"));
        await Expect(medios.Locator(".caja-recibo-confirmado")).ToContainTextAsync("Pago registrado · recibo");
        await Expect(medios.Locator(".caja-aplicaciones").First).ToContainTextAsync("comprobante PAG-");
        // El diálogo pone el foco en su «Nueva operación (Enter)» al terminar de abrirse; antes, el cursor pasaba un momento por el
        // botón de la caja y la captura salía con uno o con otro según cuánto tardara (036, carrera de foco).
        await CursorEnAsync("#pago-registrado-nueva", "F10 (confirmar)");
        // El aviso de F4 («nada exigible») sigue a la vista si la corrida va rápida (después de la otra versión): la captura espera a que se vaya.
        await Expect(Pagina.Locator(".e-toast", new() { HasText = "no tiene nada exigible" })).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await CapturaAsync(Foto("recibo"), contexto);

        // ---- Enter empieza la operación siguiente con el cursor en el buscador; F2 también lleva a él ----
        if (ConElKit) await Task.Delay(300); // el Enter pegado al que trajo el cursor no cuenta (data-sin-rebote)
        await TeclaAsync("Enter");
        await Expect(quePaga).ToContainTextAsync("Primero elija a la persona.");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        // 036: al empezar otra operación el cursor queda en el buscador de la persona (antes se perdía y había que pulsar F2).
        await CursorEnAsync(Buscador, "Enter en «Nueva operación»");
        await TeclaAsync("F2");
        await CursorEnAsync(Buscador, "F2 en la operación nueva");

        tiempos.Guardar(Salida);
        SinErrores();
    }
}
