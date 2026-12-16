using System.Text.RegularExpressions;
using FluentAssertions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Mientras un campo de valor tenga escrito algo que no se entiende («50.000» en pesos), la pantalla no cobra, no guarda ni reparte
/// (2026-12-15). Antes seguía con el valor que el campo tenía: la Caja de Recaudo cobraba la cuota completa a quien entregaba 50.000 y el
/// arqueo cerraba con lo contado antes. Cada caso intenta seguir con las teclas y con el ratón, comprueba que no salió ninguna petición de
/// cobro ni de cierre, y después corrige y cobra lo que de veras se escribió.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ValorSinEntenderRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "valor-sin-entender")
{
    private const string Abono = "input[id^='valor-del-abono']";
    private const string EnPesos = "El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.";
    private const string ConCentavos = "El punto es el decimal y aquí caben 2: si son miles, escriba 50000.";

    private readonly List<string> _cobros = [];

    private ILocator Cobro => Pagina.Locator(".e-dialog.e-popup-open.dialogo-de-cobro");
    private ILocator Pagos => Cobro.Locator("table.tabla-de-pagos tbody tr");

    [Fact]
    public async Task Caja_de_Recaudo()
    {
        var coop = await PilotoDeCartera.DelValorAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/recaudo/caja");
        Escuchar();

        var quePaga = Pagina.Locator(".caja-zona-que-paga");
        var entrega = quePaga.Locator(".caja-reparto input.campo-valor");
        var producto = quePaga.Locator(".item-de-caja input.campo-valor");
        // La pantalla pone el cursor en el buscador al terminar de abrir: lo digitado antes se pierde.
        await CursorEnAsync("input[id^='buscador-persona']", "al abrir la caja");
        await DigitarAsync(coop.DocumentoDelAsociado, "documento del asociado");
        await Expect(Pagina.Locator(".lista-de-busqueda:not(#lista-pagable) [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await CursorEnAsync("#lista-pagable", "Enter en el buscador");
        await TeclaAsync("Enter");
        await Expect(producto).ToHaveCountAsync(1);
        await ListaAsync();
        var propuesto = await producto.InputValueAsync();

        // ---- «Valor que entrega»: con un valor anterior que sí servía, para que el botón esté encendido ----
        await EscribirAsync(entrega, "20000");
        await TeclaAsync("Tab");
        await EscribirAsync(entrega, "50.000");
        await IntentarAsync(entrega, EnPesos, "F6", "Enter", "F10", "F4", "F7");
        await IntentarConClicAsync(entrega, EnPesos, quePaga.GetByRole(AriaRole.Button, new() { Name = "Repartir (F6)" }));
        await IntentarConClicAsync(entrega, EnPesos, Pagina.GetByRole(AriaRole.Button, new() { Name = "Cobrar: medios de pago (F10)" }));
        await Expect(producto).ToHaveValueAsync(propuesto);
        // Corregido y sin salir del campo, F6 reparte lo que se acaba de escribir y no lo de antes.
        await EscribirAsync(entrega, "50000");
        await TeclaAsync("F6");
        await Expect(producto).ToHaveValueAsync("50000");
        await ListaAsync();

        // ---- El «Valor» del producto ----
        await EscribirAsync(producto, "60000");
        await TeclaAsync("Tab");
        await EscribirAsync(producto, "50.000");
        await IntentarAsync(producto, EnPesos, "F10", "Enter", "F6");
        await IntentarConClicAsync(producto, EnPesos, Pagina.GetByRole(AriaRole.Button, new() { Name = "Cobrar: medios de pago (F10)" }));
        await IntentarConClicAsync(producto, EnPesos, Pagina.Locator(".boton-atajo", new() { HasText = "cobrar" }));
        await Expect(Cobro).ToHaveCountAsync(0);
        await EscribirAsync(producto, "50000");
        await TeclaAsync("F10");
        await DialogoAbiertoAsync("F10 con el valor corregido");
        await Expect(Cobro.Locator(".cobro-a-pagar strong")).ToHaveTextAsync("50.000");

        // ---- «Valor del abono»: vacío quiere decir «lo que falta», así que seguir era cobrar completo ----
        await CursorEnAsync(Abono, "F10");
        await DigitarAsync("50.000", "valor del abono");
        await IntentarAsync(Cobro.Locator(Abono), ConCentavos, "Enter", "F10");
        await IntentarConClicAsync(Cobro.Locator(Abono), ConCentavos, Cobro.Locator(".boton-de-medio").First);
        await Expect(Pagos).ToHaveCountAsync(0);
        // Con el cursor en la barra de medios (se llega con Tab), Enter y la tecla de un medio tampoco registran nada.
        await TeclaAsync("Tab");
        await CursorEnAsync("[id^='barra-de-medios']", "Tab en el valor del abono");
        await IntentarAsync(Cobro.Locator(Abono), ConCentavos, "Enter");
        await TeclaAsync("Tab");
        await IntentarAsync(Cobro.Locator(Abono), ConCentavos, "e");
        await Expect(Pagos).ToHaveCountAsync(0);
        // Siempre se puede salir: Esc cierra el cobro sin cobrar.
        await CerrarConEscAsync("el cobro con un valor sin entender");
        _cobros.Should().BeEmpty("con un valor que no se entiende no sale ninguna petición de cobro");

        await TeclaAsync("F10");
        await DialogoAbiertoAsync("F10 otra vez");
        await CursorEnAsync(Abono, "F10");
        await EscribirAsync(Cobro.Locator(Abono), "80000");
        await TeclaAsync("Enter");
        await CursorEnAsync("[id^='barra-de-medios']", "Enter en el valor del abono");
        // Con dos Enter a 3 ms, el clic que da el SfDialog por el primero encuentra el medio ya registrado y cobra.
        await Task.Delay(300);
        await TeclaAsync("Enter");
        await Expect(Pagos).ToHaveCountAsync(1);

        // ---- El valor de un medio ya registrado ----
        var recibido = Pagos.First.Locator("input.campo-valor");
        await CursorEnAsync("#caja-confirmar", "Enter en el medio");
        await EscribirAsync(recibido, "50.000");
        await IntentarAsync(recibido, ConCentavos, "F10", "Enter", "Alt+6");
        await IntentarConClicAsync(recibido, ConCentavos, Cobro.Locator("#caja-confirmar"));
        _cobros.Should().BeEmpty("con un valor que no se entiende no sale ninguna petición de cobro");

        await EscribirAsync(recibido, "100000");
        await TeclaAsync("F10");
        var registrado = Pagina.Locator(".e-dialog.e-popup-open.dialogo-pago-registrado");
        await registrado.WaitForAsync();
        await Expect(registrado).ToContainTextAsync(new Regex(@"Total pagado\s*50\.000"));
        await Expect(registrado).ToContainTextAsync(new Regex(@"Recibido\s*100\.000"));
        await Expect(registrado).ToContainTextAsync(new Regex(@"Vueltas\s*50\.000"));
        _cobros.Should().ContainSingle(c => c.EndsWith("/confirm"));
        SinErrores();
    }

    [Fact]
    public async Task Punto_de_venta_y_Nueva_factura()
    {
        var coop = await PilotoComercial.DelValorAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/pos");
        Escuchar();
        await CursorEnAsync("#pos-lectura", "al abrir el punto de venta");
        await LectorAsync(coop.Ventas.Inv.P("P1").CodigoDeBarras);
        await Expect(Pagina.Locator("table.pos-lineas tbody tr")).ToHaveCountAsync(1);
        await TeclaAsync("F10");
        await DialogoAbiertoAsync("F10 (cobrar)");
        await ElAbonoNoCobraAsync("#pos-confirmar");
        await Expect(Cobro.Locator(".cobro-resumen")).ToContainTextAsync("Vueltas");
        await TeclaAsync("F10");
        await CursorEnAsync("#pos-nueva-venta", "F10 (cerrar la venta)");
        _cobros.Should().ContainSingle(c => c.EndsWith("/checkout"));
        _cobros.Clear();

        await IrAsync("/ventas/facturas/nueva");
        var contenido = Pagina.Locator(".erp-content");
        var precio = Pagina.Locator("#linea-0-precio");
        await CursorEnAsync("#factura-producto", "al llegar a la factura");
        await contenido.Locator("label", new() { HasText = "Bodega *" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Label = "PV1 · Punto de venta 1" });
        await ListaAsync();
        await TeclaAsync("F4");
        var buscar = await DialogoAbiertoAsync("F4 (cliente)");
        await DigitarAsync(coop.DocumentoDelCliente, "documento del cliente");
        await buscar.Locator("[role=option]").First.WaitForAsync();
        await TeclaAsync("Enter");
        await CursorEnAsync("#factura-producto", "al elegir el cliente");
        await DigitarAsync("P2", "código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-cantidad", "Enter con el código del producto");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-precio", "Enter en la cantidad");

        // ---- El precio: vacío usa el de la lista, así que con «7.500» se facturaba a otro precio ----
        const string delPrecio = "El punto es el decimal y aquí caben 2: si son miles, escriba 7500.";
        await DigitarAsync("7.500", "precio");
        await IntentarAsync(precio, delPrecio, "Enter", "F9", "F10");
        await IntentarConClicAsync(precio, delPrecio, contenido.GetByRole(AriaRole.Button, new() { Name = "Medios de pago (F10)" }));
        await Expect(Cobro).ToHaveCountAsync(0);
        await EscribirAsync(precio, "7500");
        await TeclaAsync("Enter");
        await CursorEnAsync("#linea-0-descuento", "Enter en el precio corregido");
        await Pagina.WaitForURLAsync(new Regex("documento="));
        await ListaAsync();

        await TeclaAsync("F10");
        await DialogoAbiertoAsync("F10 (medios de pago)");
        await ElAbonoNoCobraAsync("#factura-cobro-confirmar");
        await TeclaAsync("F10");
        await Pagina.Locator(".e-toast", new() { HasTextRegex = new Regex(@"Factura .+ confirmada\.") }).First.WaitForAsync();
        _cobros.Should().ContainSingle(c => c.EndsWith("/confirm"));
        SinErrores();
    }

    [Fact]
    public async Task Arqueo()
    {
        var coop = await PilotoDeCartera.DelValorAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/recaudo/sesiones");
        Escuchar();
        await Pagina.GetByRole(AriaRole.Link, new() { Name = "Arquear y cerrar" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/cierre$"));
        await ListaAsync();
        var efectivo = Pagina.Locator("section.caja-medio").First;
        await efectivo.Locator("label", new() { HasText = "Un solo valor" }).ClickAsync();
        var contado = efectivo.Locator("input.campo-valor").First;
        // Lo esperado depende de si el recorrido de la caja corrió antes.
        var esperado = Regex.Match(await efectivo.InnerTextAsync(), @"Esperado ([\d.]+)").Groups[1].Value.Replace(".", "");
        var siguiente = Pagina.GetByRole(AriaRole.Button, new() { Name = "Siguiente: revisar" });

        // Primero lo que cuadra y después, contando otra vez, menos: antes se cerraba con lo primero, «La caja cuadra».
        await EscribirAsync(contado, esperado);
        await TeclaAsync("Tab");
        await EscribirAsync(contado, "450.000");
        const string motivo = "El punto es el decimal y aquí caben 2: si son miles, escriba 450000.";
        await IntentarAsync(contado, motivo, "Enter");
        await IntentarConClicAsync(contado, motivo, siguiente);
        await Expect(Pagina.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("1. Cuente");

        await EscribirAsync(contado, "450000");
        await siguiente.ClickAsync();
        await Expect(Pagina.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("2. Revise y cierre");
        await Expect(Pagina.Locator(".caja-arqueo table.data-grid tbody tr").First).ToContainTextAsync(new Regex(@"450\.000\s*-\d{1,3}\.000"));
        _cobros.Should().BeEmpty("la caja sigue abierta: el recorrido no la cierra");
        SinErrores();
    }

    /// <summary>«50.000» en «Valor del abono» no registra el medio ni cobra; corregido, sí.</summary>
    private async Task ElAbonoNoCobraAsync(string confirmar)
    {
        await CursorEnAsync(Abono, "al abrir los medios de pago");
        await DigitarAsync("50.000", "lo que entrega");
        await IntentarAsync(Cobro.Locator(Abono), ConCentavos, "Enter", "F10");
        await IntentarConClicAsync(Cobro.Locator(Abono), ConCentavos, Cobro.Locator(".boton-de-medio").First);
        await Expect(Pagos).ToHaveCountAsync(0);
        _cobros.Should().BeEmpty("con un valor que no se entiende no sale ninguna petición de cobro");
        await EscribirAsync(Cobro.Locator(Abono), "50000");
        await TeclaAsync("Enter");
        await CursorEnAsync("[id^='barra-de-medios']", "Enter en el valor corregido");
        await TeclaAsync("Enter");
        await Expect(Pagos).ToHaveCountAsync(1);
        await Expect(Pagos.First.Locator("input.campo-valor")).ToHaveValueAsync("50000");
        await CursorEnAsync(confirmar, "Enter en el medio");
    }

    private async Task EscribirAsync(ILocator campo, string texto)
    {
        await campo.FocusAsync();
        // Al tomar el cursor el campo se selecciona un instante después (teclado.js): antes de eso se perdería la primera tecla.
        await Task.Delay(100);
        await TeclaAsync("Control+A");
        await DigitarAsync(texto, $"«{texto}»");
    }

    private async Task IntentarAsync(ILocator campo, string motivo, params string[] teclas)
    {
        foreach (var tecla in teclas)
        {
            await TeclaAsync(tecla);
            await NoSeHizoNadaAsync(campo, motivo, tecla);
            await SinCobrosAsync(tecla);
        }
    }

    private async Task IntentarConClicAsync(ILocator campo, string motivo, ILocator boton)
    {
        await boton.ClickAsync();
        var paso = $"clic en «{(await boton.InnerTextAsync()).Trim()}»";
        await NoSeHizoNadaAsync(campo, motivo, paso);
        await SinCobrosAsync(paso);
    }

    /// <summary>El SfDialog pulsa por su cuenta el botón principal un instante después de un Enter: se espera más que eso.</summary>
    private async Task SinCobrosAsync(string paso)
    {
        await Task.Delay(300);
        _cobros.Should().BeEmpty($"con un valor que no se entiende no sale ninguna petición de cobro ({paso})");
    }

    /// <summary>Anota toda petición que cobre, confirme o cierre.</summary>
    private void Escuchar() => Pagina.Request += (_, r) =>
    {
        var ruta = new Uri(r.Url).AbsolutePath;
        if (r.Method != "GET" && Regex.IsMatch(ruta, "/(means|confirm|checkout|count|close)$")) _cobros.Add(ruta);
    };
}
