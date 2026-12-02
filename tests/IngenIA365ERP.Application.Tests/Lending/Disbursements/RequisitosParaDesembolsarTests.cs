using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Configuration;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Lending.Disbursements.PromissoryNotes;
using IngenIA365ERP.Domain.Entities.Lending.Origination;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Lending.Disbursements;

/// <summary>
/// 2026-12-02 (pedido del dueño tras el primer desembolso de COOFLOPAL): la solicitud dice desde el borrador qué exige la línea para desembolsar y,
/// aprobada, qué falta, con las mismas reglas que el desembolso (<see cref="GarantiasExigidas"/>); el pagaré que se firma en papel (generado por el
/// sistema o físico) se marca firmado sin escanearlo y eso basta para desembolsar.
/// </summary>
public sealed class RequisitosParaDesembolsarTests : IAsyncLifetime
{
    private DesembolsoDePrueba _d = null!;

    public async Task InitializeAsync() => _d = await DesembolsoDePrueba.CrearAsync();

    public Task DisposeAsync()
    {
        _d.Dispose();
        return Task.CompletedTask;
    }

    private async Task<DisbursementRequirementsDto> RequisitosAsync(Guid solicitud)
    {
        var r = await new GetDisbursementRequirementsQueryHandler(_d.Db, _d.G.Alcance, _d.G.Auditoria, _d.O.Guardia(), _d.G.Reloj)
            .Handle(new GetDisbursementRequirementsQuery(solicitud), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : string.Empty);
        return r.Value;
    }

    private Task<Result<PromissoryNoteDto>> MarcarFirmadoAsync(Guid pagare, DateOnly firmadoEl) =>
        new MarkPromissoryNoteSignedCommandHandler(_d.Db, _d.G.Alcance, _d.G.Auditoria, _d.G.Reloj)
            .Handle(new MarkPromissoryNoteSignedCommand(pagare, firmadoEl) { OperationKey = Guid.NewGuid() }, default);

    private async Task<PromissoryNote> PagareAsync(Guid solicitud, PromissoryNoteKind forma = PromissoryNoteKind.Physical)
    {
        var s = await _d.Db.CreditApplications.AsNoTracking().SingleAsync(a => a.PublicId == solicitud);
        var p = new PromissoryNote
        {
            Kind = forma, ApplicationId = s.Id, IssuedOn = DesembolsoDePrueba.Hoy, Status = PromissoryNoteStatus.Created, Number = s.Number,
            CustodianChannelCode = forma == PromissoryNoteKind.Dematerialized ? "SIMULADO" : null, CreatedBy = "test",
        };
        _d.Db.PromissoryNotes.Add(p);
        await _d.Db.SaveChangesAsync();
        _d.Db.ChangeTracker.Clear();
        return p;
    }

    [Fact]
    public async Task Sin_regla_de_garantias_no_exige_nada_y_esta_listo()
    {
        var s = await _d.AprobadaAsync();

        var r = await RequisitosAsync(s.PublicId);

        (r.Required.Count, r.Pending.Count, r.Shortfalls.Count, r.Ready).Should().Be((0, 0, 0, true));
    }

    [Fact]
    public async Task Dice_que_exige_el_pagare_y_que_falta_hasta_marcarlo_firmado_y_entonces_desembolsa()
    {
        var s = await _d.AprobadaAsync();
        await _d.VersionDesdeMananaAsync(new CollateralRuleInput(AmountFrom: 1m, PromissoryNoteKind: PromissoryNoteKind.Physical));

        var sinPagare = await RequisitosAsync(s.PublicId);
        sinPagare.Required.Should().Equal("pagaré físico firmado o en custodia");
        sinPagare.Ready.Should().BeFalse();
        sinPagare.Pending.Should().ContainSingle().Which.Reason.Should().StartWith("falta el pagaré");

        var pagare = await PagareAsync(s.PublicId);
        var sinFirma = await RequisitosAsync(s.PublicId);
        sinFirma.Pending.Should().ContainSingle().Which.Reason.Should().Contain($"No. {pagare.Number}").And.Contain("creado y sin firmar");
        // El desembolso dice lo mismo: el detalle va en data.pending del error.
        var bloqueado = await _d.DesembolsarAsync(_d.Entrada(s));
        bloqueado.Error.Code.Should().Be(ErroresDeDesembolso.CodigoGarantiasPendientes);
        bloqueado.Error.Message.Should().Contain("creado y sin firmar");

        var firmado = await MarcarFirmadoAsync(pagare.PublicId, _d.G.HoyLocal);
        firmado.IsSuccess.Should().BeTrue(firmado.IsFailure ? $"{firmado.Error.Code}: {firmado.Error.Message}" : string.Empty);
        (firmado.Value.Status, firmado.Value.Perfected).Should().Be(("Signed", true));
        _d.Db.ChangeTracker.Clear();

        var listo = await RequisitosAsync(s.PublicId);
        (listo.Pending.Count, listo.Ready).Should().Be((0, true));
        listo.Required.Should().Equal("pagaré físico firmado o en custodia");
        await _d.DesembolsadoAsync(_d.Entrada(s));
    }

    [Fact]
    public async Task Desde_el_borrador_dice_lo_que_exige_la_linea()
    {
        await _d.VersionDesdeMananaAsync(new CollateralRuleInput(AmountFrom: 1m, CoDebtors: 1, PromissoryNoteKind: PromissoryNoteKind.Physical));
        var borrador = await _d.O.BorradorAsync();

        var r = await RequisitosAsync(borrador.PublicId);

        r.Required.Should().Equal("pagaré físico firmado o en custodia", "1 codeudor");
        r.Shortfalls.Should().ContainSingle().Which.Should().Contain("1 codeudores");
    }

    [Fact]
    public async Task Con_la_linea_que_exige_el_generado_por_el_sistema_el_fisico_no_sirve_y_marcar_firmado_el_generado_basta()
    {
        var s = await _d.AprobadaAsync();
        await _d.VersionDesdeMananaAsync(new CollateralRuleInput(AmountFrom: 1m, PromissoryNoteKind: PromissoryNoteKind.SystemGenerated));
        var fisico = await PagareAsync(s.PublicId);
        (await MarcarFirmadoAsync(fisico.PublicId, _d.G.HoyLocal)).IsSuccess.Should().BeTrue();
        _d.Db.ChangeTracker.Clear();

        var conElFisico = await RequisitosAsync(s.PublicId);
        conElFisico.Required.Should().Equal("pagaré generado por el sistema y marcado firmado");
        conElFisico.Pending.Should().ContainSingle().Which.Reason.Should()
            .Be("falta el pagaré generado por el sistema: el que tiene la solicitud es físico; anúlelo y genere el pagaré con los documentos para firma de la solicitud");

        var generado = await PagareAsync(s.PublicId, PromissoryNoteKind.SystemGenerated);
        (await RequisitosAsync(s.PublicId)).Pending.Should().ContainSingle().Which.Reason.Should().Contain("generado y sin firmar");

        var firmado = await MarcarFirmadoAsync(generado.PublicId, _d.G.HoyLocal);
        firmado.IsSuccess.Should().BeTrue(firmado.IsFailure ? $"{firmado.Error.Code}: {firmado.Error.Message}" : string.Empty);
        (firmado.Value.Form, firmado.Value.Status, firmado.Value.Perfected).Should().Be(("SystemGenerated", "Signed", true));
        _d.Db.ChangeTracker.Clear();

        (await RequisitosAsync(s.PublicId)).Ready.Should().BeTrue();
        await _d.DesembolsadoAsync(_d.Entrada(s));
    }

    [Fact]
    public async Task Marcar_firmado_solo_un_fisico_sin_firmar_y_con_una_fecha_posible()
    {
        var s = await _d.AprobadaAsync();
        var desmaterializado = await PagareAsync(s.PublicId, PromissoryNoteKind.Dematerialized);
        var fisico = await PagareAsync(s.PublicId);

        (await MarcarFirmadoAsync(desmaterializado.PublicId, _d.G.HoyLocal)).Error.Code.Should().Be(ErroresDePagare.CodigoEstadoInvalido);
        (await MarcarFirmadoAsync(fisico.PublicId, _d.G.HoyLocal.AddDays(1))).Error.Message.Should().Contain("futura");
        (await MarcarFirmadoAsync(fisico.PublicId, DesembolsoDePrueba.Hoy.AddDays(-1))).Error.Message.Should().Contain("anterior a la emisión");
        _d.Db.ChangeTracker.Clear();

        (await MarcarFirmadoAsync(fisico.PublicId, _d.G.HoyLocal)).IsSuccess.Should().BeTrue();
        _d.Db.ChangeTracker.Clear();
        (await MarcarFirmadoAsync(fisico.PublicId, _d.G.HoyLocal)).Error.Code.Should().Be(ErroresDePagare.CodigoEstadoInvalido, "ya está firmado");
        (await _d.Db.PromissoryNotes.AsNoTracking().SingleAsync(p => p.Id == fisico.Id)).SignedAt.Should().NotBeNull();
    }
}
