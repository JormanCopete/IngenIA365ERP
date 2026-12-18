using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Siembra;

/// <summary>
/// Feature 036 (T455): lo que la API de Recaudo le contesta a la caja, puesto por el recorrido. La caja muestra casos que cuesta sembrar juntos en una
/// cooperativa de verdad —un crédito en mora, otro con su cuota ya enviada a la pagaduría, conceptos de las tres clases de tercero, una factura, los
/// avisos de cumplimiento— y aquí lo que se prueba es la pantalla: qué dibuja, dónde queda el cursor y qué manda. Las reglas las prueban las suites de la
/// API, y el cobro de verdad, de punta a punta, <c>CajaDeRecaudoRecorrido</c>. La sesión de caja, la búsqueda de personas y todo lo demás son reales.
/// Los identificadores y los valores son fijos: salen en las capturas.
/// </summary>
public sealed partial class CajaFingida(Guid persona)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public const string AlDia = "CR-000101", EnMora = "CR-000102", Enviada = "CR-000103", Bloqueado = "CR-000104", DeOtro = "CR-000105";
    public const string NombreDeLaPersona = "PERSONA DE LA CAJA";

    private readonly Dictionary<Guid, JsonObject> _items = [];
    private readonly List<Guid> _orden = [];
    private JsonArray _medios = [];
    private int _recibos;

    public static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:000000000000}");

    /// <summary>Las confirmaciones que no salen bien, en orden; agotadas, el recibo se registra.</summary>
    public Queue<Func<IRoute, Task>> Confirmaciones { get; } = [];

    /// <summary>Lo mismo con la simulación de los ítems.</summary>
    public Queue<Func<IRoute, Task>> Simulaciones { get; } = [];

    /// <summary>La persona trae un aviso, un anticipo de concepto y un saldo a favor.</summary>
    public bool ConAvisos { get; set; }

    public static Func<IRoute, Task> Rechazo(int estado, string codigo, string mensaje, object? datos = null) => ruta =>
        ContestarAsync(ruta, new { code = codigo, message = mensaje, data = datos }, estado);

    public async Task PonerAsync(IPage pagina)
    {
        await pagina.RouteAsync(Cobrables(), r => ContestarAsync(r, LoQuePuedePagar(r.Request.Url.Contains("includeCoDebtor=true", StringComparison.OrdinalIgnoreCase))));
        await pagina.RouteAsync(Facturas(), r => ContestarAsync(r, new[]
        {
            new { accountingDocumentPublicId = Id(401), invoiceNumber = "FV-900", date = "2026-01-15", accountingPending = 35_000m, appliedByReceipts = 0m, pending = 35_000m },
        }));
        await pagina.RouteAsync(PorDentro(), r => ContestarAsync(r, Detalle(r.Request.Url.Contains(Id(102).ToString(), StringComparison.Ordinal))));
        await pagina.RouteAsync(Operaciones(), OperacionAsync);
        await pagina.RouteAsync(Documentos(), r => r.Request.Url.Contains("thermal-image", StringComparison.Ordinal)
            ? r.FulfillAsync(new() { Status = 200, ContentType = "image/png", BodyBytes = Convert.FromBase64String(UnPunto) })
            : r.FulfillAsync(new() { Status = 200, ContentType = "application/pdf", Body = "%PDF-1.4\n%%EOF" }));
        await pagina.RouteAsync(Avisos(), r => ContestarAsync(r, new { outcome = "Sent", channel = "Email", destination = "p***@correo.test", message = "El recibo se envió a p***@correo.test." }));
    }

    public static Task ContestarAsync(IRoute ruta, object cuerpo, int estado = 200) =>
        ruta.FulfillAsync(new() { Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(cuerpo, Json) });

    private async Task OperacionAsync(IRoute ruta)
    {
        var accion = Operaciones().Match(ruta.Request.Url).Groups["accion"].Value;
        switch (accion)
        {
            case "":
                _items.Clear(); _orden.Clear(); _medios = [];
                break;
            case "items":
                if (Simulaciones.TryDequeue(out var simular)) { await simular(ruta); return; }
                var pedidos = JsonNode.Parse(ruta.Request.PostData!)!["items"]!.AsArray();
                _items.Clear(); _orden.Clear();
                foreach (var pedido in pedidos) Simular(pedido!.AsObject());
                break;
            case "preselect":
                _items.Clear(); _orden.Clear();
                Simular(new JsonObject { ["itemId"] = Id(901).ToString(), ["target"] = 1, ["amount"] = 220_000m, ["productPublicId"] = Id(102).ToString(), ["loanModality"] = 2 });
                Simular(new JsonObject
                {
                    ["itemId"] = Id(902).ToString(), ["target"] = 2, ["amount"] = 100_000m, ["productPublicId"] = Id(201).ToString(), ["accountModality"] = 2,
                    ["installmentPublicIds"] = new JsonArray(Id(211).ToString(), Id(212).ToString()),
                });
                break;
            case "means":
                _medios = JsonNode.Parse(ruta.Request.PostData!)!["means"]!.AsArray();
                break;
            case "confirm":
                if (Confirmaciones.TryDequeue(out var contestar)) { await contestar(ruta); return; }
                await ContestarAsync(ruta, Recibo());
                return;
        }
        await ContestarAsync(ruta, Operacion());
    }

    private void Simular(JsonObject pedido)
    {
        var valor = pedido["amount"]!.GetValue<decimal>();
        var credito = pedido["target"]!.GetValue<int>() == 1;
        var item = pedido.DeepClone().AsObject();
        var id = Guid.Parse(item["itemId"]!.ToString());
        item["beneficiaryPersonPublicId"] ??= persona.ToString();
        item["advanceNoticeAccepted"] ??= false;
        item["simulatedApplied"] = valor;
        item["simulatedSurplus"] = 0m;
        item["advanceWithoutPrincipal"] = credito && item["loanModality"]?.GetValue<int>() == 4;
        item["requiresSourceOfFunds"] = false;
        item["alternatives"] = new JsonArray();
        item["notices"] = new JsonArray();
        item["advanceDiscount"] = item["applyAdvanceDiscount"]?.GetValue<bool>() == true ? 2_000m : 0m;
        item["conceptDiscount"] = item["discountOptionCode"] is null ? 0m : valor / 2m;
        item["conceptDiscountOptionCode"] = item["discountOptionCode"]?.ToString();
        item["breakdown"] = JsonSerializer.SerializeToNode(credito
            ? new
            {
                concepts = new[] { new { concept = "Principal", name = "Capital", amount = valor * 0.8m }, new { concept = "Interest", name = "Interés corriente", amount = valor * 0.2m } },
                installments = new[] { 4 }, advance = 0m, creditBalance = 0m, payoffAfter = 1_900_000m, pastDueAfter = 0m, daysPastDueAfter = 0,
                nextDueDate = "2099-01-05", nextInstallment = 74_400m, paidOff = item["loanModality"]?.GetValue<int>() == 1, periods = Array.Empty<object>(),
                accountBalanceAfter = (decimal?)null,
            }
            : (object)new
            {
                concepts = Array.Empty<object>(), installments = Array.Empty<int>(), advance = 0m, creditBalance = 0m, payoffAfter = (decimal?)null, paidOff = false,
                periods = item["target"]!.GetValue<int>() == 2 ? [new { period = "2098-12", amount = valor }] : Array.Empty<object>(),
                accountBalanceAfter = item["target"]!.GetValue<int>() == 2 ? 500_000m + valor : (decimal?)null,
            }, Json);
        _items[id] = item;
        _orden.Add(id);
    }

    private decimal APagar => _items.Values.Sum(i => i["amount"]!.GetValue<decimal>() - i["advanceDiscount"]!.GetValue<decimal>() - i["conceptDiscount"]!.GetValue<decimal>());
    private decimal Entregado => _medios.Sum(m => m!["amount"]!.GetValue<decimal>());

    private object Operacion() => new
    {
        publicId = Id(900), status = 1, sessionPublicId = Id(899), payerPersonPublicId = persona, beneficiaryPersonPublicId = (Guid?)null, deliveredByPersonPublicId = (Guid?)null,
        valueDate = "2026-01-15", items = _orden.Select(i => _items[i].DeepClone()).ToList(), means = _medios.DeepClone(),
        imputation = _medios.Count == 0 || _orden.Count == 0 ? [] : new[] { new { itemId = _orden[0], meansId = Guid.Parse(_medios[0]!["meansId"]!.ToString()), amount = APagar } },
        imputationFixed = false, totalItems = APagar, totalMeans = Entregado, change = Math.Max(0m, Entregado - APagar), sourceOfFundsDeclared = false,
        receiptPublicId = (Guid?)null, receiptNumber = (string?)null,
    };

    private object Recibo()
    {
        _recibos++;
        return new
        {
            publicId = Id(950 + _recibos), number = $"RC-{_recibos:000000}", status = 1, channel = 1, valueDate = "2026-01-15", registeredAt = "2026-01-15T10:00:00Z",
            payerPersonPublicId = persona, payerName = NombreDeLaPersona, deliveredByPersonPublicId = (Guid?)null, payerIsThirdParty = false, masked = false,
            totalApplied = _items.Values.Sum(i => i["amount"]!.GetValue<decimal>()), totalMeans = Entregado, changeGiven = Math.Max(0m, Entregado - APagar), verificationCode = "ABC123",
            applications = _orden.Select((id, n) => new
            {
                publicId = id, ordinal = n + 1, target = _items[id]["target"]!.GetValue<int>(), productNumber = "", amount = _items[id]["amount"]!.GetValue<decimal>(),
                advanceNoticeAccepted = false, moduleVoucherNumber = $"PAG-{n + 1:000000}", status = 1,
                conceptDiscount = _items[id]["conceptDiscount"]!.GetValue<decimal>(), advanceDiscount = _items[id]["advanceDiscount"]!.GetValue<decimal>(),
            }).ToList(),
            means = _medios.Select((m, n) => new { publicId = Id(970 + n), meansCode = $"M{n + 1}", amount = m!["amount"]!.GetValue<decimal>(), reference = m["reference"]?.ToString(), status = 1 }).ToList(),
        };
    }

    private JsonObject LoQuePuedePagar(bool comoCodeudor)
    {
        var creditos = new List<object>
        {
            Credito(101, AlDia, 0, 0m, 74_400m, 0m, 1_950_000m),
            Credito(102, EnMora, 35, 220_000m, 111_600m, 210_000m, 2_800_000m),
            new
            {
                obligationPublicId = Id(103), number = Enviada, creditLineName = "CONSUMO", role = 1, daysPastDue = 0, dueToday = 0m, cycleInstallment = 90_000m, pastDue = 0m,
                payoffAmount = 1_000_000m, admittedModalities = new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, blockReasons = Array.Empty<string>(), dueWithoutPeriodInProgress = 0m,
                sentInstallmentAtPayoff = "Preguntar", payoffExceptSentInstallmentAmount = 915_000m, sentInstallmentLeftAmount = 85_000m, sentInstallmentLeftRule = "Proporcional",
                sentInstallment = new
                {
                    state = 1, installmentNumber = 4, dueDate = "2099-01-05", paymaster = "PAGADURIA PILOTO", agreement = "Convenio", file = "ARCHIVO-1", period = "2098-12",
                    currentAmount = 90_000m, pastDueAmount = 0m, totalAmount = 90_000m, explanation = "La cuota 4 va en el archivo ARCHIVO-1 de la pagaduría.",
                },
            },
            Credito(104, Bloqueado, 0, 0m, 50_000m, 0m, 700_000m, "Insolvency"),
        };
        if (comoCodeudor) creditos.Add(Credito(105, DeOtro, 0, 0m, 60_000m, 0m, 800_000m, rol: 2));
        var todo = JsonSerializer.SerializeToNode(new
        {
            personPublicId = persona, personName = NombreDeLaPersona, taxId = "900", isAssociate = true,
            obligations = new { obligations = creditos, lendingStatus = 2 },
            accounts = new { accounts = new[] { new { accountPublicId = Id(201), number = "AP-000201", nature = 3, lineName = "APORTES", status = 1, acceptsDeposits = true, blockReasons = Array.Empty<string>() } } },
            dueInstallments = new
            {
                depositsStatus = 2, contributionsStatus = 2,
                installments = new[]
                {
                    new { accountPublicId = Id(201), accountNumber = "AP-000201", installmentPublicId = Id(211), period = "2098-11", dueDate = "2098-11-05", pending = 50_000m },
                    new { accountPublicId = Id(201), accountNumber = "AP-000201", installmentPublicId = Id(212), period = "2098-12", dueDate = "2098-12-05", pending = 50_000m },
                },
            },
            miscConcepts = new object[]
            {
                new
                {
                    miscConceptPublicId = Id(301), code = "SOAT", name = "Seguro obligatorio", requiresThirdParty = true, requiresCrossDocument = true, requiresInvoice = false,
                    thirdPartyMode = 3, crossDocumentMode = 1, maxAmount = 900_000m, suggestedAmount = 600_000m,
                    allowedThirdParties = new[] { new { personPublicId = Id(501), name = "ASEGURADORA UNO", taxId = "800", isDefault = false }, new { personPublicId = Id(502), name = "ASEGURADORA DOS", taxId = "801", isDefault = false } },
                    discountOptions = new[] { new { publicId = Id(311), code = "MITAD", name = "Mitad de precio", fraction = 0.5m, onlyAssociates = true, validFrom = "2026-01-01", status = 1 } },
                },
                new { miscConceptPublicId = Id(302), code = "DONA", name = "Donaciones", requiresThirdParty = true, requiresCrossDocument = false, requiresInvoice = false, thirdPartyMode = 3 },
                new
                {
                    miscConceptPublicId = Id(303), code = "POLIZA", name = "Póliza de vida", requiresThirdParty = true, requiresCrossDocument = true, requiresInvoice = false, thirdPartyMode = 2,
                    defaultThirdPartyPublicId = Id(501), defaultThirdPartyName = "ASEGURADORA UNO", suggestedAmount = 25_000m, crossDocumentMode = 3,
                },
            },
            notices = new[] { "Aviso de la persona." }, priorityClasses = new[] { "Aportes", "Creditos" }, overdueOnlyDue = true, minimumOneInstallment = true,
            preselectDueOnSelect = false, overdueAllowsAdvance = false,
            advances = new[] { new { miscConceptPublicId = Id(304), conceptCode = "ANT", conceptName = "Anticipo de compra", balance = 12_000m, meansCode = "CRUCE", meansName = "Cruce de anticipo" } },
            creditBalance = new { balance = 8_000m, meansPublicId = Id(601), meansCode = "SAFA", meansName = "Saldo a favor" },
        }, Json)!.AsObject();
        if (!ConAvisos) (todo["notices"], todo["advances"], todo["creditBalance"]) = (new JsonArray(), new JsonArray(), null);
        return todo;
    }

    private static object Credito(int id, string numero, int dias, decimal exigible, decimal cuota, decimal vencido, decimal cancelar, string? bloqueo = null, int rol = 1) => new
    {
        obligationPublicId = Id(id), number = numero, creditLineName = "CONSUMO", role = rol, daysPastDue = dias, dueToday = exigible, cycleInstallment = cuota, pastDue = vencido,
        payoffAmount = cancelar, admittedModalities = new[] { 1, 2, 3, 4, 5, 6, 7 }, blockReasons = bloqueo is null ? [] : new[] { bloqueo }, dueWithoutPeriodInProgress = vencido,
    };

    private static object Detalle(bool enMora) => new
    {
        obligationPublicId = Id(enMora ? 102 : 101), number = enMora ? EnMora : AlDia, creditLineName = "CONSUMO", status = "Vigente", daysPastDue = enMora ? 35 : 0,
        dueToday = enMora ? 220_000m : 0m, pastDue = enMora ? 210_000m : 0m, payoffAmount = 1_950_000m, advance = 0m, creditBalance = 0m, regularInstallment = 74_400m,
        nextDueDate = "2099-01-05", admittedModalities = new[] { 1, 2, 3, 4, 5, 6, 7 }, allowsSpecificInstallmentOutOfOrder = true, notices = Array.Empty<string>(),
        dueWithoutPeriodInProgress = enMora ? 210_000m : 0m, advanceDiscountFraction = 0.1m,
        balances = new[] { new { concept = "Principal", name = "Capital", amount = 1_900_000m }, new { concept = "Interest", name = "Interés corriente", amount = 50_000m } },
        installments = new[]
        {
            Cuota(3, "2026-01-05", enMora ? "PastDue" : "Paid", enMora ? 110_000m : 0m), Cuota(4, "2026-02-05", enMora ? "PastDue" : "Upcoming", enMora ? 100_000m : 0m),
            Cuota(5, "2099-01-05", "Upcoming", 0m), Cuota(6, "2099-02-05", "Upcoming", 0m),
        },
    };

    private static object Cuota(int numero, string vence, string estado, decimal debe) => new
    {
        number = numero, dueDate = vence, status = estado, principal = 54_400m, interest = 20_000m, insurance = 0m, other = 0m, total = 74_400m, owed = debe, advanceApplied = 0m,
        valueToAnticipate = 74_400m,
    };

    private const string UnPunto = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    [GeneratedRegex(@"/api/receipts/payables(\?|$)")]
    private static partial Regex Cobrables();

    [GeneratedRegex("/api/receipts/payables/obligations/")]
    private static partial Regex PorDentro();

    [GeneratedRegex("/api/receipts/commercial-receivables")]
    private static partial Regex Facturas();

    [GeneratedRegex(@"/api/receipts/cash-operations(/[0-9a-f-]{36}/(?<accion>[a-z-]+))?(\?|$)")]
    private static partial Regex Operaciones();

    [GeneratedRegex("/api/receipts/receipts/[0-9a-f-]{36}/document")]
    private static partial Regex Documentos();

    [GeneratedRegex("/api/receipts/receipts/[0-9a-f-]{36}/notify")]
    private static partial Regex Avisos();
}
