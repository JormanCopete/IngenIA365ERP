using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// La solicitud de crédito, las dos zonas con lógica propia que los demás recorridos no abren: «Productos que recoge» al corregir (marcar, el modo, el
/// valor, la cuota causada, el detalle, volver a simular e imprimir) y «Garantías y pagaré» en el expediente (registrar, pasar de estado, adjuntar, los
/// documentos para firma, firmar y custodiar). Los productos, las garantías y los pagarés los contesta la prueba, comprobando lo que la pantalla manda.
/// Se grabó con la versión de hoy antes de hacer la del kit (T441).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class RecogidasYGarantiasRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDeSolicitud(producto, salida, "recogidas-y-garantias")
{
    private static readonly Guid Credito = Guid.NewGuid(), EnMora = Guid.NewGuid(), Aportes = Guid.NewGuid(), Factura = Guid.NewGuid();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Lo_que_recoge_se_marca_se_cambia_y_va_con_la_correccion(bool conElKit) => EnLaVersionAsync(conElKit, RecogerAsync);

    private async Task RecogerAsync(PilotoDeCartera coop)
    {
        await BorradorAsync(coop);
        Con(new
        {
            editableGroups = Todo,
            payoffs = new[]
            {
                new
                {
                    kind = 1, productPublicId = Credito, number = "CR-000901", mode = 1, projectedAmount = 800_000m, projectedDate = Hoy,
                    recordedAsOf = DateTime.UtcNow, projected = true, order = 1, installmentTreatment = 1, breakdown = new { principal = 800_000m },
                },
            },
            payoffSummary = new { total = 800_000m, netToDisburse = 1_200_000m, projectedDate = Hoy, recordedAsOf = DateTime.UtcNow },
        });
        var conFactura = true;
        var falla = false;
        await ResponderAsync("POST", "/payoffs/candidates", () => falla
            ? Rechazo(409, "Lending.Payoff.Busy", "El ciclo de Cartera está corriendo.")
            : (200, Productos(conFactura, Dato(Ultimo("/candidates").Cuerpo, "projectedDisbursementDate")!)));
        await IrAsync($"{Expediente}/corregir");
        var zona = Zona("Productos que recoge");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("800.000"));
        await Expect(Kpi("Neto a girar")).ToHaveTextAsync(Pesos("1.200.000"));
        await Expect(Kpi("Cuotas que se liberan")).ToHaveTextAsync(Pesos("120.000"));
        await Expect(Casilla("CR-000901")).ToBeCheckedAsync();
        await Expect(Casilla("CR-000902")).ToBeDisabledAsync();
        await Expect(Renglon(zona, "CR-000902")).ToContainTextAsync("En mora: requiere reestructuración");
        await Expect(Renglon(zona, "CR-000901")).ToContainTextAsync("cuota enviada");
        Cifra(Ultimo("/candidates").Cuerpo["newLoan"]!, "amount").Should().Be(2_000_000m);
        Dato(Ultimo("/candidates").Cuerpo, "excludeApplicationPublicId").Should().Be(Id.ToString());
        await FotoDeAsync(zona, "recoge", LoQueCambia);

        // ---- El detalle de cada clase de producto ----
        foreach (var numero in new[] { "CR-000901", "CR-000902", "AP-000903", "FV-000904" })
            await Boton(Renglon(zona, numero), "Detalle").ClickAsync();
        await Expect(zona).ToContainTextAsync("Se incluye la cuota en lo recogido.");
        await Expect(zona).ToContainTextAsync("El crédito tiene 45 días de mora.");
        await Expect(zona).ToContainTextAsync("Cuotas pendientes a la fecha");
        await Expect(zona).ToContainTextAsync("Con un recibo de Recaudo sin caja que nace del desembolso");
        await FotoDeAsync(zona, "recoge-detalles", LoQueCambia);

        // ---- La cuota causada se deja a su canal: cuesta menos recogerlo ----
        await ElegirPorNombreAsync(zona, "Cuota causada del crédito CR-000901", "2", "Dejarla a su canal");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("700.000"));
        await Expect(zona).ToContainTextAsync("La cuota queda para la pagaduría.");

        // ---- Parcial: arranca en todo, no pasa de ahí y no acepta cero ----
        await ElegirPorNombreAsync(zona, "Modo de recogida de CR-000901", "2", "Parcial");
        var parcial = zona.Locator("input[aria-label='Valor parcial del crédito CR-000901']");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("800.000"));
        await EscribirAsync(parcial, "900000");
        await AvisoAsync("El valor parcial pasa de lo que cuesta recoger el crédito CR-000901: se toma");
        await EscribirAsync(parcial, "300000");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("300.000"));
        await Expect(Kpi("Cuotas que se liberan")).ToHaveTextAsync(Pesos("0"));

        // ---- Una cuenta: por cuotas, o un abono por su valor ----
        await Casilla("AP-000903").CheckAsync();
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("360.000"));
        await ElegirPorNombreAsync(zona, "Modo de recogida de AP-000903", "4", "Abono");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("300.000"));
        await EscribirAsync(zona.Locator("input[aria-label='Valor del abono a la cuenta AP-000903']"), "50000");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("350.000"));

        // ---- Una factura; lo que deja el neto en cero se avisa ----
        await Casilla("FV-000904").CheckAsync();
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("2.050.000"));
        await Expect(zona.Locator(".aviso-alerta[role=alert]")).ToContainTextAsync("con estas recogidas la solicitud no se puede radicar");
        await FotoDeAsync(zona, "recoge-marcados", LoQueCambia);

        // ---- Imprimir manda lo marcado ----
        await ResponderAsync("POST", "/candidates/pdf", () => Rechazo(409, "Lending.Payoff.Busy", "El ciclo de Cartera está corriendo."));
        await Boton(zona, "Imprimir simulación").ClickAsync();
        await AvisoAsync("El ciclo de Cartera está corriendo.");
        var impreso = Ultimo("/candidates/pdf").Cuerpo["selected"]!.AsArray();
        impreso.Select(p => (Dato(p!, "kind"), Dato(p!, "mode"), Dato(p!, "amount"))).Should().Equal(("1", "2", "300000"), ("2", "4", "50000"), ("3", "1", null));

        // ---- Otra fecha: se avisa, se vuelve a simular y lo que ya no se puede recoger se desmarca ----
        await FechaAsync(Campo(zona, "Fecha proyectada de desembolso"), DateTime.Today.AddDays(3));
        await Expect(zona).ToContainTextAsync("Cambió la fecha proyectada: pulse «Simular»");
        falla = true;
        await Boton(zona, "Simular").ClickAsync();
        await Expect(zona.Locator(".aviso-error[role=alert]")).ToHaveTextAsync("El ciclo de Cartera está corriendo.");
        falla = conFactura = false;
        await Boton(zona, "Simular").ClickAsync();
        await AvisoAsync("Un producto marcado ya no se puede recoger con estas condiciones y se desmarcó.");
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("350.000"));
        await Expect(zona).Not.ToContainTextAsync("Cambió la fecha proyectada");
        Dato(Ultimo("/candidates").Cuerpo, "projectedDisbursementDate").Should().Be(DateTime.Today.AddDays(3).ToString("yyyy-MM-dd"));
        Ultimo("/candidates").Cuerpo["selected"].Should().BeNull("la consulta no manda lo marcado");
        await Casilla("AP-000903").UncheckAsync();
        await Expect(Kpi("Total recogido")).ToHaveTextAsync(Pesos("300.000"));

        // ---- Va con la corrección ----
        await ResponderAsync("PUT", $"/applications/{Id}", () => (200, Solicitud));
        await Boton(Contenido, "Guardar la corrección").ClickAsync();
        await Pagina.WaitForURLAsync(new Regex($"{Id}$"));
        var mandado = Ultimo($"/applications/{Id}").Cuerpo;
        mandado["payoffs"]!.AsArray().Should().HaveCount(1);
        Dato(mandado["payoffs"]![0]!, "productPublicId").Should().Be(Credito.ToString());
        Dato(mandado["payoffs"]![0]!, "mode").Should().Be("2");
        Cifra(mandado["payoffs"]![0]!, "amount").Should().Be(300_000m);
        Dato(mandado["payoffProjection"]!, "projectedDisbursementDate").Should().Be(DateTime.Today.AddDays(3).ToString("yyyy-MM-dd"));
        SinErrores();

        ILocator Casilla(string numero) => zona.GetByRole(AriaRole.Checkbox, new() { NameRegex = new Regex(numero + "$") });
        ILocator Kpi(string titulo) => zona.Locator(".kpi-card", new() { HasText = titulo }).Locator(".kpi-value").First;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Las_garantias_y_el_pagare_se_registran_y_se_firman(bool conElKit) => EnLaVersionAsync(conElKit, GarantiasAsync);

    private async Task GarantiasAsync(PilotoDeCartera coop)
    {
        await BorradorAsync(coop);
        Con(new
        {
            number = "SOL-000905", status = 3, editableGroups = Array.Empty<string>(),
            payoffs = new object[]
            {
                new
                {
                    kind = 1, productPublicId = Credito, number = "CR-000901", mode = 1, projectedAmount = 800_000m, projectedDate = Hoy, recordedAsOf = DateTime.UtcNow,
                    projected = true, order = 1, installmentTreatment = 2, interestMode = "Corrido", inOtherApplication = "SOL-000001",
                    currentInstallment = CuotaCausada(2), breakdown = new { principal = 780_000m, currentInterest = 20_000m },
                },
                new { kind = 2, productPublicId = Aportes, number = "AP-000903", mode = 4, requestedAmount = 50_000m, projected = false, order = 2, projectedDate = Hoy,
                    recordedAsOf = DateTime.UtcNow, breakdown = new { } },
            },
            payoffSummary = new { total = 850_000m, netToDisburse = 1_150_000m, projectedDate = Hoy, recordedAsOf = DateTime.UtcNow },
        });
        var garantias = new List<object> { Garantia("Pledge", "Motocicleta de prueba", 3_000_000m) };
        object? pagare = null;
        var juegos = new List<object>();
        var exige = Requisitos(listo: false, exige: ["pagaré firmado"], pendiente: "el pagaré no está firmado");
        await EnrutamientoAsync(() => Ruta(decide: false, nota: null));
        await RequisitosAsync(() => exige);
        await ResponderAsync("GET", "/collaterals", () => (200, Pagina1(garantias)));
        await ResponderAsync("GET", "/promissory-notes", () => (200, Pagina1(pagare is null ? [] : [pagare])));
        await ResponderAsync("GET", "/signature-documents", () => (200, new
        {
            canGenerate = true, promissoryNoteNumber = "SOL-000905", sets = juegos,
            applicable = new[] { new { code = "PAG", name = "Pagaré", kind = "PromissoryNote", version = 1, verified = false } },
            typedFields = new object[]
            {
                new { code = "CIUDAD", label = "Ciudad de firma", kind = "Text", isRequired = true, defaultValue = "Cali", helpText = "Donde firma el deudor" },
                new { code = "HONORARIOS", label = "Honorarios", kind = "Money", isRequired = false },
                new { code = "FIRMA", label = "Fecha de firma", kind = "Date", isRequired = false },
            },
        }));
        await IrAsync(Expediente);

        // ---- Lo que recoge, con su detalle ----
        var recoge = Zona("Lo que recoge");
        await Expect(recoge).ToContainTextAsync("Está en la solicitud SOL-000001, que también lo recoge.");
        await Expect(recoge).ToContainTextAsync("Se proyecta al radicar");
        await Boton(Renglon(recoge, "CR-000901"), "Detalle").ClickAsync();
        await Expect(recoge).ToContainTextAsync("Interés corrido");
        await FotoDeAsync(recoge, "lo-que-recoge", LoQueCambia);

        var zona = Zona("Garantías y pagaré");
        await Expect(zona).ToContainTextAsync("El pagaré no está firmado.");
        await Expect(zona).ToContainTextAsync("La solicitud todavía no tiene pagaré.");
        await FotoDeAsync(zona, "garantias", LoQueCambia);

        // ---- Una hipoteca, con su matrícula y su grado ----
        await ResponderAsync("POST", "/collaterals", () =>
        {
            garantias.Add(Garantia("Mortgage", "Casa de prueba", 90_000_000m, grado: 1));
            return (200, garantias[^1]);
        });
        await Expect(Boton(zona, "Registrar garantía")).ToBeDisabledAsync();
        await ElegirAsync(Marco(zona, "Clase"), "Mortgage", "Hipoteca");
        await EscribirAsync(Campo(zona, "Descripción"), " Casa de prueba ");
        await EscribirAsync(Campo(zona, "Valor"), "90000000");
        await EscribirAsync(Campo(zona, "Matrícula"), "370-123");
        await Boton(zona, "Registrar garantía").ClickAsync();
        await Expect(Renglon(zona, "Casa de prueba")).ToContainTextAsync("hipoteca de grado 1");
        await Expect(Campo(zona, "Descripción")).ToHaveValueAsync("");
        var hipoteca = Ultimo("/collaterals").Cuerpo;
        Dato(hipoteca, "kind").Should().Be("Mortgage");
        Dato(hipoteca, "description").Should().Be("Casa de prueba");
        Cifra(hipoteca, "value").Should().Be(90_000_000m);
        Dato(hipoteca, "registrationReference").Should().Be("370-123");
        Dato(hipoteca, "mortgageRank").Should().Be("1");

        // ---- Adjuntar abre bajo su garantía, y pasar de estado pide el motivo ----
        await Boton(Renglon(zona, "Motocicleta"), "Adjuntar").ClickAsync();
        await Expect(zona.Locator("table input[type=file]")).ToHaveCountAsync(1);
        await Boton(Renglon(zona, "Motocicleta"), "Adjuntar").ClickAsync();
        await Expect(zona.Locator("table input[type=file]")).ToHaveCountAsync(0);
        await ResponderAsync("POST", "/status", () => { garantias[0] = Garantia("Pledge", "Motocicleta de prueba", 3_000_000m, "Valid"); return (200, garantias[0]); });
        await Boton(Renglon(zona, "Motocicleta"), "Perfeccionada…").ClickAsync();
        var estado = await DialogoAbiertoAsync("Perfeccionada…");
        await Expect(estado).ToContainTextAsync("Pasar a «Perfeccionada»");
        await Expect(Boton(estado, "Registrar")).ToBeDisabledAsync();
        await Campo(estado, "Motivo").FillAsync("Registrada en tránsito");
        await TeclaAsync("Tab");
        await FotoDeAsync(estado, "pasar-de-estado");
        await Boton(estado, "Registrar").ClickAsync();
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(Boton(Renglon(zona, "Motocicleta"), "Ejecutada…")).ToBeVisibleAsync();
        Dato(Ultimo("/status").Cuerpo, "status").Should().Be("Valid");
        Dato(Ultimo("/status").Cuerpo, "reason").Should().Be("Registrada en tránsito");

        // ---- Los documentos para firma: se generan con lo digitado y crean el pagaré ----
        await Expect(zona).ToContainTextAsync("Hay plantillas sin validar por el abogado");
        await ResponderAsync("POST", "/signature-documents", () =>
        {
            pagare = Pagare("SystemGenerated", "Created");
            juegos.Add(new
            {
                publicId = Guid.NewGuid(), generatedAt = DateTime.UtcNow, status = "Active", attachmentPublicId = Guid.NewGuid(),
                documents = new[] { new { code = "PAG", name = "Pagaré", kind = "PromissoryNote", version = 1, verified = false } },
            });
            return (200, new { set = juegos[0], emptyFields = new[] { "Dirección" }, warnings = new[] { "Revise la tasa." } });
        });
        await ResponderAsync("POST", "/download-link", () => Rechazo(404, "Attachments.NotFound", "El archivo no existe."));
        await EscribirAsync(Campo(zona, "Honorarios"), "150000.50");
        await FechaAsync(Campo(zona, "Fecha de firma"), DateTime.Today);
        await Boton(zona, "Generar documentos para firma").ClickAsync();
        await AvisoAsync("Documentos generados. Descárguelos, imprímalos y hágalos firmar.");
        await AvisoAsync("El archivo no existe.");
        // La primera vez nace el pagaré y la versión de hoy vuelve a crear esta parte: su aviso se pierde. La del kit lo conserva.
        if (ConElKit) await Expect(zona).ToContainTextAsync("Salieron con espacio para llenar a mano: Dirección.");
        await Expect(zona).ToContainTextAsync("Generado por el sistema · Creado · No. SOL-000905");
        await Expect(Boton(zona, "Volver a generar")).ToBeVisibleAsync();
        var valores = Ultimo("/signature-documents").Cuerpo["values"]!;
        Dato(valores, "CIUDAD").Should().Be("Cali");
        Cifra(valores, "HONORARIOS").Should().Be(150_000.50m);
        Dato(valores, "FIRMA").Should().Be(Hoy);
        await FotoDeAsync(zona, "pagare-generado", LoQueCambia);

        // ---- Firmado, y la custodia del original ----
        await ResponderAsync("POST", "/signed", () => { pagare = Pagare("SystemGenerated", "Signed"); exige = Requisitos(listo: true, exige: ["pagaré firmado"]); return (200, pagare); });
        await Boton(zona, "Marcar firmado").ClickAsync();
        await AvisoAsync("Pagaré marcado firmado: ya no impide desembolsar.");
        await Expect(zona).ToContainTextAsync("Está completo.");
        Dato(Ultimo("/signed").Cuerpo, "signedOn").Should().Be(Hoy);
        await ResponderAsync("POST", "/physical-custody", () => { pagare = Pagare("SystemGenerated", "InCustody"); return (200, pagare); });
        await zona.Locator("summary").ClickAsync();
        await Expect(Boton(zona, "Registrar custodia")).ToBeDisabledAsync();
        await EscribirAsync(Campo(zona, "Custodia"), "Caja fuerte");
        await Boton(zona, "Registrar custodia").ClickAsync();
        await Expect(zona).ToContainTextAsync("En custodia");
        Dato(Ultimo("/physical-custody").Cuerpo, "custodyLocation").Should().Be("Caja fuerte");

        // ---- Las otras dos formas: desmaterializado, que trae la firma del depósito, y físico, con su número ----
        pagare = null;
        await ResponderAsync("POST", "/promissory-notes", () => { pagare = Pagare("Dematerialized", "PendingSignature"); return (200, pagare); });
        await IrAsync(Expediente);
        await ElegirAsync(Marco(zona, "Forma del pagaré"), "Physical", "Físico");
        await EscribirAsync(Campo(zona, "Número"), "P-77");
        await ElegirAsync(Marco(zona, "Forma del pagaré"), "Dematerialized", "Desmaterializado (depósito de valores)");
        await Boton(zona, "Crear pagaré").ClickAsync();
        await Expect(zona).ToContainTextAsync("Desmaterializado · Pendiente de firma");
        Dato(Ultimo("/promissory-notes").Cuerpo, "form").Should().Be("Dematerialized");
        await ResponderAsync("POST", "/refresh", () => { pagare = Pagare("Dematerialized", "Signed"); return (200, pagare); });
        await Boton(zona, "Actualizar estado").ClickAsync();
        await Expect(zona).ToContainTextAsync("Desmaterializado · Firmado");
        SinErrores();
    }

    private static Regex Pesos(string cifra) => new($@"^\s*\$?\s*{Regex.Escape(cifra)}(\s*COP)?\s*$");

    private static object Pagina1(IReadOnlyCollection<object> filas) => new { items = filas, page = 1, pageSize = 50, totalCount = filas.Count };

    private object Garantia(string clase, string descripcion, decimal valor, string estado = "Constituted", int? grado = null) => new
    {
        publicId = clase == "Pledge" ? EnMora : Factura, kind = clase, status = estado, owner = new { kind = "Application", publicId = Id, number = "SOL-000905" },
        ownerPersonPublicId = Guid.NewGuid(), description = descripcion, value = valor, admissibleValue = valor * 0.7m, constitutedOn = Hoy, documents = Array.Empty<Guid>(),
        mortgageRank = grado,
    };

    private object Pagare(string forma, string estado) => new
    {
        publicId = Aportes, form = forma, status = estado, owner = new { kind = "Application", publicId = Id, number = "SOL-000905" }, number = "SOL-000905",
        simulated = forma == "Dematerialized", perfected = estado is "Signed" or "InCustody", documents = new[] { Credito },
        generatedDocument = forma == "SystemGenerated" ? Credito : (Guid?)null,
    };

    private static object CuotaCausada(int tratamiento) => new
    {
        number = 5, dueDate = Hoy, amount = 120_000m, treatment = tratamiento, choosable = true, left = 100_000m, explanation = "La cuota queda para la pagaduría.",
        includedExplanation = "Se incluye la cuota en lo recogido.", leftExplanation = "La cuota queda para la pagaduría.",
        sent = new { state = 1, paymaster = "Pagaduría de prueba", text = "La cuota 5 se envió a la pagaduría." },
    };

    private static object Productos(bool conFactura, string fecha) => new
    {
        date = fecha, recordedAsOf = DateTime.UtcNow, summary = new { selectedTotal = 0m, releasedInstallments = 0m, warnings = Array.Empty<string>() },
        products = new object[]
        {
            new
            {
                kind = 1, productPublicId = Credito, number = "CR-000901", line = "Consumo", origin = 1, channel = 3, daysPastDue = 0, installment = 120_000m, eligible = true,
                admittedModes = new[] { 1, 2 }, toPayOff = 800_000m, toPayOffExcludingCurrentInstallment = 700_000m, status = 2, interestMode = "Corrido",
                breakdown = new { principal = 780_000m, currentInterest = 20_000m }, breakdownExcludingCurrentInstallment = new { principal = 690_000m, currentInterest = 10_000m },
                interestExplanation = new[] { new { kind = "Running", days = 12, amount = 20_000m, text = "12 días de interés corrido." } },
                currentInstallment = CuotaCausada(1), fingerprint = "a", warnings = Array.Empty<string>(),
            },
            new
            {
                kind = 1, productPublicId = EnMora, number = "CR-000902", line = "Consumo", origin = 2, channel = 1, daysPastDue = 45, installment = 90_000m, eligible = false,
                blockReason = "RequiresRestructuring", blockMessage = "El crédito tiene 45 días de mora.", admittedModes = Array.Empty<int>(), toPayOff = 400_000m, status = 2,
                breakdown = new { principal = 380_000m, defaultInterest = 20_000m }, interestMode = "Corrido", fingerprint = "b", warnings = Array.Empty<string>(),
            },
            new
            {
                kind = 2, productPublicId = Aportes, number = "AP-000903", line = "Aportes", accountProduct = "Aportes", daysPastDue = 0, installment = 30_000m, eligible = true,
                admittedModes = new[] { 3, 4 }, toPayOff = 60_000m, breakdown = new { }, fingerprint = "c", warnings = Array.Empty<string>(),
                pendingInstallments = new[]
                {
                    new { installmentPublicId = Guid.NewGuid(), period = "Noviembre", dueDate = Hoy, pending = 30_000m },
                    new { installmentPublicId = Guid.NewGuid(), period = "Diciembre", dueDate = Hoy, pending = 30_000m },
                },
            },
            new
            {
                kind = 3, productPublicId = Factura, number = "FV-000904", reference = "FV-000904", line = "Almacén", invoiceDate = Hoy, daysPastDue = 0, eligible = conFactura,
                blockReason = conFactura ? null : "NotAdmitted", admittedModes = new[] { 1, 2 }, toPayOff = 1_700_000m, breakdown = new { }, fingerprint = "d",
                warnings = new[] { "La factura vence este mes." },
            },
        },
    };
}
