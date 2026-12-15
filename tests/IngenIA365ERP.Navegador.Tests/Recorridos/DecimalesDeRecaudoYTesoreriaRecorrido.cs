using System.Text;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Los 25 valores con decimales de Recaudo y Tesorería. Se comprueba la pantalla hasta la petición: las listas que piden un proceso
/// largo (un saldo a favor, un archivo de convenio, una línea del extracto) las pone el recorrido, y lo que se guarda no llega al
/// servidor. Así no mueve la caja que comparte con los demás recorridos.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class DecimalesDeRecaudoYTesoreriaRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDeDecimales(producto, salida, "decimales-recaudo")
{
    private static readonly Guid Cuenta = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Otro = new("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task Configuracion_convenios_y_consignaciones()
    {
        var coop = await PrepararAsync();

        await IrAsync("/recaudo/configuracion/cajas");
        await FilaAsync("CJ", "button:has-text('Editar')");
        await DialogoAbiertoAsync("Editar la caja");
        await Task.Delay(300);
        await ComprobarAsync("Cajas, base", CampoExacto("Base"), 2);
        await ComprobarAsync("Cajas, tope de aviso", Campo("Tope de aviso"), 2);
        await ComprobarAsync("Cajas, tope de bloqueo", Campo("Tope de bloqueo"), 2);
        await NoGuardaSinEntenderAsync(Campo("Tope de bloqueo"), "50.000", () => BotonAsync(Dialogo, "Guardar"), "/api/receipts/cash-boxes/");
        await EnviaAsync("Guardar", "/api/receipts/cash-boxes/", ("baseAmount", 1.5m), ("cashWarnCap", 1.5m), ("cashBlockCap", 1.5m));

        await IrAsync("/recaudo/configuracion/conceptos");
        await FilaAsync("EGRX", "button:has-text('Editar')");
        await DialogoAbiertoAsync("Editar el concepto");
        await Task.Delay(300);
        await ComprobarAsync("Conceptos, IVA", Campo("IVA incluido en el valor"), 2, maximo: true);
        await ComprobarAsync("Conceptos, valor sugerido", Campo("Valor sugerido"), 2);
        await ComprobarAsync("Conceptos, valor máximo", Campo("Valor máximo"), 2);
        await NoGuardaSinEntenderAsync(Campo("IVA incluido en el valor"), "101", () => BotonAsync(Dialogo, "Guardar"), "/api/receipts/misc-concepts");
        await EnviaAsync("Guardar", "/api/receipts/misc-concepts/", ("vatRate", 0.015m), ("suggestedAmount", 1.5m), ("maxAmount", 1.5m));

        await IrAsync("/recaudo/configuracion/conceptos");
        await FilaAsync("INGX", "button:has-text('Descuentos')");
        await DialogoAbiertoAsync("Descuentos del concepto");
        await Expect(Dialogo).ToContainTextAsync("Nueva opción o nueva tarifa");
        await Task.Delay(300);
        await LaOpcionAsync("OP1");
        var porcentaje = Campo("Porcentaje (%)");
        await EscribirAsync(porcentaje, "7");
        foreach (var (escrito, queda, motivo) in new[] { ("1.5", "1,50", null), ("1500", "1500", "El valor máximo es 99,99."), ("1,5", "1,50", null), ("50.000", "50.000", "si son miles, escriba 50000"), ("1.5", "1,50", (string?)null) })
        {
            await EscribirAsync(porcentaje, escrito);
            await Expect(porcentaje).ToHaveValueAsync(queda);
            await MotivoAsync(porcentaje, motivo);
        }
        await EnviaAsync("Agregar", "/discount-options", ("fraction", 0.015m));
        // Al agregarla, el formulario queda vacío para la opción siguiente.
        await LaOpcionAsync("OP2");
        await Dialogo.Locator("select:has(option:text-is('Un valor fijo'))").SelectOptionAsync("1");
        await ComprobarAsync("Descuentos, valor fijo", Campo("Valor fijo"), 2);
        await EnviaAsync("Agregar", "/discount-options", ("amount", 1.5m));

        async Task LaOpcionAsync(string codigo)
        {
            await Dialogo.Locator("input[maxlength='10']").FillAsync(codigo);
            await TeclaAsync("Tab");
            await Dialogo.Locator("input[maxlength='80']").FillAsync("Opción del recorrido");
            await TeclaAsync("Tab");
        }

        await IrAsync("/recaudo/convenios");
        await FilaAsync("CONVX", "button:has-text('Editar')");
        var fraccion = Campo(Contenido, "Comisión como fracción");
        await ComprobarAsync("Convenios, comisión por pago", Campo(Contenido, "Comisión por pago"), 2);
        await EscribirAsync(fraccion, "1.5");
        await MotivoAsync(fraccion, "El valor máximo es 1.");
        await EscribirAsync(fraccion, "50.000");
        await MotivoAsync(fraccion, "El valor máximo es 1.");
        await NoGuardaSinEntenderAsync(fraccion, "1500", () => BotonAsync(Contenido, "Guardar"), "/api/receipts/collection-agreements");
        await EscribirAsync(fraccion, "0,25");
        await Expect(fraccion).ToHaveValueAsync("0,2500");
        await EscribirAsync(fraccion, "0.015");
        await Expect(fraccion).ToHaveValueAsync("0,0150");
        await EnviaAsync(() => BotonAsync(Contenido, "Guardar"), "/api/receipts/collection-agreements", ("commissionPerPayment", 1.5m), ("commissionRate", 0.015m));

        await IrAsync("/recaudo/consignaciones-reportadas");
        await ElegirPersonaAsync(Contenido, coop.DocumentoDelAsociado);
        await Contenido.Locator("label.campo", new() { HasText = "Crédito o cuenta" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await Contenido.Locator("label.campo", new() { HasText = "Cuenta bancaria" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await BotonDeSoporteAsync();
        var valor = CampoExacto(Contenido, "Valor");
        await ComprobarAsync("Consignaciones reportadas, valor", valor, 2);
        await NoGuardaSinEntenderAsync(valor, "50.000", () => BotonAsync(Contenido, "Registrar"), "/reported-deposits");
        await EnviaAsync(() => BotonAsync(Contenido, "Registrar"), "/reported-deposits", ("amount", 1.5m));

        SinErrores();
    }

    [Fact]
    public async Task Egresos_saldos_archivos_y_tesoreria()
    {
        var coop = await PrepararAsync();

        await IrAsync("/recaudo/egresos");
        var consignacion = Contenido.Locator("section.info-card", new() { HasText = "Consignación al banco" });
        await consignacion.Locator("label.campo", new() { HasText = "Cuenta del banco" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Egresos, valor a consignar", Campo(consignacion, "Valor a consignar"), 2);
        await NoGuardaSinEntenderAsync(Campo(consignacion, "Valor a consignar"), "50.000", () => BotonAsync(consignacion, "Consignar"), "/bank-deposits");
        await EnviaAsync(() => BotonAsync(consignacion, "Consignar"), "/bank-deposits", ("amount", 1.5m));

        await IrAsync("/recaudo/egresos");
        var egreso = Contenido.Locator("section.info-card", new() { HasText = "Nuevo egreso" });
        await egreso.Locator("select").First.SelectOptionAsync("3");
        await ElegirPersonaAsync(egreso, coop.DocumentoDelAsociado);
        await egreso.Locator("label.campo", new() { HasText = "Saldo a favor" }).Locator("select").Last.SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Egresos, valor", CampoExacto(egreso, "Valor"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto(egreso, "Valor"), "50.000", () => BotonAsync(egreso, "Entregar"), "/cash-disbursements");
        await EnviaAsync(() => BotonAsync(egreso, "Entregar"), "/cash-disbursements", ("amount", 1.5m));

        await IrAsync("/recaudo/saldos-a-favor");
        await FilaAsync("SF-1", "button:has-text('Devolver por orden de pago')");
        var devolver = Contenido.Locator("section.info-card", new() { HasText = "el saldo de SF-1" });
        await Expect(CampoExacto(devolver, "Valor")).ToHaveValueAsync("2000");
        await ComprobarAsync("Saldos a favor, valor", CampoExacto(devolver, "Valor"), 2);
        await EscribirAsync(CampoExacto(devolver, "Valor"), "2001");
        await MotivoAsync(CampoExacto(devolver, "Valor"), "El valor máximo es 2000.");
        await NoGuardaSinEntenderAsync(CampoExacto(devolver, "Valor"), "50.000", () => BotonAsync(devolver, "Enviar la orden"), "/refund-by-order");
        await EnviaAsync(() => BotonAsync(devolver, "Enviar la orden"), "/refund-by-order", ("amount", 1.5m));

        var deCartera = Contenido.Locator("section.info-card", new() { HasText = "Devolver un saldo a favor de Cartera" });
        await ElegirPersonaAsync(deCartera, coop.DocumentoDelAsociado);
        await deCartera.Locator("label.campo", new() { HasText = "Crédito con saldo a favor" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await deCartera.Locator("label.campo", new() { HasText = "Oficina" }).Locator("select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await Expect(CampoExacto(deCartera, "Valor")).ToHaveValueAsync("3000");
        await ComprobarAsync("Saldos a favor de Cartera, valor", CampoExacto(deCartera, "Valor"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto(deCartera, "Valor"), "50.000", () => deCartera.Locator("button", new() { HasText = "Pasar a saldo a favor" }).ClickAsync(),
            "/to-payer-balance");
        await EnviaAsync(() => BotonAsync(deCartera, "Devolver por orden de pago"), "/lending-credit-balances/refund-by-order", ("amount", 1.5m));

        await IrAsync("/recaudo/archivos-de-convenio");
        await Contenido.Locator(".page-header select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await Contenido.Locator("input[type='file']").SetInputFilesAsync(new FilePayload { Name = "pagos.csv", MimeType = "text/csv", Buffer = Encoding.UTF8.GetBytes("a;b\n") });
        var total = Campo(Contenido, "Total que informó el aliado");
        await ComprobarAsync("Archivos de convenio, total informado", total, 2);
        await NoGuardaSinEntenderAsync(total, "50.000", () => BotonAsync(Contenido, "Revisar"), "/files");
        var cargue = await Pagina.RunAndWaitForRequestAsync(() => BotonAsync(Contenido, "Revisar"), r => r.Method == "POST" && r.Url.EndsWith("/files", StringComparison.Ordinal));
        Encoding.UTF8.GetString(cargue.PostDataBuffer ?? []).Should().MatchRegex(@"name=""?declaredTotal""?[^\r\n]*\r\n(?:[^\r\n]+\r\n)*\r\n1\.5\r\n", "el total sale con punto decimal");
        await ListaAsync();
        await FilaAsync("ARCX", "button:has-text('Conciliar')");
        var conciliar = Contenido.Locator("section.info-card", new() { HasText = "Conciliar el archivo ARCX" });
        await conciliar.Locator("select").First.SelectOptionAsync(new SelectOptionValue { Index = 1 });
        foreach (var rotulo in new[] { "Comisión", "IVA de la comisión", "Retención en la fuente", "Retención de IVA", "Retención de ICA" })
            await ComprobarAsync($"Conciliar el archivo, {rotulo}", CampoExacto(conciliar, rotulo), 2);
        await NoGuardaSinEntenderAsync(CampoExacto(conciliar, "Comisión"), "50.000", () => BotonAsync(conciliar, "Conciliar"), "/reconciliations");
        await EnviaAsync(() => BotonAsync(conciliar, "Conciliar"), "/reconciliations", ("commission", 1.5m), ("vat", 1.5m), ("amount", 1.5m));

        await IrAsync("/tesoreria/flujo-de-caja");
        var proyeccion = Contenido.Locator("section.info-card", new() { HasText = "Digitar lo proyectado" });
        await proyeccion.Locator("select").First.SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Flujo de caja, valor", CampoExacto(proyeccion, "Valor"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto(proyeccion, "Valor"), "50.000", () => BotonAsync(proyeccion, "Guardar"), "/cash-flow-projections/entries");
        await EnviaAsync(() => BotonAsync(proyeccion, "Guardar"), "/cash-flow-projections/entries", ("amount", 1.5m));

        await IrAsync("/tesoreria/notas-bancarias");
        await Contenido.Locator(".page-header select").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await FilaAsync("Comisión del banco", "button:has-text('Registrar nota')");
        var nota = Contenido.Locator("section.info-card", new() { HasText = "Nota de " });
        await ComprobarAsync("Notas bancarias, IVA", Campo(nota, "IVA de la comisión"), 2);
        await NoGuardaSinEntenderAsync(Campo(nota, "IVA de la comisión"), "50.000", () => BotonAsync(nota, "Registrar"), "/bank-notes");
        await nota.Locator("select").First.SelectOptionAsync("3");
        await ComprobarAsync("Notas bancarias, retención", Campo(nota, "Retención practicada"), 2);
        await nota.Locator("select").First.SelectOptionAsync("2");
        await EnviaAsync(() => BotonAsync(nota, "Registrar"), "/bank-notes", ("vatAmount", 1.5m), ("baseAmount", 998.5m));

        await IrAsync("/tesoreria/remesas");
        await BotonAsync(Contenido, "Del banco a la bóveda");
        var remesa = Contenido.Locator("section.info-card", new() { HasText = "Remesa del banco a la bóveda" });
        await remesa.Locator("select").Nth(0).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await remesa.Locator("select").Nth(1).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await ComprobarAsync("Remesas, valor", CampoExacto(remesa, "Valor"), 2);
        await NoGuardaSinEntenderAsync(CampoExacto(remesa, "Valor"), "50.000", () => BotonAsync(remesa, "Registrar"), "/bank-to-vault");
        await EnviaAsync(() => BotonAsync(remesa, "Registrar"), "/bank-to-vault", ("amount", 1.5m));

        SinErrores();
    }

    // ------------------------------------------------------------------------------------------ ayudantes --

    private async Task BotonDeSoporteAsync()
    {
        // La lista de soportes se consulta al subir uno: se elige el archivo y la lista puesta por el recorrido lo trae disponible.
        await Contenido.Locator("input[type='file']").First.SetInputFilesAsync(new FilePayload { Name = "soporte.pdf", MimeType = "application/pdf", Buffer = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF") });
        await Expect(Contenido.Locator("option", new() { HasText = "soporte.pdf" })).ToHaveCountAsync(1, new() { Timeout = 20_000 });
        await Contenido.Locator("select:has(option:has-text('soporte.pdf'))").SelectOptionAsync(new SelectOptionValue { Index = 1 });
    }

    private async Task ElegirPersonaAsync(ILocator donde, string documento)
    {
        await donde.Locator("input[id^='buscador-persona']").First.FocusAsync();
        await DigitarAsync(documento, "el documento");
        await Expect(Pagina.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await Expect(donde.Locator(".persona-chip").First).ToBeVisibleAsync();
        await ListaAsync();
    }

    private async Task<PilotoDeCartera> PrepararAsync()
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        await EntrarAsync(coop.Administrador);

        // Lo que se guarda no llega al servidor: el recorrido comprueba la petición y responde él.
        await NoGuardarAsync("receipts|treasury", ruta => ruta.EndsWith("/bank-deposits", StringComparison.Ordinal) ? "null" : """{"movements":[],"options":[],"review":[],"illegible":[]}""");

        await PonerAsync("/api/treasury/bank-accounts", new[] { new { publicId = Cuenta, code = "BCO1", name = "Cuenta de prueba", bankName = "Banco", accountNumber = "***01", status = 1 } });
        await PonerAsync("/api/receipts/vaults", new[] { new { publicId = Otro, branchPublicId = Otro, branchName = "Principal", status = 1, custodians = Array.Empty<object>() } });
        await PonerAsync("/api/receipts/misc-concepts", new object[]
        {
            new { publicId = Cuenta, code = "EGRX", name = "Egreso del recorrido", direction = 2, status = 1, thirdPartyMode = 1, vatRate = 0.19m, vatAccountCode = "240801" },
            new { publicId = Otro, code = "INGX", name = "Ingreso del recorrido", direction = 1, status = 1, thirdPartyMode = 1 },
        });
        await PonerAsync($"/api/receipts/misc-concepts/{Otro}/discount-options", new { miscConceptPublicId = Otro, code = "INGX", name = "Ingreso del recorrido", options = Array.Empty<object>() });
        await PonerAsync("/api/core/bank-file-formats", new[] { new { formatPublicId = Otro, publicId = Otro, code = "FMT", name = "Formato" } });
        await PonerAsync("/api/receipts/collection-agreements", new[]
        {
            new
            {
                publicId = Otro, code = "CONVX", name = "Convenio del recorrido", kind = 1, ownBankAccountPublicId = Cuenta, isActive = true, versions = Array.Empty<object>(),
                current = new { publicId = Otro, validFrom = "2026-01-01", referenceMode = 1, referenceLength = 0, checkDigit = 1, formatPublicId = Otro, formatCode = "FMT" },
            },
        });
        await PonerAsync("/api/receipts/collection-agreements/files", new[] { new { publicId = Otro, number = "ARCX", agreementPublicId = Otro, fileDate = "2026-12-01", totalApplied = 1000m, status = 1 } });
        await PonerAsync("/api/receipts/collection-agreements/reconciliations", Array.Empty<object>());
        await PonerAsync("/api/receipts/bank-items", new { items = new[] { new { publicId = Otro, movementDate = "2026-12-01", amount = 1000m, reference = "ABONO" } }, total = 1, page = 1, pageSize = 50 });
        await PonerAsync("/api/receipts/payer-credit-balances", new[]
        {
            new { publicId = Otro, personPublicId = coop.Caja.Persona, personName = "Persona del recorrido", personTaxId = "1", kind = 1, origin = 1, originDocumentNumber = "SF-1",
                  amount = 2000m, balance = 2000m, status = 1, openedOn = "2026-12-01", ageDays = 1, movements = Array.Empty<object>() },
        });
        await PonerAsync("/api/receipts/payables", new
        {
            obligations = new { obligations = new[] { new { obligationPublicId = Otro, number = "CR-1", creditLineName = "Consumo", creditBalance = 3000m } } },
            accounts = new { accounts = Array.Empty<object>() },
        });
        await PonerAsync("/api/receipts/cash-disbursements/bank-deposits/options", new
        {
            allowed = true, expectedCash = 500000m, cashierPersonPublicId = coop.Caja.Persona, cashierPersonName = "Cajero",
            accounts = new[] { new { publicId = Cuenta, code = "BCO1", bankName = "Banco", accountType = "Savings", accountNumberMasked = "***01" } },
        });
        await PonerAsync("/api/treasury/cash-flow-projections/categories", new[] { new { publicId = Otro, code = "ING", name = "Ingresos", direction = 1, source = 1, sortOrder = 1, isActive = true } });
        await PonerAsync("/api/treasury/bank-notes", Array.Empty<object>());
        await PonerAsync("/api/treasury/bank-notes/suggestions", new[] { new { statementLinePublicId = Otro, movementDate = "2026-12-01", direction = 2, amount = 1000m, description = "Comisión del banco", suggestedKind = 2 } });
        await PonerAsync("/api/attachments/by-owner", new[] { new { publicId = Otro, fileName = "soporte.pdf", status = 2, disponible = true } });
        return coop;
    }
}
