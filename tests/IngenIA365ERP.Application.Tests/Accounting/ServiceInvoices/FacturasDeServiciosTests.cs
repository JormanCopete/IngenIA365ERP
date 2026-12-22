using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Accounting.Treasury;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Persistence.Seeding.Parametric;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Core;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039, D1: la factura de servicios desde el XML hasta el libro, su anulación, sus notas y lo que la protege.</summary>
public class FacturasDeServiciosTests
{
    private readonly FacturasDeServiciosDePrueba _m = new();

    private ServiceInvoiceInput Imputada(ServiceInvoiceInput e, string cuenta) =>
        e with { Lines = e.Lines.Select(l => l with { AccountCode = cuenta, CostCenterPublicId = _m.C.Centro.PublicId }).ToList() };

    // ------------------------------------------------------------------------------------ las dos facturas tipo --

    [Fact]
    public async Task La_factura_de_telefonia_se_lee_cuadra_el_centavo_del_consumo_y_queda_causada()
    {
        var leida = (await _m.PrellenarAsync(FacturasDeServiciosDePrueba.XmlDeTelefonia())).Value;
        leida.Supplier.PublicId.Should().Be(_m.Operador.PublicId);
        leida.Input.Should().Match<ServiceInvoiceInput>(i => i.IsCredit && i.DueDate == new DateOnly(2026, 3, 14) && i.Total == 66_330.00m && i.SupplierIsSelfWithholder && i.Number == "1001");
        leida.Input.Lines.Should().HaveCount(10);
        leida.Input.Lines.SelectMany(l => l.Taxes).Where(t => t.DianTaxCode == "04").Sum(t => t.Amount).Should().Be(50.53m, "la cabecera manda sobre la suma de las líneas");
        leida.Input.Lines.SelectMany(l => l.Taxes).Where(t => t.DianTaxCode == "01").Sum(t => t.Amount).Should().Be(10_582.00m);

        var id = await _m.ConfirmadaAsync(Imputada(leida.Input, _m.Telefonia.Code));

        var asiento = await _m.AsientoAsync(id);
        asiento.Sum(a => a.Debito).Should().Be(66_330.00m);
        asiento.Sum(a => a.Credito).Should().Be(66_330.00m);
        asiento.Single(a => a.Cuenta == _m.PorPagar.Code).Credito.Should().Be(66_330.00m);
        asiento.Single(a => a.Cuenta == _m.Redondeo.Code).Debito.Should().Be(0.73m);
        var detalle = await _m.DetalleAsync(id);
        (detalle.Status, detalle.Posted, detalle.Pending, detalle.Voucher).Should().Be(("Confirmed", true, 66_330.00m, "CG-1"));
    }

    [Fact]
    public async Task La_factura_de_software_avisa_que_dice_contado_y_vence_despues_y_se_puede_corregir()
    {
        var leida = (await _m.PrellenarAsync(FacturasDeServiciosDePrueba.Zip(FacturasDeServiciosDePrueba.XmlDeSoftware()), "factura.zip")).Value;
        leida.HasPdf.Should().BeTrue();
        leida.Input.Should().Match<ServiceInvoiceInput>(i => !i.IsCredit && i.DueDate == new DateOnly(2026, 4, 11) && i.Total == 1_933_750m);
        leida.Input.Lines.Single().Taxes.Should().BeEmpty();
        leida.Warnings.Should().Contain(a => a.Contains("contado") && a.Contains("11/04/2026"));

        var id = await _m.ConfirmadaAsync(Imputada(leida.Input, _m.Software.Code) with { IsCredit = true, DueDate = new DateOnly(2026, 4, 20) });
        (await _m.AsientoAsync(id)).Should().Equal((_m.Software.Code, 1_933_750m, 0m), (_m.PorPagar.Code, 0m, 1_933_750m));
        (await _m.DetalleAsync(id)).Should().Match<ServiceInvoiceDetailDto>(d => d.IsCredit && d.DueDate == new DateOnly(2026, 4, 20));
    }

    [Fact]
    public async Task Con_el_iva_descontable_va_a_su_cuenta_y_una_linea_puede_decir_lo_contrario()
    {
        _m.Parametro(ParametrosDeFacturasDeServicios.TratamientoDelIva, ParametrosDeFacturasDeServicios.Descontable);
        var iva = new ServiceInvoiceTaxInput { DianTaxCode = "01", Rate = 0.19m };
        var e = _m.DeSoftware() with
        {
            Lines =
            [
                new ServiceInvoiceLineInput { Description = "Soporte", UnitPrice = 100_000m, AccountCode = _m.Software.Code, Taxes = [iva] },
                new ServiceInvoiceLineInput { Description = "Atención", UnitPrice = 50_000m, AccountCode = _m.Software.Code, Taxes = [iva with { Treatment = ServiceTaxTreatment.AddedToExpense }] },
            ],
        };
        var id = await _m.ConfirmadaAsync(e);
        (await _m.AsientoAsync(id)).Should().Equal((_m.Software.Code, 100_000m, 0m), (_m.Software.Code, 59_500m, 0m), (_m.Iva.Code, 19_000m, 0m), (_m.PorPagar.Code, 0m, 178_500m));
    }

    // ----------------------------------------------------------------------------------------------- propuestas --

    [Fact]
    public async Task Propone_la_retencion_por_concepto_con_su_cuenta_y_ninguna_a_un_autorretenedor()
    {
        await TaxCatalogSeeder.AplicarAsync(_m.Db, default);
        _m.Db.ChangeTracker.Clear();
        var tarifa = await _m.Db.TaxRates.Include(t => t.TaxDefinition).Include(t => t.WithholdingConcept)
            .Where(t => t.TaxDefinition!.Kind == Domain.Enums.Core.TaxKind.ReteFuente && t.Rate == 0.04m && t.ValidFrom <= ContabilidadTestData.Marzo15).FirstAsync();
        var e = _m.DeSoftware();
        e = e with { Lines = [e.Lines[0] with { WithholdingConceptPublicId = tarifa.WithholdingConcept!.PublicId }] };
        var manejador = new ProposeServiceInvoiceWithholdingsQueryHandler(_m.Db, _m.Constructor(), _m.Propuestas());

        var propuesta = (await manejador.Handle(new ProposeServiceInvoiceWithholdingsQuery(e), default)).Value;
        propuesta.Withholdings.Should().ContainSingle(r => r.Kind == "ReteFuente" && r.Base == 1_933_750m && r.Amount == 77_350m && r.Account!.Code == _m.Retencion.Code);

        var autorretenedor = (await manejador.Handle(new ProposeServiceInvoiceWithholdingsQuery(e with { SupplierIsSelfWithholder = true }), default)).Value;
        autorretenedor.Withholdings.Should().NotContain(r => r.Kind == "ReteFuente");
        autorretenedor.Notes.Should().Contain(n => n.Contains("autorretenedor"));

        // Aceptada, baja lo que se le debe y queda con su base en el libro.
        var w = propuesta.Withholdings.Single(r => r.Kind == "ReteFuente");
        var id = await _m.ConfirmadaAsync(e with
        {
            Withholdings = [new ServiceInvoiceWithholdingInput { Kind = Domain.Enums.Core.TaxKind.ReteFuente, TaxRateCode = w.TaxRateCode, Name = w.Name, Base = w.Base, Rate = w.Rate, Amount = w.Amount, AccountCode = w.Account!.Code }],
        });
        (await _m.DetalleAsync(id)).Should().Match<ServiceInvoiceDetailDto>(d => d.Total == 1_933_750m && d.WithholdingTotal == 77_350m && d.AmountDue == 1_856_400m && d.Pending == 1_856_400m);
        (await _m.Db.JournalEntries.SingleAsync(j => j.AccountId == _m.Retencion.Id)).TaxBase.Should().Be(1_933_750m);
    }

    [Fact]
    public async Task Propone_la_cuenta_y_el_centro_de_la_ultima_vez_con_ese_proveedor_y_descripcion()
    {
        var anterior = _m.DeSoftware() with
        {
            Lines =
            [
                new ServiceInvoiceLineInput { Description = "Licencia mensual", UnitPrice = 10m, AccountCode = _m.Software.Code },
                new ServiceInvoiceLineInput { Description = "Línea fija", UnitPrice = 10m, AccountCode = _m.Telefonia.Code, CostCenterPublicId = _m.C.Centro.PublicId },
            ],
        };
        await _m.ConfirmadaAsync(anterior);
        var r = (await new SuggestServiceInvoiceAccountsQueryHandler(_m.Db, _m.Propuestas())
            .Handle(new SuggestServiceInvoiceAccountsQuery(_m.Desarrollador.PublicId, ["LINEA  FIJA", "licencia mensual", "Algo nuevo"]), default)).Value;
        r.Select(x => x.Account?.Code).Should().Equal(_m.Telefonia.Code, _m.Software.Code, _m.Software.Code);
        r[0].CostCenterPublicId.Should().Be(_m.C.Centro.PublicId);
    }

    // ------------------------------------------------------------------------------------- lo que no deja confirmar --

    [Fact]
    public async Task Se_guarda_con_faltas_y_no_se_confirma_hasta_completarla()
    {
        var e = _m.DeSoftware() with { Total = 1_933_800m, Lines = [new ServiceInvoiceLineInput { Description = "Licencia", UnitPrice = 1_933_750m }] };
        var guardada = (await _m.GuardarAsync(e)).Value;
        guardada.Entry.CanConfirm.Should().BeFalse();
        guardada.Entry.Issues.Select(i => i.Code).Should().Contain([AsientoDeFacturaDeServicios.SinCuenta, AsientoDeFacturaDeServicios.RedondeoExcesivo]);
        (await _m.ConfirmarAsync(guardada.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.NotReady");

        var corregida = (await _m.GuardarAsync(_m.DeSoftware(), guardada.PublicId)).Value;
        corregida.PublicId.Should().Be(guardada.PublicId);
        (await _m.ConfirmarAsync(guardada.PublicId)).IsSuccess.Should().BeTrue();
        (await _m.GuardarAsync(_m.DeSoftware(), guardada.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.NotDraft");
    }

    [Fact]
    public async Task La_misma_factura_no_se_registra_dos_veces_ni_por_numero_ni_por_cufe_y_anulada_libera_el_numero()
    {
        var id = await _m.ConfirmadaAsync(_m.DeSoftware() with { Cufe = FacturasDeServiciosDePrueba.Cufe });
        (await _m.GuardarAsync(_m.DeSoftware())).Error.Code.Should().Be("Accounting.ServiceInvoice.Duplicate");
        (await _m.GuardarAsync(_m.DeSoftware("78") with { Cufe = FacturasDeServiciosDePrueba.Cufe.ToLowerInvariant() })).Error.Code.Should().Be("Accounting.ServiceInvoice.Duplicate");
        // Otro proveedor puede tener el mismo número.
        (await _m.GuardarAsync(_m.DeSoftware() with { SupplierPublicId = _m.Operador.PublicId })).IsSuccess.Should().BeTrue();

        (await _m.AnularAsync(id)).IsSuccess.Should().BeTrue();
        (await _m.GuardarAsync(_m.DeSoftware())).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Con_cuatro_ojos_no_confirma_quien_la_digito()
    {
        _m.C.Setup.FourEyes = true;
        await _m.Db.SaveChangesAsync();
        var g = (await _m.GuardarAsync(_m.DeSoftware())).Value;
        (await _m.ConfirmarAsync(g.PublicId)).Error.Code.Should().Be("Accounting.Document.FourEyes");
    }

    // ---------------------------------------------------------------------------------------------- tesorería --

    [Fact]
    public async Task Tesoreria_la_ve_por_pagar_con_su_vencimiento_sin_configurar_nada_mas()
    {
        await _m.ConfirmadaAsync(_m.DeSoftware());
        var tesoreria = new ContabilidadParaTesoreria(_m.Db, _m.C.Clock, Substitute.For<MediatR.ISender>());
        var por = await tesoreria.CuentasPorPagarAsync(new Application.Common.Integration.Accounting.FiltroDeCuentasPorPagar(null, null), default);
        por.Should().ContainSingle(c => c.PersonPublicId == _m.Desarrollador.PublicId);
        por.Single().Should().Match<Application.Common.Integration.Accounting.CuentaPorPagarDto>(c => c.Number == "SW77" && c.DueDate == new DateOnly(2026, 4, 14));
    }

    [Fact]
    public async Task Sin_causar_al_confirmar_el_comprobante_espera_y_solo_se_toca_desde_la_factura()
    {
        _m.Parametro(ParametrosDeFacturasDeServicios.CausarAlConfirmar, "false");
        var g = (await _m.GuardarAsync(_m.DeSoftware())).Value;
        var r = (await _m.ConfirmarAsync(g.PublicId)).Value;
        r.Posted.Should().BeFalse();
        r.Notices.Should().ContainSingle(n => n.Contains("borrador"));
        _m.Db.JournalEntries.Count(j => j.IsPosted).Should().Be(0, "Tesorería no la ve hasta que se contabilice");

        var comprobante = await _m.Db.AccountingDocuments.SingleAsync();
        (await ComprobanteDeFacturaDeServicios.GuardaAsync(_m.Db, comprobante, default))!.Code.Should().Be("Accounting.Document.ServiceInvoiceOwned");

        (await _m.AnularAsync(g.PublicId)).IsSuccess.Should().BeTrue();
        (await _m.Db.AccountingDocuments.CountAsync(d => !d.IsDeleted)).Should().Be(0, "el borrador se retira con la factura");
    }

    // ------------------------------------------------------------------------------------------------- anular --

    [Fact]
    public async Task Anular_reversa_por_el_contrato_y_deja_el_libro_en_cero()
    {
        var id = await _m.ConfirmadaAsync(_m.DeSoftware());
        var r = (await _m.AnularAsync(id)).Value;
        r.Posted.Should().BeTrue();
        _m.Db.JournalEntries.Where(j => j.IsPosted).ToList().GroupBy(j => j.AccountId).Should().OnlyContain(g => g.Sum(j => j.Debit - j.Credit) == 0m);
        (await _m.DetalleAsync(id)).Should().Match<ServiceInvoiceDetailDto>(d => d.Status == "Voided" && d.VoidReason == "Se digitó mal");
        (await _m.AnularAsync(id)).Error.Code.Should().Be("Accounting.ServiceInvoice.NotConfirmed");
    }

    [Fact]
    public async Task No_se_anula_si_tesoreria_la_tomo_o_el_libro_ya_tiene_un_pago()
    {
        var id = await _m.ConfirmadaAsync(_m.DeSoftware());
        _m.Tesoreria.OrdenQueLaPagaAsync(_m.Desarrollador.PublicId, "SW77", Arg.Any<CancellationToken>()).Returns("OP-12");
        (await _m.AnularAsync(id)).Error.Should().Match<Application.Common.Models.Error>(e => e.Code == "Accounting.ServiceInvoice.TakenByTreasury" && e.Message.Contains("OP-12"));

        _m.Tesoreria.OrdenQueLaPagaAsync(_m.Desarrollador.PublicId, "SW77", Arg.Any<CancellationToken>()).Returns((string?)null);
        var pago = await _m.C.Poster.PrepareAsync(new Application.Accounting.Posting.PostingRequest("CG", ContabilidadTestData.Hoy, "Pago", ContabilidadTestData.Manual(),
        [
            Application.Accounting.Posting.PostingLine.Debito(_m.PorPagar.Id, 500_000m, "Pago") with { PersonId = _m.Desarrollador.Id, CrossDocumentType = "FC", CrossDocumentNumber = "SW77" },
            Application.Accounting.Posting.PostingLine.Credito(_m.Bancos.Id, 500_000m, "Pago"),
        ], DocumentKind.Regular), default);
        pago.IsSuccess.Should().BeTrue(pago.Error.Message);
        await _m.Db.SaveChangesAsync();
        (await _m.AnularAsync(id)).Error.Code.Should().Be("Accounting.ServiceInvoice.AlreadyPaid");
        (await _m.DetalleAsync(id)).Pending.Should().Be(1_433_750m);
    }

    // -------------------------------------------------------------------------------------------- nota crédito --

    [Fact]
    public async Task La_nota_credito_baja_lo_que_se_debe_no_pasa_de_la_factura_y_la_protege()
    {
        var id = await _m.ConfirmadaAsync(_m.DeSoftware());
        ServiceInvoiceInput Nota(string numero, decimal valor) => _m.DeSoftware(numero, valor, credito: false) with { Kind = ServiceInvoiceKind.CreditNote, Prefix = "NC", CorrectsPublicId = id };

        var nota = await _m.ConfirmadaAsync(Nota("1", 433_750m));
        (await _m.AsientoAsync(nota)).Should().Equal((_m.Software.Code, 0m, 433_750m), (_m.PorPagar.Code, 433_750m, 0m));
        (await _m.DetalleAsync(id)).Should().Match<ServiceInvoiceDetailDto>(d => d.Pending == 1_500_000m && d.Notes.Count == 1);

        var excesiva = (await _m.GuardarAsync(Nota("2", 1_500_001m))).Value;
        (await _m.ConfirmarAsync(excesiva.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.NoteExceedsInvoice");
        (await _m.AnularAsync(id)).Error.Code.Should().Be("Accounting.ServiceInvoice.HasNotes");
    }

    // --------------------------------------------------------------------------------------------------- lista --

    [Fact]
    public async Task La_lista_filtra_por_texto_estado_y_lo_que_falta_contabilizar()
    {
        await _m.ConfirmadaAsync(_m.DeSoftware());
        await _m.GuardarAsync(_m.DeSoftware("78"));
        async Task<IReadOnlyList<ServiceInvoiceRowDto>> Lista(ListServiceInvoicesQuery q) => (await new ListServiceInvoicesQueryHandler(_m.Db, _m.C.Alcance).Handle(q, default)).Value.Items;
        (await Lista(new())).Should().HaveCount(2);
        (await Lista(new(Text: "sw78"))).Should().ContainSingle(f => f.Status == "Draft" && !f.Posted);
        (await Lista(new(Status: ServiceInvoiceStatus.Confirmed))).Should().ContainSingle(f => f.Posted && f.Voucher == "CG-1");
        (await Lista(new(OnlyUnposted: true))).Should().BeEmpty();
    }

    [Fact]
    public async Task Quien_solo_ve_otra_sucursal_no_ve_la_factura_ni_en_la_lista_ni_abriendola()
    {
        var id = await _m.ConfirmadaAsync(_m.DeSoftware());
        _m.C.Alcance.ObtenerAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(AlcanceDeSucursales.Limitado([999_999], 999_999)));
        (await new ListServiceInvoicesQueryHandler(_m.Db, _m.C.Alcance).Handle(new(), default)).Value.Items.Should().BeEmpty();
        (await new GetServiceInvoiceQueryHandler(_m.Db, _m.Saldo(), _m.C.Alcance).Handle(new(id), default)).Error.Code.Should().Be(ErroresDeFacturaDeServicios.NotFound.Code);
    }
}
