using FluentAssertions;
using IngenIA365ERP.Application.Accounting.ServiceInvoices;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Calendar;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Common.Calendar;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.ServiceInvoices;

/// <summary>Feature 039, D2: el documento soporte de servicios —quién lo necesita, su número, su emisión, la semana, su nota de ajuste y el rechazo—.</summary>
public class DocumentoSoporteDeServiciosTests
{
    private readonly FacturasDeServiciosDePrueba _m = new();
    private readonly DianNumberingResolution _resolucion;
    private readonly Person _vendedor;

    public DocumentoSoporteDeServiciosTests() => (_resolucion, _vendedor) = _m.ConEmision();

    private Task<ElectronicDocument> ElectronicoAsync(Guid factura) => _m.Db.ElectronicDocuments.Include(e => e.Versions).SingleAsync(e => e.SourceDocumentPublicId == factura);

    // -------------------------------------------------------------------------------------- quién lo necesita --

    [Fact]
    public async Task A_quien_no_factura_se_le_exige_documento_soporte_salvo_que_haya_mandado_una_factura_electronica()
    {
        var e = _m.DeSoftware() with { SupplierPublicId = _vendedor.PublicId };
        var guardada = (await _m.GuardarAsync(e)).Value;
        guardada.Entry.Issues.Should().Contain(i => i.Blocks && i.Code == "Accounting.ServiceInvoice.SupportDocumentRequired");
        (await _m.ConfirmarAsync(guardada.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.SupportDocumentRequired");

        (await _m.GuardarAsync(e with { Cufe = FacturasDeServiciosDePrueba.Cufe }, guardada.PublicId)).Value.Entry.CanConfirm.Should().BeTrue();
        (await _m.ConfirmarAsync(guardada.PublicId)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task A_quien_factura_se_le_exige_su_factura()
    {
        var guardada = (await _m.GuardarAsync(_m.DeAseo(_m.Desarrollador))).Value;
        (await _m.ConfirmarAsync(guardada.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.SupplierObligated");
    }

    // ------------------------------------------------------------------------------------ número, libro y DIAN --

    [Fact]
    public async Task Al_confirmar_toma_el_numero_de_la_resolucion_se_causa_y_queda_listo_para_la_DIAN()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));

        var detalle = await _m.DetalleAsync(id);
        (detalle.DisplayNumber, detalle.Posted, detalle.Electronic!.Status).Should().Be(("DSE1", true, "Pending"));
        (await _m.AsientoAsync(id)).Should().Equal((_m.Software.Code, 200_000m, 0m), (_m.PorPagar.Code, 0m, 200_000m));
        (await _m.Db.JournalEntries.AsNoTracking().SingleAsync(j => j.AccountId == _m.PorPagar.Id)).CrossDocumentNumber.Should().Be("DSE1", "el cruce es el número que quedó, no el provisional");
        var fe = await ElectronicoAsync(id);
        fe.Should().Match<ElectronicDocument>(x => x.SourceModule == "CNT" && x.Kind == ElectronicDocumentKind.SupportDocument && x.Number == "DSE1" && x.TotalAmount == 200_000m);
        (await _m.Db.DianNumberingResolutions.SingleAsync()).LastIssuedNumber.Should().Be(1);
    }

    [Fact]
    public async Task Compras_y_Contabilidad_comparten_el_consecutivo_de_la_resolucion_sin_repetirlo()
    {
        _resolucion.LastIssuedNumber = 41; // lo que ya numeró Compras
        await _m.Db.SaveChangesAsync();
        (await _m.DetalleAsync(await _m.ConfirmadaAsync(_m.DeAseo(_vendedor)))).DisplayNumber.Should().Be("DSE42");
        (await _m.DetalleAsync(await _m.ConfirmadaAsync(_m.DeAseo(_vendedor, 50_000m)))).DisplayNumber.Should().Be("DSE43");
    }

    [Fact]
    public async Task Sin_resolucion_no_se_confirma_ni_se_toma_numero_y_dice_que_falta()
    {
        _resolucion.IsActive = false;
        await _m.Db.SaveChangesAsync();
        var id = (await _m.GuardarAsync(_m.DeAseo(_vendedor))).Value.PublicId;
        var r = await _m.ConfirmarAsync(id);
        r.Error.Code.Should().Be("ElectronicInvoicing.NotReady");
        (await _m.DetalleAsync(id)).Should().Match<ServiceInvoiceDetailDto>(d => d.Status == "Draft" && d.Number == null);
    }

    [Fact]
    public async Task El_documento_se_reconstruye_igual_aunque_la_ficha_cambie()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));
        var antes = (await _m.Fuente().LeerAsync(id, default)).Value;
        _vendedor.FirstName = "Otra";
        _vendedor.Address = "Otra dirección";
        await _m.Db.SaveChangesAsync();
        var despues = (await _m.Fuente().LeerAsync(id, default)).Value;
        despues.Should().BeEquivalentTo(antes);
        despues.Contrapartes.Single().Address.Should().Be("Carrera 2");
    }

    // ---------------------------------------------------------------------------------------------- la semana --

    [Fact]
    public async Task La_semana_lleva_un_solo_borrador_por_proveedor_y_cada_linea_conserva_su_dia()
    {
        var lunes = new DateOnly(2026, 3, 9);
        var primera = (await _m.GuardarAsync(_m.DeAseo(_vendedor, fecha: lunes, semanal: true))).Value;
        var segunda = (await _m.GuardarAsync(_m.DeAseo(_vendedor, 80_000m, lunes.AddDays(2), semanal: true))).Value;

        segunda.Should().Match<ServiceInvoiceSavedDto>(s => s.PublicId == primera.PublicId && s.AddedToWeekly);
        var detalle = await _m.DetalleAsync(primera.PublicId);
        detalle.Total.Should().Be(280_000m);
        (detalle.PeriodFrom, detalle.PeriodTo).Should().Be((lunes, lunes.AddDays(2)));
        detalle.Lines.Select(l => l.ServiceDate).Should().Equal(lunes, lunes.AddDays(2));

        (await _m.ConfirmarAsync(primera.PublicId)).IsSuccess.Should().BeTrue();
        (await _m.Fuente().LeerAsync(primera.PublicId, default)).Value.DocumentoSoporte.Should().Be(new DocumentoSoporteDeEntrada("Weekly", lunes, lunes.AddDays(2)));
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(4, 1)]
    public async Task El_borrador_semanal_se_avisa_desde_el_ultimo_dia_habil(int diasDesdeElLunes, int avisos)
    {
        var lunes = new DateOnly(2026, 3, 9);
        _m.C.Clock.HoyLocal.Returns(lunes.AddDays(diasDesdeElLunes));
        await _m.GuardarAsync(_m.DeAseo(_vendedor, fecha: lunes, semanal: true));
        var calendarios = Substitute.For<ICalendarioHabil>();
        calendarios.ObtenerAsync(default, default, null!, null, default).ReturnsForAnyArgs(new CalendarioHabil([], DiasDeDescanso.SabadoYDomingo));
        var alertas = Substitute.For<IAlertas>();
        alertas.LevantarAsync(Arg.Any<AlertaALevantar>(), Arg.Any<CancellationToken>()).Returns(Result.Success<AlertaLevantada>(null!));

        (await new RevisionDeSoportesSemanales(_m.Db, _m.C.Clock, calendarios, alertas).RevisarAsync(default)).Should().Be(avisos);
    }

    [Fact]
    public void El_ultimo_habil_salta_el_viernes_festivo() =>
        RevisionDeSoportesSemanales.UltimoHabil(new CalendarioHabil([new DateOnly(2026, 4, 3), new DateOnly(2026, 4, 2)], DiasDeDescanso.SabadoYDomingo), new DateOnly(2026, 3, 30))
            .Should().Be(new DateOnly(2026, 4, 1));

    // ------------------------------------------------------------------------------------------ nota de ajuste --

    [Fact]
    public async Task Anular_un_documento_soporte_lo_deja_y_registra_su_nota_de_ajuste_por_el_total()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));
        var r = await _m.AnularAsync(id, "No se prestó el servicio");
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.DisplayNumber.Should().Be("NAS1");

        var original = await _m.DetalleAsync(id);
        (original.Status, original.Pending, original.Notes.Single().Kind).Should().Be(("Confirmed", 0m, "SupportAdjustmentNote"));
        (await _m.AsientoAsync(r.Value.PublicId)).Should().BeEquivalentTo(new[] { (_m.PorPagar.Code, 200_000m, 0m), (_m.Software.Code, 0m, 200_000m) });
        var nota = await ElectronicoAsync(r.Value.PublicId);
        var soporte = await ElectronicoAsync(id);
        nota.Should().Match<ElectronicDocument>(x => x.Kind == ElectronicDocumentKind.SupportDocumentAdjustmentNote && x.CorrectsDocumentId == soporte.Id && x.WaitsForDocumentId == soporte.Id);

        (await _m.AnularAsync(r.Value.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.AdjustmentNotVoidable");
        (await _m.AnularAsync(id)).Error.Code.Should().Be("Accounting.ServiceInvoice.HasNotes");
    }

    [Fact]
    public async Task Una_nota_de_ajuste_parcial_exige_el_motivo_de_la_DIAN_y_no_pasa_del_documento()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));
        var nota = _m.DeAseo(_vendedor, 30_000m) with { Kind = ServiceInvoiceKind.SupportAdjustmentNote, CorrectsPublicId = id };
        var guardada = (await _m.GuardarAsync(nota)).Value;
        (await _m.ConfirmarAsync(guardada.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.CorrectionConceptRequired");
        await _m.GuardarAsync(nota with { CorrectionConceptCode = "3" }, guardada.PublicId);
        (await _m.ConfirmarAsync(guardada.PublicId)).IsSuccess.Should().BeTrue();
        (await _m.DetalleAsync(id)).Pending.Should().Be(170_000m);

        var otra = (await _m.GuardarAsync(_m.DeAseo(_vendedor, 180_000m) with { Kind = ServiceInvoiceKind.SupportAdjustmentNote, CorrectsPublicId = id, CorrectionConceptCode = "3" })).Value;
        (await _m.ConfirmarAsync(otra.PublicId)).Error.Code.Should().Be("Accounting.ServiceInvoice.NoteExceedsInvoice");
    }

    // ----------------------------------------------------------------------------------------------- rechazos --

    [Fact]
    public async Task El_rechazado_se_reemplaza_con_su_mismo_numero_y_el_libro_queda_con_el_corregido()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));
        (await ElectronicoAsync(id)).Status = ElectronicDocumentStatus.Rejected;
        await _m.Db.SaveChangesAsync();
        (await _m.AnularAsync(id)).Error.Code.Should().Be("Accounting.ServiceInvoice.SupportRejected");

        var fuente = _m.Fuente();
        var borrador = (await fuente.CrearBorradorDeReemplazoAsync(id, default)).Value.ReplacementDraftPublicId;
        (await fuente.CrearBorradorDeReemplazoAsync(id, default)).IsFailure.Should().BeTrue("ya hay un borrador vivo");
        (await _m.GuardarAsync(_m.DeAseo(_vendedor, 210_000m), borrador)).IsSuccess.Should().BeTrue();
        (await _m.ConfirmarAsync(borrador)).Error.Code.Should().Be("Accounting.ServiceInvoice.IsReplacement");

        (await fuente.AnularSinEfectoFiscalAsync(id, CasoFiscalDeAnulacion.DianRejectionReplaced, "Rechazo de la DIAN", default)).IsSuccess.Should().BeTrue();
        var r = await fuente.ConfirmarReemplazoAsync(id, borrador, d => d.AsignarNumeroFiscal("DSE", 1), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);

        r.Value.ReplacementDocumentPublicId.Should().Be(borrador);
        (await _m.DetalleAsync(id)).Status.Should().Be("Voided");
        (await _m.DetalleAsync(borrador)).Should().Match<ServiceInvoiceDetailDto>(d => d.Status == "Confirmed" && d.DisplayNumber == "DSE1" && d.Pending == 210_000m);
        (await _m.Db.ElectronicDocuments.CountAsync()).Should().Be(1, "el reemplazo es otra versión del mismo documento electrónico");
        (await _m.Db.DianNumberingResolutions.SingleAsync()).LastIssuedNumber.Should().Be(1);
    }

    [Fact]
    public async Task Corregir_el_proveedor_de_un_rechazado_agrega_otra_version_de_su_copia()
    {
        var id = await _m.ConfirmadaAsync(_m.DeAseo(_vendedor));
        _vendedor.Address = "Calle corregida";
        await _m.Db.SaveChangesAsync();
        var foto = (await _m.Fuente().ContraparteDelMaestroAsync(id, default)).Value!;
        foto.Version.Should().Be(2);
        (await _m.Fuente().RegistrarVersionDeContraparteAsync(id, foto, "La dirección estaba mal", default)).IsSuccess.Should().BeTrue();
        await _m.Db.SaveChangesAsync();
        (await _m.Fuente().LeerAsync(id, default)).Value.Contrapartes.Select(c => c.Address).Should().Equal("Carrera 2", "Calle corregida");
    }

    // ------------------------------------------------------------------------------------------------ prefijos --

    [Fact]
    public async Task El_prefijo_de_las_notas_no_se_cruza_con_el_de_una_resolucion_ni_con_el_de_Inventario()
    {
        var tipo = new InventoryDocumentType { Code = "NDS", Name = "Nota de ajuste", Class = Domain.Enums.Inventory.DocumentClass.SupportDocumentAdjustmentNote, IsActive = true };
        tipo.Sequences.Add(new DocumentSequence { DocumentType = tipo, Prefix = "NDS", NextValue = 1, ValidFrom = new DateOnly(2026, 1, 1) });
        _m.Db.InventoryDocumentTypes.Add(tipo);
        await _m.Db.SaveChangesAsync();
        var prefijos = _m.Prefijos();
        (await prefijos.OcupadoPorOtroAsync("DSE", "CNT", default)).Should().NotBeNull();
        (await prefijos.OcupadoPorOtroAsync("NDS", "CNT", default)).Should().NotBeNull();
        (await prefijos.OcupadoPorOtroAsync("NAS", "CNT", default)).Should().BeNull();
        (await prefijos.OcupadoPorOtroAsync("NAS", "INV", default)).Should().NotBeNull("es el de Contabilidad");
    }
}
