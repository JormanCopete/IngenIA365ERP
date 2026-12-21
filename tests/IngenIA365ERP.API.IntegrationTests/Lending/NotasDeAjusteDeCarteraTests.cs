using System.Net;
using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.API.IntegrationTests.Attachments;
using IngenIA365ERP.API.IntegrationTests.Identity;
using IngenIA365ERP.API.IntegrationTests.Lending.Deposits;
using IngenIA365ERP.API.IntegrationTests.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.API.IntegrationTests.Lending;

/// <summary>
/// T041 (feature 035, entrega A y T033; colección «Recaudo y Tesorería e2e», los dos motores por <c>DB_PROVIDER</c>): el ciclo completo de una nota de ajuste de
/// cartera por HTTP, en la cooperativa aislada «recaudo_ajustes» (el escenario de la caja: una persona con dos créditos, Recaudo y Tesorería activados con sus
/// matrices completas y aportes activados sin carga):
/// <list type="number">
/// <item>la cooperativa la configura: la cuenta de contrapartida habilitada para «Ajustes de cartera», el tipo de comprobante de uso «Módulo», el tipo de documento
/// de Recaudo «Nota de ajuste de cartera», un motivo que propone la cuenta y un rol propio con los permisos (ningún rol los trae);</item>
/// <item>la nota abona una cuota de un crédito, consigna en la cuenta de aportes, crea un saldo a favor y lleva la contrapartida a la cuenta contable; la
/// revisión bloquea sin soporte y sin <c>Ajustes.AumentarSaldos</c>, y con los dos da la huella;</item>
/// <item>quien la registró no la aprueba; la aprueba otra persona y se aplica entera: un recibo sin caja en Recaudo, el saldo a favor, el comprobante del
/// módulo <c>AJU</c> con el puente en cero, los movimientos que dicen la nota y el informe <c>adjustments</c>;</item>
/// <item>la anulación deshace todo: los movimientos dicen la anulación, el saldo a favor vuelve a cero, el puente sigue en cero y el informe la muestra anulada.</item>
/// </list>
/// (nuevo)
/// </summary>
[Collection(RecaudoYTesoreriaCollection.Nombre)]
public sealed class NotasDeAjusteDeCarteraTests(CentralIdentityApiFixture fx)
{
    private const string Nombre = "ajustes";
    private const string Cooperativa = "recaudo_ajustes";
    private const string Notas = "/api/lending/adjustments";
    private const string Contrapartida = "51100598";
    private const string TipoDeComprobante = "AJC";
    private const decimal AlCredito = 30_000m;
    private const decimal ALaCuenta = 20_000m;
    private const decimal AFavor = 10_000m;
    private const decimal Total = AlCredito + ALaCuenta + AFavor;

    private static readonly string[] Permisos =
    [
        "Lending.Adjustments.Read", "Lending.Adjustments.Register", "Lending.Adjustments.Approve", "Lending.Adjustments.Import", "Lending.Adjustments.Void",
        "Lending.Adjustments.FreeAccount", "Lending.Adjustments.Backdate",
    ];

    [Fact]
    public async Task La_nota_se_revisa_la_aprueba_otra_persona_se_aplica_entera_y_se_anula_entera()
    {
        var hoy = CarteraE2E.Hoy(fx);
        using var http = fx.CreateClient();
        // Las matrices de Recaudo y Tesorería antes de activar (la plantilla de Recaudo trae el rol del puente de los ajustes), y el escenario de la caja.
        var coop = await CarteraE2E.CooperativaAisladaAsync(fx, Cooperativa, hoy.Year);
        await MatricesDeRecaudoYTesoreriaE2E.CargarAsync(http, coop.TokenAdmin, hoy.AddDays(-10));
        var c = await CajaE2E.PreparadaAsync(fx, http, Nombre);
        var esc = await RecogidaE2E.RefrescarAsync(http, c.Escenario, Cooperativa);
        var admin = esc.Coop.TokenAdmin;
        var tenant = esc.Coop.TenantPublicId;
        var persona = c.Persona;

        // ------------------------------------------------------------------ Cartera con su matriz y el puente de la caja --
        await ContabilidadDeCarteraE2E.MatrizPorPlantillaAsync(http, admin, hoy, conHuecos: true);
        var regla = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, ContabilidadDeCarteraE2E.Reglas, new
        {
            operation = "*", role = "RecaudoPorAplicar", dimensions = new { collectorClass = "Receipts" },
            accountPublicId = await ContabilidadE2E.CuentaAsync(http, admin, MatricesDeRecaudoYTesoreriaE2E.Puente), validFrom = new DateOnly(hoy.Year, hoy.Month, 1),
            reason = "El puente de recaudo de Cartera por la caja (e2e 035)",
        });
        if (regla.StatusCode != HttpStatusCode.Created)
            (await CarteraE2E.CodigoDeErrorAsync(regla)).Should().Contain("Overlap", await regla.Content.ReadAsStringAsync());

        // ----------------------------------------------------------------------- aportes activados sin carga y la cuenta --
        await CaptacionesE2E.AlcanceTotalDelAdministradorAsync(fx, esc.Coop);
        await CaptacionesE2E.RequisitosDeCaptacionesAsync(http, admin, hoy);
        var activacion = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/lending/deposits/activation", new
        {
            nature = "Contribution", activationDate = hoy, acknowledgeWarnings = true, reason = "Activación sin carga de aportes (e2e 035)",
        });
        if (activacion.StatusCode != HttpStatusCode.Created)
            (await CarteraE2E.CodigoDeErrorAsync(activacion)).Should().Be("Lending.Activation.AlreadyActivated", await activacion.Content.ReadAsStringAsync());
        admin = await LibranzaE2E.AdministradorDeLaCooperativaAsync(http, Cooperativa);
        var lineaDeAportes = await CrearAsync(http, admin, "/api/lending/lines/contribution", new
        {
            code = "APORTES", name = "Aportes sociales", active = true,
            firstVersion = new
            {
                validFrom = hoy, reason = "Estatutos, art. 20 (e2e 035)", minimumNonReducible = new { kind = "FixedAmount", amount = 100_000m },
                installment = new { kind = "FixedAmount", amount = 50_000m, periodicity = "Monthly", dueDay = 5 }, allowsExtraordinary = true,
                refundTermDays = 60,
            },
        });
        await CaptacionesE2E.RequisitosDeCaptacionesAsync(http, admin, hoy);
        await ConFechaDeNacimientoAsync(http, admin, persona);
        await OriginacionE2E.AutorizarAsync(http, admin, persona, "GeneralTreatment"); // abrir la cuenta exige la autorización de tratamiento de datos
        var cuenta = await CrearAsync(http, admin, "/api/lending/accounts", new
        {
            linePublicId = lineaDeAportes, holderPersonPublicId = persona, officePublicId = esc.Usuarios.O1.AgenciaPublicId, handlingMode = "Indistinct",
            parties = Array.Empty<object>(), beneficiaries = Array.Empty<object>(), markGmfExempt = false,
        });

        // ------------------------------------------------- la configuración de las notas: cuenta, comprobante, documento --
        await ContabilidadE2E.CrearCuentaAsync(http, admin, Contrapartida, "Cruces de cartera por ajuste (e2e 035)", "511005", ["CNT", "AJU"]);
        var tipo = await CarteraE2E.EnviarAsync(http, admin, HttpMethod.Post, "/api/accounting/voucher-types", new
        {
            code = TipoDeComprobante, name = "Notas de ajuste de cartera (e2e)", usage = "Module", moduleCode = "AJU",
        });
        tipo.StatusCode.Should().Be(HttpStatusCode.Created, $"el tipo de comprobante de las notas: «{await tipo.Content.ReadAsStringAsync()}»");
        await RecogidaE2E.ParametroAsync(http, admin, "Ajustes.TipoDeComprobante", TipoDeComprobante, hoy);
        var documento = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, "/api/receipts/document-types", new
        {
            code = "NAJ", name = "Nota de ajuste de cartera", kind = "AdjustmentReceipt", usesPointPrefix = false,
        });
        documento.StatusCode.Should().Be(HttpStatusCode.Created, $"el tipo de documento del recibo de la nota: «{await documento.Content.ReadAsStringAsync()}»");

        // Ningún rol integrado trae los permisos de las notas: un rol propio para el administrador (elabora) y otro para el jefe (aprueba). Nadie se asigna
        // permisos que no tiene (Security.Users.SelfEscalation): el rol del administrador se lo asigna otra persona que puede asignar roles.
        var elabora = await OriginacionE2E.RolPropioAsync(http, admin, "ENS-AJU", Permisos);
        var usuarioAdmin = await CarteraE2E.UsuarioPorCorreoAsync(http, admin, esc.Coop.CorreoAdmin!);
        var (asignador, _) = await ListaDeGoNoGoTests.UsuarioConPermisosAsync(fx, http, esc.Coop, "ENS-AJU-ASG", "Security.Users.AssignRole");
        var asignado = await CarteraE2E.EnviarAsync(http, asignador, HttpMethod.Post, $"/api/admin/users/{usuarioAdmin}/roles", new { rolePublicId = elabora });
        if (!asignado.IsSuccessStatusCode)
            (await CarteraE2E.CodigoDeErrorAsync(asignado)).Should().Be("Security.Users.AlreadyAssignedRole", await asignado.Content.ReadAsStringAsync());
        var aprueba = await OriginacionE2E.RolPropioAsync(http, admin, "ENS-AJU-APR", "Lending.Adjustments.Read", "Lending.Adjustments.Approve",
            "Lending.Adjustments.Void");
        await OriginacionE2E.DarRolAsync(http, admin, esc.Usuarios.Jefe, aprueba);
        admin = await LibranzaE2E.AdministradorDeLaCooperativaAsync(http, Cooperativa);
        var jefe = await UsuariosDeCartera.IngresarAsync(http, esc.Usuarios.Jefe);

        var motivo = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/reasons", new
        {
            code = "CRUCE", name = "Cruce de cartera", description = "Cruce acordado con el asociado (e2e)",
            proposedAccountPublicId = await ContabilidadE2E.CuentaAsync(http, admin, Contrapartida), requiresSupport = false, isActive = true,
        });
        motivo.StatusCode.Should().Be(HttpStatusCode.Created, $"el motivo: «{await motivo.Content.ReadAsStringAsync()}»");
        var motivoId = (await CarteraE2E.LeerAsync(motivo)).GetProperty("publicId").GetGuid();

        // ------------------------------------------------------------------------------------ el borrador y sus líneas --
        var creada = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, Notas, new
        {
            valueDate = hoy, branchPublicId = esc.Coop.SucursalPrincipal, reasonPublicId = motivoId, description = "Cruce de la cuota con el fondo (e2e 035)",
        });
        creada.StatusCode.Should().Be(HttpStatusCode.Created, $"la nota: «{await creada.Content.ReadAsStringAsync()}»");
        var nota = await CarteraE2E.LeerAsync(creada);
        var notaId = nota.GetProperty("publicId").GetGuid();
        var numero = nota.GetProperty("number").GetString()!;
        numero.Should().StartWith("AJ-");
        nota.GetProperty("status").GetString().Should().Be("Draft");

        var conLineas = await ExitoConClaveAsync(http, admin, HttpMethod.Put, $"{Notas}/{notaId}/lines", new
        {
            lines = new object[]
            {
                new { personPublicId = persona, kind = "Loan", operation = "Pay", amount = AlCredito, productPublicId = c.CreditoA, loanModality = 3 },
                new { personPublicId = persona, kind = "Account", operation = "Pay", amount = ALaCuenta, productPublicId = cuenta, accountModality = 1 },
                new { personPublicId = persona, kind = "CreditBalance", operation = "Create", amount = AFavor },
                new { personPublicId = persona, kind = "LedgerAccount", operation = "Debit", amount = Total, accountCode = Contrapartida, detail = "Contrapartida (e2e)" },
            },
        });
        conLineas.GetProperty("lineCount").GetInt32().Should().Be(4);

        // La revisión bloquea: subir aportes y crear saldo a favor piden «Ajustes.AumentarSaldos», y desde 0 la nota lleva soporte.
        var primera = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{notaId}/review", null);
        primera.GetProperty("canSubmit").GetBoolean().Should().BeFalse(primera.ToString());
        var problemas = primera.GetProperty("problems").EnumerateArray().Where(p => p.GetProperty("blocking").GetBoolean()).ToList();
        problemas.Should().Contain(p => p.GetProperty("code").GetString() == "Lending.Adjustment.IncreaseNotAllowed", primera.ToString());
        problemas.Should().Contain(p => p.GetProperty("field").GetString() == "support", primera.ToString());
        primera.GetProperty("contentSha256").ValueKind.Should().Be(JsonValueKind.Null, "sin revisión limpia no hay huella");

        await RecogidaE2E.ParametroAsync(http, admin, "Ajustes.AumentarSaldos", "Aportes,SaldoAFavor", hoy);
        var soporte = await SoporteAsync(http, admin, notaId);
        await ExitoConClaveAsync(http, admin, HttpMethod.Put, $"{Notas}/{notaId}", new
        {
            valueDate = hoy, branchPublicId = esc.Coop.SucursalPrincipal, reasonPublicId = motivoId, description = "Cruce de la cuota con el fondo (e2e 035)",
            supportAttachmentPublicId = soporte,
        });

        var revision = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{notaId}/review", null);
        revision.GetProperty("canSubmit").GetBoolean().Should().BeTrue(revision.ToString());
        revision.GetProperty("simulated").GetBoolean().Should().BeTrue("los contratos aceptaron la nota en el ensayo");
        revision.GetProperty("totalDebits").GetDecimal().Should().Be(Total);
        revision.GetProperty("totalCredits").GetDecimal().Should().Be(Total);
        revision.GetProperty("persons").EnumerateArray().Should().ContainSingle().Which.GetProperty("difference").GetDecimal().Should().Be(0m);
        revision.GetProperty("receipts").EnumerateArray().Should().ContainSingle().Which.GetProperty("amount").GetDecimal().Should().Be(AlCredito + ALaCuenta);
        revision.GetProperty("voucherTypeCode").GetString().Should().Be(TipoDeComprobante);
        var huella = revision.GetProperty("contentSha256").GetString()!;
        huella.Should().NotBeNullOrWhiteSpace();
        await AplicadoEnLaBaseAsync(tenant, 0, "la revisión no deja nada: ni recibos de la nota ni comprobantes del módulo");

        // ---------------------------------------------------------------------------------- enviar, aprobar y aplicar --
        var enviada = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{notaId}/submit", new { expectedContentSha256 = huella });
        enviada.GetProperty("status").GetString().Should().Be("PendingApproval");

        var propia = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{notaId}/approve", new { expectedContentSha256 = huella });
        propia.IsSuccessStatusCode.Should().BeFalse("quien la registró no la aprueba (Ajustes.UnaPersonaHaceTodo en «No»)");
        (await CarteraE2E.CodigoDeErrorAsync(propia)).Should().BeOneOf("Approvals.SelfApprovalForbidden", "Lending.Adjustment.SelfApproval");

        var aplicada = await ExitoConClaveAsync(http, jefe, HttpMethod.Post, $"{Notas}/{notaId}/approve",
            new { expectedContentSha256 = huella, reason = "Cruce revisado (e2e)" });
        aplicada.GetProperty("status").GetString().Should().Be("Applied", aplicada.ToString());
        aplicada.GetProperty("voucherNumber").GetString().Should().NotBeNullOrWhiteSpace();
        var comprobante = aplicada.GetProperty("accountingDocumentPublicId").GetGuid();
        var lineas = aplicada.GetProperty("lines").EnumerateArray().ToList();
        var numeroDelRecibo = lineas.Where(l => l.GetProperty("receiptNumber").ValueKind == JsonValueKind.String)
            .Select(l => l.GetProperty("receiptNumber").GetString()).Distinct().Should().ContainSingle("un recibo sin caja por persona").Subject!;
        for (var i = 0; i < 4; i++) await CarteraE2E.DespacharAsync(fx, tenant, 3);

        // El recibo sin caja está en Recaudo y el saldo a favor en la persona.
        var recibos = await CarteraE2E.GetAsync(http, admin, "/api/receipts/receipts");
        (recibos.ValueKind == JsonValueKind.Array ? recibos : recibos.GetProperty("items")).EnumerateArray()
            .Should().Contain(r => r.GetProperty("number").GetString() == numeroDelRecibo, "el recibo de la nota está en Recaudo");
        (await SaldoAFavorAsync(http, admin, persona)).Should().Be(AFavor);

        // El comprobante del módulo: la contrapartida al débito y el puente al crédito, por el total; el puente queda en cero.
        var voucher = await CarteraE2E.GetAsync(http, admin, $"/api/accounting/documents/{comprobante}");
        var delVoucher = voucher.GetProperty("lines").EnumerateArray().ToList();
        delVoucher.Where(l => l.GetProperty("accountCode").GetString() == Contrapartida).Sum(l => l.GetProperty("debit").GetDecimal()).Should().Be(Total);
        var puente = delVoucher.Where(l => l.GetProperty("accountCode").GetString() != Contrapartida).Select(l => l.GetProperty("accountCode").GetString()!)
            .Distinct().Should().ContainSingle("una persona: una línea de puente").Subject;
        delVoucher.Where(l => l.GetProperty("accountCode").GetString() == puente).Sum(l => l.GetProperty("credit").GetDecimal()).Should().Be(Total);
        (await RecogidaE2E.SaldoDeLaCuentaAsync(fx, esc, puente)).Should().Be(0m,
            "el recibo y el saldo a favor debitan el puente de los ajustes y el comprobante de la nota lo acredita");

        // Los movimientos dicen la nota.
        var nuestra = $"Nota de ajuste {numero}";
        (await MovimientosDelCreditoAsync(http, admin, c.CreditoA)).Should().Contain(d => d.StartsWith(nuestra, StringComparison.Ordinal) && d.Contains("Cruce de cartera"),
            "el pago del crédito dice la nota y su motivo");
        (await MovimientosDeLaCuentaAsync(http, admin, cuenta, hoy)).Should().Contain(d => d.StartsWith(nuestra, StringComparison.Ordinal),
            "la consignación de la cuenta dice la nota");

        // El informe de ajustes: una fila por línea, la nota aplicada, los totales cuadrados.
        var registro = await CarteraE2E.GetAsync(http, admin, "/api/reports/lending");
        registro.EnumerateArray().Should().Contain(v => v.GetProperty("key").GetString() == "adjustments");
        var informe = await InformeAsync(http, admin, hoy);
        informe.Filas.Should().HaveCount(4);
        informe.Filas.Should().OnlyContain(f => ContabilidadE2E.Tabla.Celda(f, informe.Indice("Estado")).GetString() == "Aplicada");
        informe.Filas.Should().OnlyContain(f => ContabilidadE2E.Tabla.Celda(f, informe.IndicePorClave("_nota")).GetString() == notaId.ToString());
        informe.Totales.Should().NotBeNull();
        ContabilidadE2E.Tabla.Numero(informe.Totales!.Value, informe.Indice("Débito")).Should().Be(Total);
        ContabilidadE2E.Tabla.Numero(informe.Totales!.Value, informe.Indice("Crédito")).Should().Be(Total);

        // ----------------------------------------------------------------------------------------------- la anulación --
        var anulada = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{notaId}/void", new { reason = "El asociado desistió del cruce (e2e)" });
        anulada.GetProperty("status").GetString().Should().Be("Voided", anulada.ToString());
        anulada.GetProperty("voidAccountingDocumentPublicId").ValueKind.Should().Be(JsonValueKind.String);
        for (var i = 0; i < 4; i++) await CarteraE2E.DespacharAsync(fx, tenant, 3);

        var anulacion = $"Anulación de la nota de ajuste {numero}";
        (await MovimientosDelCreditoAsync(http, admin, c.CreditoA)).Should().Contain(d => d.StartsWith(anulacion, StringComparison.Ordinal));
        (await MovimientosDeLaCuentaAsync(http, admin, cuenta, hoy)).Should().Contain(d => d.StartsWith(anulacion, StringComparison.Ordinal));
        (await SaldoAFavorAsync(http, admin, persona)).Should().Be(0m, "la anulación deshace el saldo a favor");
        (await RecogidaE2E.SaldoDeLaCuentaAsync(fx, esc, puente)).Should().Be(0m, "el puente sigue en cero tras anular");

        var anuladoEnElInforme = await InformeAsync(http, admin, hoy);
        anuladoEnElInforme.Filas.Should().HaveCount(4)
            .And.OnlyContain(f => ContabilidadE2E.Tabla.Celda(f, anuladoEnElInforme.Indice("Estado")).GetString() == "Anulada");
        if (anuladoEnElInforme.Totales is { } totales)
            ContabilidadE2E.Tabla.Numero(totales, anuladoEnElInforme.Indice("Débito")).Should().Be(0m, "los totales no cuentan las notas anuladas");

        // Un segundo borrador que se descarta no deja nada.
        var otra = await CarteraE2E.LeerAsync(await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, Notas, new
        {
            valueDate = hoy, branchPublicId = esc.Coop.SucursalPrincipal, reasonPublicId = motivoId, description = "Borrador que se descarta (e2e 035)",
        }));
        var descartada = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{otra.GetProperty("publicId").GetGuid()}/discard",
            new { reason = "Se elaboró por error (e2e)" });
        descartada.GetProperty("status").GetString().Should().Be("Discarded");

        await CualquierCuentaDelPlanAsync(http, admin, jefe, persona, motivoId, esc.Coop.SucursalPrincipal, hoy);

        // El libro cuadra.
        (await CausacionE2E.EnLaBaseAsync(fx, tenant, db => db.JournalEntries.AsNoTracking().Where(j => j.IsPosted && !j.IsDeleted).SumAsync(j => j.Debit - j.Credit)))
            .Should().Be(0m);
    }

    /// <summary>
    /// 2026-12-20 (pedido del dueño; escrita, se corre en la integración): «Ajustes.CualquierCuentaDelPlan». Una nota sólo de cuentas contables entre una cuenta
    /// <b>inactiva</b> y una <b>no habilitada</b> para Ajustes: apagado, el buscador no las ofrece y la revisión las rechaza; encendido, el buscador las ofrece, la
    /// línea pasa al salir del campo, la revisión queda limpia, otra persona la aprueba y el comprobante del módulo las lleva.
    /// </summary>
    private static async Task CualquierCuentaDelPlanAsync(HttpClient http, string admin, string jefe, Guid persona, Guid motivo, Guid sucursal, DateOnly hoy)
    {
        const string NoHabilitada = "51100596";
        const string Inactiva = "51100597";
        await ContabilidadE2E.CrearCuentaAsync(http, admin, NoHabilitada, "Cuenta sólo de Contabilidad (e2e 035)", "511005", ["CNT"]);
        await ContabilidadE2E.CrearCuentaAsync(http, admin, Inactiva, "Cuenta inactiva (e2e 035)", "511005", ["CNT", "AJU"]);
        var inactiva = await ContabilidadE2E.CuentaAsync(http, admin, Inactiva);
        var noHabilitada = await ContabilidadE2E.CuentaAsync(http, admin, NoHabilitada);
        using (var baja = await CarteraE2E.EnviarAsync(http, admin, HttpMethod.Post, $"/api/accounting/accounts/{inactiva}/deactivate", null))
            baja.IsSuccessStatusCode.Should().BeTrue(await baja.Content.ReadAsStringAsync());

        async Task<List<string>> BuscadorAsync() => (await CarteraE2E.GetAsync(http, admin, $"{Notas}/accounts?search=5110059&date={hoy:yyyy-MM-dd}"))
            .EnumerateArray().Select(c => c.GetProperty("code").GetString()!).ToList();
        (await BuscadorAsync()).Should().NotContain([Inactiva, NoHabilitada], "apagado, el buscador ofrece sólo activas y habilitadas para Ajustes");

        var creada = await CarteraE2E.LeerAsync(await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, Notas, new
        {
            valueDate = hoy, branchPublicId = sucursal, reasonPublicId = motivo, description = "Reclasificación entre cuentas fuera de Ajustes (e2e 035)",
        }));
        var nota = creada.GetProperty("publicId").GetGuid();
        await ExitoConClaveAsync(http, admin, HttpMethod.Put, $"{Notas}/{nota}/lines", new
        {
            lines = new object[]
            {
                new { personPublicId = persona, kind = "LedgerAccount", operation = "Debit", amount = 5_000m, accountCode = Inactiva, detail = "Inactiva (e2e)" },
                new { personPublicId = persona, kind = "LedgerAccount", operation = "Credit", amount = 5_000m, accountCode = NoHabilitada, detail = "No habilitada (e2e)" },
            },
        });
        var soporte = await SoporteAsync(http, admin, nota);
        await ExitoConClaveAsync(http, admin, HttpMethod.Put, $"{Notas}/{nota}", new
        {
            valueDate = hoy, branchPublicId = sucursal, reasonPublicId = motivo, description = "Reclasificación entre cuentas fuera de Ajustes (e2e 035)",
            supportAttachmentPublicId = soporte,
        });

        var apagado = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{nota}/review", null);
        apagado.GetProperty("canSubmit").GetBoolean().Should().BeFalse(apagado.ToString());
        var cuentas = apagado.GetProperty("problems").EnumerateArray().Where(p => p.GetProperty("blocking").GetBoolean() && p.GetProperty("field").GetString() == "account")
            .Select(p => p.GetProperty("message").GetString()!).ToList();
        cuentas.Should().Contain(m => m.Contains(Inactiva) && m.Contains("inactiva"), apagado.ToString());
        cuentas.Should().Contain(m => m.Contains(NoHabilitada) && m.Contains("no está habilitada"), apagado.ToString());

        // ------------------------------------------------------------------------------------------------ encendido --
        await RecogidaE2E.ParametroAsync(http, admin, "Ajustes.CualquierCuentaDelPlan", "true", hoy);
        (await BuscadorAsync()).Should().Contain([Inactiva, NoHabilitada], "encendido, el buscador ofrece toda auxiliar del plan");
        var campo = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{nota}/lines/validate", new
        {
            personPublicId = persona, kind = "LedgerAccount", operation = "Debit", amount = 5_000m, accountPublicId = inactiva,
        });
        campo.EnumerateArray().Where(p => p.GetProperty("blocking").GetBoolean()).Should().BeEmpty(campo.ToString());

        var limpia = await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{nota}/review", null);
        limpia.GetProperty("canSubmit").GetBoolean().Should().BeTrue(limpia.ToString());
        var huella = limpia.GetProperty("contentSha256").GetString()!;
        await ExitoConClaveAsync(http, admin, HttpMethod.Post, $"{Notas}/{nota}/submit", new { expectedContentSha256 = huella });
        var aplicada = await ExitoConClaveAsync(http, jefe, HttpMethod.Post, $"{Notas}/{nota}/approve",
            new { expectedContentSha256 = huella, reason = "Reclasificación revisada (e2e)" });
        aplicada.GetProperty("status").GetString().Should().Be("Applied", aplicada.ToString());
        var voucher = await CarteraE2E.GetAsync(http, admin, $"/api/accounting/documents/{aplicada.GetProperty("accountingDocumentPublicId").GetGuid()}");
        var codigos = voucher.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("accountCode").GetString()).ToList();
        codigos.Should().Contain([Inactiva, NoHabilitada], "el comprobante del módulo lleva las dos cuentas");
        // Queda encendido: es lo último que hace la prueba en su cooperativa aislada.
    }

    /// <summary>Manda con una <c>Idempotency-Key</c> nueva, exige éxito y devuelve el cuerpo.</summary>
    private static async Task<JsonElement> ExitoConClaveAsync(HttpClient http, string token, HttpMethod metodo, string url, object? cuerpo)
    {
        var resp = await CarteraE2E.ConClaveAsync(http, token, metodo, url, cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue($"{metodo} {url}: «{await resp.Content.ReadAsStringAsync()}»");
        return await CarteraE2E.LeerAsync(resp);
    }

    private static async Task<Guid> CrearAsync(HttpClient http, string admin, string ruta, object cuerpo)
    {
        var resp = await CarteraE2E.ConClaveAsync(http, admin, HttpMethod.Post, ruta, cuerpo);
        resp.StatusCode.Should().Be(HttpStatusCode.Created, $"{ruta}: «{await resp.Content.ReadAsStringAsync()}»");
        return (await CarteraE2E.LeerAsync(resp)).GetProperty("publicId").GetGuid();
    }

    /// <summary>
    /// La persona de la caja nace sin fecha de nacimiento y abrir la cuenta de aportes exige los datos de conocimiento
    /// (<c>Lending.Savings.MemberDataIncomplete</c>): se completan por la edición de la persona, como en las pruebas de captaciones.
    /// </summary>
    private static async Task ConFechaDeNacimientoAsync(HttpClient http, string admin, Guid persona)
    {
        var actual = await CarteraE2E.GetAsync(http, admin, $"/api/core/people/{persona}");
        var cuerpo = actual.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
        cuerpo["dateOfBirth"] = new DateOnly(1984, 5, 20);
        var resp = await CarteraE2E.EnviarAsync(http, admin, HttpMethod.Put, $"/api/core/people/{persona}", cuerpo);
        resp.IsSuccessStatusCode.Should().BeTrue($"completar la fecha de nacimiento: «{await resp.Content.ReadAsStringAsync()}»");
    }

    /// <summary>Sube el soporte de la nota como el navegador: pedir, enviar al almacén local, confirmar.</summary>
    private static async Task<Guid> SoporteAsync(HttpClient http, string token, Guid nota)
    {
        var contenido = AdjuntosE2E.Pdf(4_096);
        using var pedido = await AdjuntosE2E.PedirSubidaAsync(http, token, nota, contenido, "acta-del-cruce.pdf", ownerEntityType: "LendingAdjustmentNoteSupport");
        pedido.StatusCode.Should().Be(HttpStatusCode.Created, await pedido.Content.ReadAsStringAsync());
        var autorizacion = await CarteraE2E.LeerAsync(pedido);
        var adjunto = autorizacion.GetProperty("attachmentPublicId").GetGuid();
        var subida = autorizacion.GetProperty("upload");

        using var formulario = new MultipartFormDataContent();
        foreach (var campo in subida.GetProperty("fields").EnumerateObject())
            formulario.Add(new StringContent(campo.Value.GetString()!), campo.Name);
        formulario.Add(new ByteArrayContent(contenido), subida.GetProperty("fileField").GetString()!, "acta-del-cruce.pdf");
        var url = subida.GetProperty("url").GetString()!;
        var absoluta = Uri.TryCreate(url, UriKind.Absolute, out var destino);
        using var almacen = await http.PostAsync(absoluta ? destino!.PathAndQuery : url, formulario);
        almacen.IsSuccessStatusCode.Should().BeTrue($"el almacén recibe el soporte: {(int)almacen.StatusCode}");

        using var confirmacion = await CarteraE2E.EnviarAsync(http, token, HttpMethod.Post, $"/api/attachments/{adjunto}/confirm", null);
        confirmacion.StatusCode.Should().Be(HttpStatusCode.OK, await confirmacion.Content.ReadAsStringAsync());
        return adjunto;
    }

    /// <summary>El saldo a favor de la persona como lo ofrece la grilla de la nota.</summary>
    private static async Task<decimal> SaldoAFavorAsync(HttpClient http, string token, Guid persona)
    {
        var opciones = await CarteraE2E.GetAsync(http, token, $"{Notas}/persons/{persona}/options");
        return opciones.GetProperty("products").EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "CreditBalance")
            .Sum(p => p.GetProperty("balance").GetDecimal());
    }

    /// <summary>Las descripciones de los movimientos del crédito.</summary>
    private static async Task<List<string>> MovimientosDelCreditoAsync(HttpClient http, string token, Guid credito)
    {
        var movimientos = await CarteraE2E.GetAsync(http, token, $"/api/lending/loans/{credito}/transactions?pageSize=200");
        return movimientos.GetProperty("items").EnumerateArray()
            .Where(m => m.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String)
            .Select(m => m.GetProperty("description").GetString()!).ToList();
    }

    /// <summary>Las descripciones de las líneas del extracto de la cuenta del día.</summary>
    private static async Task<List<string>> MovimientosDeLaCuentaAsync(HttpClient http, string token, Guid cuenta, DateOnly dia)
    {
        var extracto = await CarteraE2E.GetAsync(http, token, $"/api/lending/accounts/{cuenta}/statement?from={dia:yyyy-MM-dd}&to={dia:yyyy-MM-dd}");
        return extracto.GetProperty("lines").EnumerateArray()
            .Where(m => m.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String)
            .Select(m => m.GetProperty("description").GetString()!).ToList();
    }

    private static async Task<ContabilidadE2E.Tabla> InformeAsync(HttpClient http, string token, DateOnly dia) =>
        new(await CarteraE2E.GetAsync(http, token, $"/api/reports/lending/adjustments?from={dia:yyyy-MM-dd}&to={dia:yyyy-MM-dd}"));

    /// <summary>Cuántos comprobantes del módulo de ajustes hay en el libro (la revisión no deja ninguno).</summary>
    private async Task AplicadoEnLaBaseAsync(Guid tenant, int esperados, string porque) =>
        (await CausacionE2E.EnLaBaseAsync(fx, tenant, db => db.AccountingDocuments.AsNoTracking().CountAsync(d => d.OriginModule == "AJU" && !d.IsDeleted)))
            .Should().Be(esperados, porque);
}
