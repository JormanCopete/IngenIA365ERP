using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Lending.Consultas;
using IngenIA365ERP.Application.Accounting.Lending.Contabilizacion;
using IngenIA365ERP.Application.Accounting.Lending.Lotes;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Lending;

/// <summary>
/// Feature 039 (B2): el comprobante de los movimientos del estado de cuenta. Los hechos se contabilizan con los consumidores de verdad: uno por
/// operación, el resumido de la causación (varios créditos en un comprobante), los que no llevan comprobante, los pendientes y los rechazados.
/// </summary>
public class MovementVouchersQueriesTests
{
    private readonly EscenarioContableDeCartera E = new();
    private readonly IPermissionChecker _permisos = Substitute.For<IPermissionChecker>();

    public MovementVouchersQueriesTests() => _permisos.HasPermissionAsync("Accounting.Reports.View", Arg.Any<CancellationToken>()).Returns(true);

    private async Task<IReadOnlyList<MovementVoucherDto>> ConsultarAsync(params Guid[] mensajes)
    {
        var r = await new GetMovementVouchersQueryHandler(E.D.Db, E.D.Alcance, _permisos).Handle(new GetMovementVouchersQuery(mensajes), default);
        r.IsSuccess.Should().BeTrue();
        return r.Value;
    }

    private Task<Result<MovementVoucherDetailDto>> DetalleAsync(Guid documento, string? producto = null, Guid? persona = null, bool? soloSuyas = null, int tamano = 50) =>
        new GetMovementVoucherDetailQueryHandler(E.D.Db, E.D.Alcance).Handle(
            new GetMovementVoucherDetailQuery(documento, producto, persona, soloSuyas, new PageRequest(1, tamano)), default);

    private async Task<IReadOnlyList<MensajeEntrante>> ContabilizarAsync(string caso)
    {
        var unidad = EscenarioContableDeCartera.UnidadDe(caso);
        E.Emitir(unidad);
        var r = await E.PorUnidad().Handle(new PostLendingFactsCommand(unidad.Select(m => m.MessageId).ToList(), null), default);
        r.Value.Should().BeOfType<ResultadoDeConsumo.Processed>();
        E.D.Db.ChangeTracker.Clear();
        return unidad;
    }

    private async Task<AccountingDocument> CausacionResumidaAsync()
    {
        var lote = E.Lote();
        var unidades = new[] { "03-causacion-del-dia", "25-mora-causada", "26-seguro-causado-con-la-aseguradora" }
            .Select(c => EscenarioContableDeCartera.Copia(EscenarioContableDeCartera.UnidadDe(c))).ToList();
        foreach (var u in unidades) E.Emitir(u, DeliveryStatus.InBatch, lote, EscenarioContableDeCartera.Horario(u[0].Type));
        var r = await E.Resumido().Handle(new PostLendingSummaryGroupCommand(lote.PublicId, "2026-11-14|CA",
            unidades.SelectMany(u => u).Select(m => m.MessageId).ToList()), default);
        r.IsSuccess.Should().BeTrue();
        E.D.Db.ChangeTracker.Clear();
        return await E.D.Db.AccountingDocuments.AsNoTracking().Include(d => d.VoucherType).SingleAsync();
    }

    private void Limitar(params int[] sucursales) => E.D.Alcance.ObtenerAsync(Arg.Any<CancellationToken>())
        .Returns(Task.FromResult(AlcanceDeSucursales.Limitado(sucursales, null)));

    [Fact]
    public async Task Todos_los_hechos_de_una_operacion_dicen_su_mismo_comprobante()
    {
        var unidad = await ContabilizarAsync("04-pago-por-caja-con-anticipo");
        var documento = await E.D.Db.AccountingDocuments.AsNoTracking().Include(d => d.VoucherType).SingleAsync();

        var r = await ConsultarAsync(unidad.Select(m => m.MessageId).ToArray());

        r.Should().HaveCount(unidad.Count).And.OnlyContain(c => c.State == MovementVoucherState.Posted && c.DocumentPublicId == documento.PublicId
            && c.Number == $"{documento.VoucherType!.Code}-{documento.Number}" && c.Date == documento.Date && c.DocumentStatus == documento.Status && c.CanOpen);
    }

    [Fact]
    public async Task El_reverso_dice_el_suyo_y_no_el_del_pago()
    {
        var reverso = await ContabilizarAsync("07-reverso-de-pago-que-restituye-en-C");
        var original = await ContabilizarAsync("01-desembolso-por-transferencia");

        var r = await ConsultarAsync(reverso[0].MessageId, original[0].MessageId);

        r.Select(c => c.DocumentPublicId).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task La_causacion_masiva_dice_el_mismo_comprobante_a_cada_credito()
    {
        var documento = await CausacionResumidaAsync();
        var mensajes = await E.D.Db.LendingPostings.AsNoTracking().Select(p => p.MessagePublicId).ToArrayAsync();

        var r = await ConsultarAsync(mensajes);

        r.Should().HaveCount(3).And.OnlyContain(c => c.DocumentPublicId == documento.PublicId);
    }

    [Theory]
    [InlineData(DeliveryStatus.Pending, MovementVoucherState.Pending, null)]
    [InlineData(DeliveryStatus.InBatch, MovementVoucherState.Pending, null)]
    [InlineData(DeliveryStatus.Rejected, MovementVoucherState.Pending, "Rejected")]
    [InlineData(DeliveryStatus.ValidationFailed, MovementVoucherState.Pending, "Rejected")]
    [InlineData(DeliveryStatus.NotApplicable, MovementVoucherState.NotApplicable, "NotSent")]
    public async Task Lo_que_Contabilidad_no_ha_tomado_lo_dice_la_entrega(DeliveryStatus entrega, MovementVoucherState estado, string? motivo)
    {
        var unidad = EscenarioContableDeCartera.UnidadDe("01-desembolso-por-transferencia");
        E.Emitir(unidad, entrega);

        var c = (await ConsultarAsync(unidad[0].MessageId)).Single();

        c.Should().Be(new MovementVoucherDto(unidad[0].MessageId, estado, Reason: motivo));
    }

    [Theory]
    [InlineData(LendingPosting.SinComprobanteInformativo)]
    [InlineData(LendingPosting.SinComprobanteValorCero)]
    [InlineData(LendingPosting.SinComprobanteMismasCuentas)]
    public async Task Lo_que_no_lleva_comprobante_dice_por_que(string motivo)
    {
        var mensaje = Guid.NewGuid();
        E.D.Db.LendingPostings.Add(new LendingPosting { MessagePublicId = mensaje, MessageType = "X", SourceModule = "CAR", NoVoucherReason = motivo, CreatedBy = "test" });
        await E.D.Db.SaveChangesAsync();

        (await ConsultarAsync(mensaje)).Single().Should().Be(new MovementVoucherDto(mensaje, MovementVoucherState.NotApplicable, Reason: motivo));
    }

    [Fact]
    public async Task Un_mensaje_que_no_existe_no_sale() => (await ConsultarAsync(Guid.NewGuid())).Should().BeEmpty();

    [Fact]
    public async Task Sin_permiso_contable_se_ve_el_numero_pero_no_se_puede_abrir()
    {
        var unidad = await ContabilizarAsync("01-desembolso-por-transferencia");
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var c = (await ConsultarAsync(unidad[0].MessageId)).Single();

        c.Number.Should().NotBeNull();
        c.CanOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Fuera_del_alcance_de_sucursal_no_se_abre_y_el_detalle_no_existe()
    {
        var unidad = await ContabilizarAsync("01-desembolso-por-transferencia");
        Limitar(-1);

        var c = (await ConsultarAsync(unidad[0].MessageId)).Single();

        c.CanOpen.Should().BeFalse();
        (await DetalleAsync(c.DocumentPublicId!.Value)).Error.Code.Should().Be("Accounting.Document.NotFound");

        Limitar(await E.D.Db.JournalEntries.Select(e => e.BranchId).FirstAsync());
        (await ConsultarAsync(unidad[0].MessageId)).Single().CanOpen.Should().BeTrue();
    }

    [Fact]
    public async Task En_el_masivo_se_ven_primero_solo_las_lineas_del_credito_y_se_pueden_ver_todas()
    {
        var documento = await CausacionResumidaAsync();

        var suyas = (await DetalleAsync(documento.PublicId, "000124")).Value;

        suyas.OnlyOwn.Should().BeTrue();
        suyas.OwnBy.Should().Be("Product");
        suyas.Lines.Items.Should().HaveCount(suyas.OwnLines).And.OnlyContain(l => l.IsOwn && l.CrossDocument!.EndsWith("000124"));
        suyas.AllLines.Should().BeGreaterThan(suyas.OwnLines);

        var todas = (await DetalleAsync(documento.PublicId, "000124", soloSuyas: false)).Value;

        todas.Lines.TotalCount.Should().Be(suyas.AllLines);
        todas.Lines.Items.Count(l => l.IsOwn).Should().Be(suyas.OwnLines);
        todas.Debit.Should().Be(todas.Credit).And.Be(documento.TotalDebit);
    }

    [Fact]
    public async Task Sin_el_numero_del_producto_se_reconocen_por_el_tercero()
    {
        await ContabilizarAsync("01-desembolso-por-transferencia");
        var linea = await E.D.Db.JournalEntries.AsNoTracking().Include(e => e.Person).Include(e => e.Document).FirstAsync(e => e.PersonId != null);

        var r = (await DetalleAsync(linea.Document!.PublicId, "no-esta", linea.Person!.PublicId)).Value;

        r.OwnBy.Should().Be("Person");
        r.Lines.Items.Should().OnlyContain(l => l.IsOwn && l.ThirdPartyDocument == linea.Person.TaxId);
    }

    [Fact]
    public async Task Si_ninguna_linea_es_suya_se_ven_todas_por_paginas()
    {
        var documento = await CausacionResumidaAsync();

        var r = (await DetalleAsync(documento.PublicId, "no-esta", Guid.NewGuid(), tamano: 1)).Value;

        r.OwnBy.Should().BeNull();
        r.OnlyOwn.Should().BeFalse();
        r.Lines.TotalCount.Should().Be(r.AllLines);
        r.Debit.Should().Be(documento.TotalDebit, "los totales son de todas las líneas, no de la página");
    }

    [Fact]
    public void No_se_consultan_mas_de_mil_de_una_vez()
    {
        var v = new GetMovementVouchersQueryValidator();
        v.Validate(new GetMovementVouchersQuery(Enumerable.Range(0, 1000).Select(_ => Guid.NewGuid()).ToList())).IsValid.Should().BeTrue();
        v.Validate(new GetMovementVouchersQuery(Enumerable.Range(0, 1001).Select(_ => Guid.NewGuid()).ToList())).IsValid.Should().BeFalse();
    }

    // ---------------------------------------------------------------------------- la columna en el Excel de movimientos --

    [Fact]
    public async Task El_Excel_de_movimientos_dice_el_comprobante_de_cada_fila_junto_al_recibo()
    {
        Guid contabilizado = Guid.NewGuid(), anulado = Guid.NewGuid(), pendiente = Guid.NewGuid(), rechazado = Guid.NewGuid(), noPasa = Guid.NewGuid();
        var sender = Substitute.For<MediatR.ISender>();
        sender.Send(Arg.Any<GetMovementVouchersQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<MovementVoucherDto>>(
        [
            new(contabilizado, MovementVoucherState.Posted, Guid.NewGuid(), "RC-15", DocumentStatus: Domain.Enums.Accounting.DocumentStatus.Posted),
            new(anulado, MovementVoucherState.Posted, Guid.NewGuid(), "RC-16", DocumentStatus: Domain.Enums.Accounting.DocumentStatus.Reversed),
            new(pendiente, MovementVoucherState.Pending),
            new(rechazado, MovementVoucherState.Pending, Reason: "Rejected"),
            new(noPasa, MovementVoucherState.NotApplicable, Reason: "NotSent"),
        ]));
        var tabla = Movimientos([contabilizado, anulado, pendiente, rechazado, noPasa, null]);

        var r = await ColumnaDeComprobanteEnInforme.AgregarAsync(tabla, "_mensaje", "Recibo", sender, default);

        var exportada = r.Value.SinOcultas();
        exportada.Columnas.Select(c => c.Nombre).Should().ContainInConsecutiveOrder("Recibo", "Comprobante", "Mensaje");
        var lugar = exportada.Columnas.ToList().FindIndex(c => c.Nombre == "Comprobante");
        exportada.Filas.Select(f => f.Valores[lugar]).Should().Equal("RC-15", "RC-16 (anulado)", "Pendiente", "Pendiente (rechazado)", "No aplica", "No aplica");
        exportada.Filas.Should().OnlyContain(f => f.Valores.Count == exportada.Columnas.Count);
    }

    [Fact]
    public async Task El_Excel_de_un_credito_largo_pregunta_de_a_mil()
    {
        var sender = Substitute.For<MediatR.ISender>();
        sender.Send(Arg.Any<GetMovementVouchersQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<MovementVoucherDto>>([]));

        await ColumnaDeComprobanteEnInforme.AgregarAsync(Movimientos([.. Enumerable.Range(0, 1500).Select(_ => (Guid?)Guid.NewGuid())]), "_mensaje", "Recibo", sender, default);

        await sender.Received(2).Send(Arg.Is<GetMovementVouchersQuery>(q => q.MessagePublicIds.Count <= GetMovementVouchersQuery.MaximoDeMensajes), Arg.Any<CancellationToken>());
    }

    /// <summary>La tabla con las columnas de verdad del informe, para que un cambio en ellas se note aquí.</summary>
    private static Application.Common.Reports.TablaExportable Movimientos(IReadOnlyList<Guid?> mensajes)
    {
        var columnas = Application.Lending.Reports.Vistas.TransactionsReportQueryHandler.Columnas;
        return new("Movimientos", string.Empty, columnas,
            mensajes.Select(m => new Application.Common.Reports.FilaExportable(columnas.Select(c => (object?)(c.Clave == "_mensaje" ? m?.ToString() : c.Nombre)).ToList())).ToList(),
            null, []);
    }
}
