using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.ElectronicInvoicing.Documents;
using IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.ElectronicInvoicing.Documents;
using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core.Taxes;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.ElectronicInvoicing.Channels;
using IngenIA365ERP.ElectronicInvoicing.Channels.Simulado;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039, D3: los eventos RADIAN de la factura de servicios, los valores por proveedor y el informe. Datos inventados.</summary>
public class RadianValoresEInformeDeServiciosTests
{
    private const SupplierInvoiceEventCode Acuse = SupplierInvoiceEventCode.Receipt030, Recibo = SupplierInvoiceEventCode.GoodsReceived032;

    private readonly FacturasDeServiciosDePrueba _m = new();

    private ServiceInvoiceInput Electronica(string numero = "77", bool credito = true) => _m.DeSoftware(numero, credito: credito) with { Cufe = numero + FacturasDeServiciosDePrueba.Cufe[numero.Length..] };

    private Task<List<ServiceInvoiceRadianEvent>> EventosAsync(Guid factura) =>
        _m.Db.ServiceInvoiceRadianEvents.AsNoTracking().Where(e => e.ServiceInvoice!.PublicId == factura).OrderBy(e => e.EventCode).ToListAsync();

    private Task<Result<RadianEmissionDto>> EmitirAsync(Guid factura, params SupplierInvoiceEventCode[] codigos)
    {
        var canales = new RegistroDeCanales(new CanalSimulado(Options.Create(new ElectronicInvoicingOptions()), new MemoriaDelCanalSimulado()));
        var guardia = new GuardiaDeEmisionFiscal(_m.Parametros(), _m.Db, canales, EntregaDelComercio.I5);
        var numerador = new NumeradorFiscal(_m.Db, Substitute.For<IngenIA365ERP.Application.Inventory.Common.ICerrojoDeInventario>());
        return new EmitRadianEventCommandHandler(_m.Db, [_m.Fuente()], guardia, numerador, new ConstructorDelCanonico(_m.Parametros()), _m.C.Clock, _m.Alertas)
            .Handle(new EmitRadianEventCommand(factura, codigos) { SourceModule = "CNT" }, default);
    }

    private Task<Result> PorFueraAsync(Guid factura, SupplierInvoiceEventCode codigo, DateOnly? fecha = null, bool corregir = false) =>
        new RegisterServiceInvoiceRadianEventCommandHandler(_m.Db, _m.C.Clock, _m.C.User, _m.Radian())
            .Handle(new RegisterServiceInvoiceRadianEventCommand(factura, codigo, fecha ?? _m.C.Clock.HoyLocal, "DianPortal", "ABC123", null, corregir), default);

    // ------------------------------------------------------------------------------------------------ eventos --

    [Theory]
    [InlineData(true, true, 2)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public async Task Solo_la_factura_electronica_a_credito_nace_con_sus_eventos(bool electronica, bool credito, int esperados)
    {
        var id = await _m.ConfirmadaAsync(electronica ? Electronica(credito: credito) : _m.DeSoftware(credito: credito));

        (await EventosAsync(id)).Should().HaveCount(esperados).And.OnlyContain(e => e.Status == SupplierInvoiceEventStatus.Pending);
        (await _m.Db.ServiceInvoicePartySnapshots.CountAsync()).Should().Be(esperados == 0 ? 0 : 1);
    }

    [Fact]
    public async Task Emitir_el_acuse_y_el_recibo_arma_los_dos_con_la_factura_como_constancia()
    {
        _m.ConEmision();
        var id = await _m.ConfirmadaAsync(Electronica());

        var r = await EmitirAsync(id, Acuse, Recibo);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        r.Value.Events.Should().HaveCount(2);
        var documentos = await _m.Db.ElectronicDocuments.Where(e => e.SourceDocumentPublicId == id).ToListAsync();
        documentos.Select(d => (d.SourceModule, d.Kind)).Should().BeEquivalentTo([("CNT", ElectronicDocumentKind.RadianEvent030), ("CNT", ElectronicDocumentKind.RadianEvent032)]);
        (await EventosAsync(id)).Should().OnlyContain(e => e.ElectronicDocumentPublicId != null && e.Status == SupplierInvoiceEventStatus.Pending);
        var entrada = (await _m.Radian().LeerAsync(id, ElectronicDocumentKind.RadianEvent032, default)).Value;
        (entrada.ReceiptNumber, entrada.ReceiptDate, entrada.InvoiceNumber, entrada.Supplier.TaxId).Should().Be(("SW77", ContabilidadTestData.Marzo15, "SW77", "900000202"));

        (await EmitirAsync(id, Acuse)).Error.Code.Should().Be("Inventory.RadianEvent.AlreadyRegistered", "ya va en camino");
    }

    [Fact]
    public async Task El_evento_se_rearma_igual_aunque_cambie_la_ficha_del_proveedor()
    {
        _m.ConEmision();
        var id = await _m.ConfirmadaAsync(Electronica());
        (await EmitirAsync(id, Acuse)).IsSuccess.Should().BeTrue();
        var antes = (await _m.Radian().LeerAsync(id, ElectronicDocumentKind.RadianEvent030, default)).Value;

        _m.Desarrollador.BusinessName = "Otro nombre S.A.S.";
        await _m.Db.SaveChangesAsync();

        (await _m.Radian().LeerAsync(id, ElectronicDocumentKind.RadianEvent030, default)).Value.Should().Be(antes);
    }

    [Fact]
    public async Task El_recibo_exige_el_acuse_y_el_rechazado_se_reintenta_con_su_mismo_documento()
    {
        _m.ConEmision();
        var id = await _m.ConfirmadaAsync(Electronica());
        (await EmitirAsync(id, Recibo)).Error.Code.Should().Be("Inventory.RadianEvent.OutOfOrder");
        (await EmitirAsync(id, Acuse)).IsSuccess.Should().BeTrue();
        var documento = (await EventosAsync(id))[0].ElectronicDocumentPublicId;

        (await _m.Radian().RegistrarResultadoAsync(id, ElectronicDocumentKind.RadianEvent030, new ResultadoDeEventoRadian(false, null, _m.C.Clock.HoyLocal), default)).IsSuccess.Should().BeTrue();
        (await EventosAsync(id))[0].Status.Should().Be(SupplierInvoiceEventStatus.Rejected);

        var preparado = (await _m.Radian().PrepararAsync(id, [ElectronicDocumentKind.RadianEvent030], default)).Value.Should().ContainSingle().Which;
        preparado.ElectronicDocumentPublicId.Should().Be(documento);
    }

    [Fact]
    public async Task Validados_los_dos_quedan_emitidos_por_el_ERP_y_la_alerta_se_atiende()
    {
        _m.ConEmision();
        var id = await _m.ConfirmadaAsync(Electronica());
        (await EmitirAsync(id, Acuse, Recibo)).IsSuccess.Should().BeTrue();
        _m.Alertas.ClearReceivedCalls();

        await _m.Radian().RegistrarResultadoAsync(id, ElectronicDocumentKind.RadianEvent030, new ResultadoDeEventoRadian(true, "CUDE1", _m.C.Clock.HoyLocal), default);
        await _m.Alertas.DidNotReceive().AtenderPorProcesoAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _m.Radian().RegistrarResultadoAsync(id, ElectronicDocumentKind.RadianEvent032, new ResultadoDeEventoRadian(true, "CUDE2", _m.C.Clock.HoyLocal), default);

        (await EventosAsync(id)).Should().OnlyContain(e => e.Status == SupplierInvoiceEventStatus.Emitted && e.Source == "Erp" && e.Cude != null);
        await _m.Alertas.Received(1).AtenderPorProcesoAsync(RevisionDeRadianDeServicios.ClaveDeLaAlerta(id), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Lo_emitido_por_fuera_se_anota_en_orden_con_fecha_valida_y_se_corrige()
    {
        var id = await _m.ConfirmadaAsync(Electronica());

        (await PorFueraAsync(id, Recibo)).Error.Code.Should().Be("Inventory.RadianEvent.OutOfOrder");
        (await PorFueraAsync(id, Acuse, ContabilidadTestData.Marzo15.AddDays(-1))).Error.Code.Should().Be("Inventory.RadianEvent.DateInvalid");
        (await PorFueraAsync(id, Acuse)).IsSuccess.Should().BeTrue();
        (await PorFueraAsync(id, Acuse)).Error.Code.Should().Be("Inventory.RadianEvent.AlreadyRegistered");
        (await PorFueraAsync(id, Acuse, ContabilidadTestData.Marzo15, corregir: true)).IsSuccess.Should().BeTrue();
        (await PorFueraAsync(id, Recibo)).IsSuccess.Should().BeTrue();

        (await _m.DetalleAsync(id)).RadianEvents.Select(e => (e.EventCode, e.Status, e.Date, e.Cude)).Should().Equal(
            (Acuse, SupplierInvoiceEventStatus.RegisteredExternally, ContabilidadTestData.Marzo15, "abc123"), (Recibo, SupplierInvoiceEventStatus.RegisteredExternally, _m.C.Clock.HoyLocal, "abc123"));
    }

    [Fact]
    public async Task La_revision_avisa_de_las_que_pasaron_los_dias_y_anular_atiende_el_aviso()
    {
        var id = await _m.ConfirmadaAsync(Electronica());
        await _m.ConfirmadaAsync(_m.DeSoftware("78"));
        _m.Alertas.LevantarAsync(Arg.Any<AlertaALevantar>(), Arg.Any<CancellationToken>()).Returns(Result.Success<AlertaLevantada>(null!));
        var revision = new RevisionDeRadianDeServicios(_m.Db, _m.C.Clock, _m.Parametros(), _m.Alertas);

        (await revision.RevisarAsync(default)).Should().Be(1, "la otra no es electrónica");
        await _m.Alertas.Received(1).LevantarAsync(Arg.Is<AlertaALevantar>(a => a.DedupKey == RevisionDeRadianDeServicios.ClaveDeLaAlerta(id)), Arg.Any<CancellationToken>());

        (await _m.AnularAsync(id)).IsSuccess.Should().BeTrue();
        await _m.Alertas.Received(1).AtenderPorProcesoAsync(RevisionDeRadianDeServicios.ClaveDeLaAlerta(id), Arg.Any<string>(), Arg.Any<CancellationToken>());
        (await revision.RevisarAsync(default)).Should().Be(0);
        (await EmitirAsync(id, Acuse)).IsFailure.Should().BeTrue("una anulada ya no emite");
    }

    // ------------------------------------------------------------------------------------- valores por proveedor --

    private Task<Result> ValoresAsync(string? cuenta, Guid? concepto = null) =>
        new SaveServiceInvoiceDefaultsCommandHandler(_m.Db, _m.C.Clock, _m.C.User).Handle(new SaveServiceInvoiceDefaultsCommand(_m.Desarrollador.PublicId, cuenta, null, concepto), default);

    private async Task<string?[]> SugeridasAsync(params string[] descripciones) =>
        (await new SuggestServiceInvoiceAccountsQueryHandler(_m.Db, _m.Propuestas()).Handle(new SuggestServiceInvoiceAccountsQuery(_m.Desarrollador.PublicId, descripciones), default))
            .Value.Select(s => s.Account?.Code).ToArray();

    [Fact]
    public async Task La_misma_descripcion_manda_sobre_los_valores_del_proveedor_y_estos_sobre_lo_ultimo()
    {
        (await SugeridasAsync("Soporte")).Should().Equal((string?)null);
        await _m.ConfirmadaAsync(_m.DeSoftware());
        (await SugeridasAsync("Soporte")).Should().Equal(_m.Software.Code);

        (await ValoresAsync(_m.Bancos.Code)).IsSuccess.Should().BeTrue();
        (await SugeridasAsync("Soporte", "Licencia mensual")).Should().Equal(_m.Bancos.Code, _m.Software.Code);

        (await ValoresAsync(null)).IsSuccess.Should().BeTrue();
        (await SugeridasAsync("Soporte")).Should().Equal(_m.Software.Code);
        (await _m.Db.ServiceInvoiceDefaults.CountAsync()).Should().Be(1, "una fila por proveedor");
    }

    [Fact]
    public async Task Los_valores_se_validan_y_se_ven_al_elegir_el_proveedor()
    {
        (await ValoresAsync("99999999")).IsFailure.Should().BeTrue();
        (await ValoresAsync(null, Guid.NewGuid())).IsFailure.Should().BeTrue();
        var concepto = new WithholdingConcept { Code = "SERV", Name = "Servicios", IsActive = true };
        _m.Db.WithholdingConcepts.Add(concepto);
        await _m.Db.SaveChangesAsync();

        (await ValoresAsync(_m.Software.Code, concepto.PublicId)).IsSuccess.Should().BeTrue();

        var p = (await new GetServiceInvoiceSupplierQueryHandler(_m.Db, _m.C.Clock).Handle(new GetServiceInvoiceSupplierQuery(_m.Desarrollador.PublicId), default)).Value;
        (p.Defaults!.Account!.Code, p.Defaults.WithholdingConceptPublicId).Should().Be((_m.Software.Code, concepto.PublicId));
    }

    // ------------------------------------------------------------------------------------------------ el informe --

    private async Task<TablaExportable> InformeAsync(Guid? tercero = null)
    {
        var auditor = new AccountingAuditEmitter(Substitute.For<IAuditAppendOnlyWriter>(), _m.C.User, _m.C.Clock, NullLogger<AccountingAuditEmitter>.Instance);
        var r = await new ServiceInvoicesReportQueryHandler(_m.Db, _m.C.Alcance, _m.C.Clock, _m.C.User, auditor)
            .Handle(new ServiceInvoicesReportQuery(new FiltrosDeInforme { From = new DateOnly(2026, 1, 1), To = new DateOnly(2026, 3, 31), Person = tercero }), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        return r.Value;
    }

    [Fact]
    public async Task El_informe_dice_que_le_falta_a_cada_una_y_las_notas_restan()
    {
        var (_, vendedor) = _m.ConEmision();
        var factura = await _m.ConfirmadaAsync(Electronica("77"));
        await _m.ConfirmadaAsync(_m.DeAseo(vendedor));
        var nota = _m.DeSoftware("9", 100_000m) with { Kind = Domain.Enums.Accounting.ServiceInvoiceKind.CreditNote, CorrectsPublicId = factura, Prefix = "NC", DueDate = null };
        await _m.ConfirmadaAsync(nota);
        await _m.GuardarAsync(_m.DeSoftware("80"));

        var t = await InformeAsync();

        int C(string titulo) => t.Columnas.Select((c, i) => (c, i)).Single(x => x.c.Nombre == titulo).i;
        object? V(string numero, string columna) => t.Filas.Single(f => Equals(f.Valores[C("Número")], numero)).Valores[C(columna)];
        t.Filas.Should().HaveCount(4);
        (V("SW77", "Acuse 030"), V("SW77", "Pendiente")).Should().Be(("Pendiente", "Acuse 030, Recibo 032"));
        (V("DSE1", "DIAN (documento soporte)"), V("DSE1", "Pendiente")).Should().Be(("Por enviar", "Respuesta de la DIAN"));
        (V("SW80", "Estado"), V("SW80", "Pendiente")).Should().Be(("Borrador", "Confirmar"));
        V("NC9", "Total").Should().Be(-100_000m);
        t.Totales!.Valores[C("Total")].Should().Be(1_933_750m + 200_000m - 100_000m, "el borrador no suma y la nota resta");
        t.Filas.Should().OnlyContain(f => f.Valores.Count == t.Columnas.Count);

        (await InformeAsync(vendedor.PublicId)).Filas.Should().ContainSingle();
    }
}
