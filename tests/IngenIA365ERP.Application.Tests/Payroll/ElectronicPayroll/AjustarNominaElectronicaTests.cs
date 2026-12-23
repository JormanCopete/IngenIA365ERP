using System.Text.Json.Nodes;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Application.Tests.Payroll.Common;
using IngenIA365ERP.Domain.Enums.Payroll;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>Feature 010, US6 (FR-030): un mes aceptado que cambia se corrige con nota, y el original rige hasta que la DIAN acepta la nota.</summary>
public class AjustarNominaElectronicaTests
{
    private readonly TransmisionDePrueba _t = new();

    private Task<Result<ElectronicPayrollAdjustmentDto>> AjustarAsync(Guid documento) =>
        new AdjustElectronicPayrollCommandHandler(_t.P.D.Db, _t.P.Loader, _t.P.D.Clock, _t.P.D.User, _t.P.D.AuditEmitter)
            .Handle(new AdjustElectronicPayrollCommand(documento), CancellationToken.None);

    private async Task<Domain.Entities.Payroll.Transactions.ElectronicPayrollDocument> AceptadoAsync()
    {
        await _t.EnColaAsync();
        await _t.ProcesarAsync();
        _t.Doc.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        return _t.Doc;
    }

    private void PagarPrima() =>
        _t.P.Pagar(_t.P.Especial(PayrollRunKind.ServiceBonus, new DateOnly(2026, 12, 20), _t.P.Ana, new NominaTestData.Linea("PRIMA", ConceptNature.Earning, 1_000_000m, 180m)),
            _t.P.Ana, new DateTime(2026, 12, 18, 15, 0, 0));

    private void RetirarPagos()
    {
        foreach (var p in _t.P.D.Db.PayrollPayments) p.IsReverted = true;
        _t.P.D.Db.SaveChanges();
    }

    [Fact]
    public async Task Un_pago_posterior_se_corrige_con_una_nota_que_reemplaza()
    {
        var original = await AceptadoAsync();
        PagarPrima();
        (await _t.P.FilaDelMesAsync(_t.P.Ana)).State.Should().Be(ElectronicPayrollRowState.NeedsAdjustment);

        var r = await AjustarAsync(original.PublicId);

        r.Value.NoteType.Should().Be(AdjustmentNoteType.Replace);
        _t.Conecta.Entregas.Should().ContainSingle("crear la nota no la transmite");
        original.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);

        (await _t.TransmitirAsync()).Value.Queued.Should().Be(1);
        (await _t.ProcesarAsync()).Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);

        var e = _t.Conecta.Entregas.Last();
        e.Ruta.Should().Be("/v1/payroll-adjustments");
        var cuerpo = JsonNode.Parse(e.Cuerpo)!;
        cuerpo["prefix"]!.GetValue<string>().Should().Be("NAJ");
        cuerpo["noteType"]!.GetValue<string>().Should().Be("1");
        cuerpo["predecessor"]!["number"]!.GetValue<string>().Should().Be("NOM1");
        cuerpo["predecessor"]!["cune"]!.GetValue<string>().Should().Be(original.Cune);
        cuerpo["predecessor"]!["issueDate"]!.GetValue<string>().Should().Be("2027-01-04");
        ConectaDeNomina.Contenido(cuerpo["replacement"]!).Earnings.Total().Should().Be(3_000_000m);

        original.Status.Should().Be(ElectronicPayrollDocumentStatus.Superseded);
        original.ReplacedByDocumentId.Should().Be(_t.Doc.Id);
        (await _t.P.FilaDelMesAsync(_t.P.Ana)).Should().BeEquivalentTo(new { State = ElectronicPayrollRowState.Accepted, TotalAccrued = 3_000_000m });
    }

    [Fact]
    public async Task Sin_pagos_en_el_mes_la_nota_elimina_y_no_lleva_trabajador_ni_valores()
    {
        var original = await AceptadoAsync();
        RetirarPagos();

        (await AjustarAsync(original.PublicId)).Value.NoteType.Should().Be(AdjustmentNoteType.Eliminate);
        (await _t.TransmitirAsync()).Value.Queued.Should().Be(1);
        await _t.ProcesarAsync();

        var cuerpo = JsonNode.Parse(_t.Conecta.Entregas.Last().Cuerpo)!;
        cuerpo["noteType"]!.GetValue<string>().Should().Be("2");
        cuerpo["replacement"].Should().BeNull();
        original.Status.Should().Be(ElectronicPayrollDocumentStatus.Superseded);
        ElectronicPayrollLifecycle.Current(_t.P.D.Db.ElectronicPayrollDocuments.ToList()).Should().BeNull();
        (await AjustarAsync(_t.Doc.PublicId)).Error.Code.Should().Be("Payroll.ElectronicPayroll.NotAccepted", "una eliminación no se ajusta");
    }

    [Fact]
    public async Task Una_nota_aceptada_se_ajusta_con_otra()
    {
        var original = await AceptadoAsync();
        PagarPrima();
        await AjustarAsync(original.PublicId);
        await _t.TransmitirAsync();
        await _t.ProcesarAsync();
        var primera = _t.Doc;
        RetirarPagos();

        (await AjustarAsync(primera.PublicId)).Value.NoteType.Should().Be(AdjustmentNoteType.Eliminate);
        await _t.TransmitirAsync();
        await _t.ProcesarAsync();

        JsonNode.Parse(_t.Conecta.Entregas.Last().Cuerpo)!["predecessor"]!["number"]!.GetValue<string>().Should().Be(primera.Number);
        primera.Status.Should().Be(ElectronicPayrollDocumentStatus.Superseded);
    }

    [Fact]
    public async Task Una_nota_rechazada_deja_rigiendo_al_original_y_muestra_el_motivo()
    {
        var original = await AceptadoAsync();
        PagarPrima();
        await AjustarAsync(original.PublicId);
        _t.Conecta.EstadoFinal = "Rejected";
        _t.Conecta.MensajeDian = "Regla de prueba";
        await _t.TransmitirAsync();
        await _t.ProcesarAsync();

        original.Status.Should().Be(ElectronicPayrollDocumentStatus.Accepted);
        var fila = await _t.P.FilaDelMesAsync(_t.P.Ana);
        fila.State.Should().Be(ElectronicPayrollRowState.NeedsAdjustment);
        fila.DocumentPublicId.Should().Be(original.PublicId);
        fila.Issues.Should().Contain(i => i.Message.Contains("Regla de prueba"));
        (await AjustarAsync(original.PublicId)).IsSuccess.Should().BeTrue("la rechazada no impide otra");
    }

    [Fact]
    public async Task No_se_ajusta_lo_que_no_cambio_ni_lo_no_aceptado_ni_dos_veces()
    {
        await _t.P.GenerarAsync();
        (await AjustarAsync(_t.Doc.PublicId)).Error.Code.Should().Be("Payroll.ElectronicPayroll.NotAccepted");
        (await AjustarAsync(Guid.NewGuid())).Error.Code.Should().Be("Payroll.ElectronicPayroll.Document.NotFound");

        await _t.TransmitirAsync();
        await _t.ProcesarAsync();
        var original = _t.Doc;
        (await AjustarAsync(original.PublicId)).Error.Code.Should().Be("Payroll.ElectronicPayroll.NoChange");

        PagarPrima();
        (await AjustarAsync(original.PublicId)).IsSuccess.Should().BeTrue();
        (await AjustarAsync(original.PublicId)).Error.Code.Should().Be("Payroll.ElectronicPayroll.AdjustmentPending");
    }

    [Fact]
    public async Task Con_datos_por_corregir_no_se_crea_la_nota()
    {
        var original = await AceptadoAsync();
        PagarPrima();
        _t.P.Ana.WorkMunicipalityDaneCode = null;
        _t.P.D.Db.SaveChanges();

        (await AjustarAsync(original.PublicId)).Error.Code.Should().Be("Payroll.ElectronicPayroll.Blocked");
        _t.P.D.Db.ElectronicPayrollDocuments.Should().ContainSingle();
    }
}
