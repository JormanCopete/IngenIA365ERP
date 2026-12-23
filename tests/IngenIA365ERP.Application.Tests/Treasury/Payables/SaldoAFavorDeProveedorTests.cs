using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Tests.Receipts;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Payables;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Treasury;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Treasury.Payables;

/// <summary>
/// Feature 039: el saldo a favor que deja la nota crédito de una factura anterior. Los números son los del caso del dueño: 74.653,20 de una línea devuelta entera
/// y 20.760,30 de dos unidades de otra; juntas, 95.413,50. (nuevo)
/// </summary>
public class SaldoAFavorDeProveedorTests
{
    private const decimal NotaTotal = 74_653.20m;
    private const decimal NotaParcial = 20_760.30m;

    private readonly EscenarioDeTesoreria _t = new();

    private AuditoriaDeTesoreria Auditoria => new(_t.E.Servicios, NullLogger<AuditoriaDeTesoreria>.Instance);

    private ApplySupplierCreditCommandHandler Aplicar() =>
        new(_t.E.Db, _t.Deuda, _t.E.Actor, _t.Cerrojo, _t.Motor, _t.Validador, _t.Parametros, _t.Emision, Auditoria, _t.E.Reloj);

    private ReverseSupplierCreditApplicationCommandHandler Retirar() =>
        new(_t.E.Db, _t.E.Actor, _t.Cerrojo, _t.Motor, _t.Validador, _t.Parametros, _t.Emision, Auditoria, _t.E.Reloj);

    private SaldosAFavorDeProveedor Puerto => new(_t.E.Db, _t.Cerrojo);

    private async Task<ResultadoDeConsumo> RecibirAsync(object contenido, string tipo)
    {
        var id = _t.Mensaje(contenido, tipo, 1, _t.Beneficiaria.PublicId);
        return (await new ConsumeSupplierInvoiceMessageCommandHandler(_t.E.Db, _t.Entrantes, _t.Numerador, _t.Validador, _t.Parametros, _t.Motor, _t.E.Reloj, _t.Cerrojo, _t.Deuda)
            .Handle(new ConsumeSupplierInvoiceMessageCommand([id]), default)).Value;
    }

    private async Task<SupplierCredit> NotaAsync(string factura, decimal neto, string numero = "NP-1")
    {
        var nota = new NotaDeProveedorPorPagarV1
        {
            NotePublicId = Guid.NewGuid(), NoteNumber = numero, Kind = ClasesDeNotaPorPagar.Credito, InvoicePublicId = Guid.NewGuid(), InvoiceNumber = factura,
            InvoiceCrossNumber = factura, IsPriorInvoice = true, SupplierDocumentNumber = "NC-9", SupplierPersonPublicId = _t.Beneficiaria.PublicId,
            IssueDate = EscenarioDeRecaudo.Hoy, Total = neto, AmountDue = neto,
        };
        (await RecibirAsync(nota, NotaDeProveedorPorPagarV1.Type)).Should().BeOfType<ResultadoDeConsumo.Processed>();
        return await _t.E.Db.SupplierCredits.SingleAsync(c => c.NotePublicId == nota.NotePublicId);
    }

    /// <summary>La factura nueva del mismo proveedor, ya en la bandeja.</summary>
    private async Task<PaymentOrder> FacturaNuevaAsync(decimal neto)
    {
        var f = new FacturaDeProveedorPorPagarV1
        {
            InvoicePublicId = Guid.NewGuid(), InvoiceNumber = $"FP-{Guid.NewGuid():N}"[..8], SupplierDocumentNumber = "FE-200", SupplierPersonPublicId = _t.Beneficiaria.PublicId,
            IssueDate = EscenarioDeRecaudo.Hoy, DueDate = EscenarioDeRecaudo.Hoy.AddDays(30), Total = neto, AmountDue = neto,
        };
        await RecibirAsync(f, FacturaDeProveedorPorPagarV1.Type);
        return await _t.E.Db.PaymentOrders.SingleAsync(o => o.OriginOrderPublicId == f.InvoicePublicId);
    }

    private void EnLibros(string cruce, decimal pendiente) =>
        _t.Contabilidad.PendienteDelCruceAsync(_t.Beneficiaria.PublicId, cruce, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(pendiente);

    private Task<Result<SupplierCreditDto>> UsarAsync(SupplierCredit c, decimal valor, PaymentOrder? orden = null, string? cruce = null)
    {
        _t.E.Como(_t.E.Cajera);
        return Aplicar().Handle(new ApplySupplierCreditCommand(c.PublicId, valor, orden?.PublicId, cruce) { OperationKey = Guid.NewGuid() }, default);
    }

    private Task<Result<SupplierCreditDto>> RetirarAsync(Guid aplicacion) =>
        Retirar().Handle(new ReverseSupplierCreditApplicationCommand(aplicacion, "Se aplicó a otra factura") { OperationKey = Guid.NewGuid() }, default);

    private static void Bien(Result r) => r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);

    [Fact]
    public async Task La_nota_de_una_factura_anterior_ya_pagada_es_toda_saldo_a_favor()
    {
        await NotaAsync("A-100", NotaTotal, "NP-1");
        await NotaAsync("A-101", NotaParcial, "NP-2");

        var lista = (await new ListSupplierCreditsQueryHandler(_t.E.Db).Handle(new ListSupplierCreditsQuery(_t.Beneficiaria.PublicId, true, new PageRequest()), default)).Value;
        lista.Items.Sum(c => c.Available).Should().Be(95_413.50m);
        lista.Items.Should().OnlyContain(c => c.IsPriorInvoice);
    }

    [Fact]
    public async Task Si_la_factura_anterior_aun_se_debe_en_contabilidad_solo_el_exceso_es_saldo_a_favor()
    {
        EnLibros("A-100", 50_000m);
        var c = await NotaAsync("A-100", NotaTotal);
        (c.AbsorbedAmount, c.OriginalAmount).Should().Be((50_000m, 24_653.20m));

        // Una segunda nota de la misma factura ya no encuentra deuda: lo que bajó la primera no se cuenta dos veces.
        var otra = await NotaAsync("A-100", 1_000m, "NP-3");
        (otra.AbsorbedAmount, otra.OriginalAmount).Should().Be((0m, 1_000m));
    }

    [Fact]
    public async Task La_cuenta_por_pagar_que_bajo_la_nota_no_se_programa_por_su_valor_viejo_aunque_contabilidad_no_la_tenga()
    {
        EnLibros("A-100", 100_000m);
        await NotaAsync("A-100", NotaTotal);
        _t.Contabilidad.CuentasPorPagarAsync(Arg.Any<FiltroDeCuentasPorPagar>(), Arg.Any<CancellationToken>())
            .Returns([new CuentaPorPagarDto(Guid.NewGuid(), _t.Beneficiaria.PublicId, "A-100", EscenarioDeRecaudo.Hoy, 100_000m)]);

        (await _t.Deuda.CuentasPorPagarAsync(new FiltroDeCuentasPorPagar(_t.Beneficiaria.PublicId, null), default)).Should().ContainSingle().Which.Pending.Should().Be(25_346.80m);
    }

    [Fact]
    public async Task Se_aplica_en_parte_y_despues_el_resto_y_la_orden_queda_por_lo_que_falta()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        var orden = await FacturaNuevaAsync(200_000m);

        var primera = await UsarAsync(c, 50_000m, orden);
        Bien(primera);
        (primera.Value.Used, primera.Value.Available).Should().Be((50_000m, 24_653.20m));
        orden.NetAmount.Should().Be(150_000m);

        Bien(await UsarAsync(c, 24_653.20m, orden));
        orden.NetAmount.Should().Be(125_346.80m);
        (await UsarAsync(c, 0.01m, orden)).Error.Code.Should().Be("Treasury.SupplierCredit.OverAvailable");
        _t.E.Db.SupplierCreditApplications.Should().HaveCount(2);
    }

    [Fact]
    public async Task El_hecho_mueve_el_cruce_del_saldo_a_la_factura_que_se_paga_sin_cambiar_lo_que_se_debe()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        Bien(await UsarAsync(c, 50_000m, await FacturaNuevaAsync(200_000m)));

        var mensaje = await _t.E.Db.IntegrationMessages.SingleAsync(m => m.Type == SaldoAFavorDeProveedorAplicadoV1.Type);
        using var json = JsonDocument.Parse(mensaje.PayloadJson);
        var hecho = json.RootElement.Deserialize<SaldoAFavorDeProveedorAplicadoV1>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        (hecho.TargetCrossDocument, hecho.OriginCrossDocument, hecho.Amount, hecho.IsReversal).Should().Be(("FE-200", "A-100", 50_000m, false));
        hecho.Lines.Should().HaveCount(2).And.OnlyContain(l => l.Amount == 50_000m && l.Role == RolesDeTesoreriaT2.CuentasPorPagarProveedores);
    }

    [Fact]
    public async Task Cuando_cubre_toda_la_factura_la_orden_se_cierra_sin_giro_y_al_retirarlo_se_reabre()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        var orden = await FacturaNuevaAsync(60_000m);

        var r = await UsarAsync(c, 60_000m, orden);
        Bien(r);
        (orden.Status, orden.VoidRequested).Should().Be((PaymentOrderState.Voided, false));
        orden.VoidReason.Should().StartWith(OrdenesPorAjustar.MotivoSaldoEnCero);

        var retirada = await RetirarAsync(r.Value.Applications[0].PublicId);
        Bien(retirada);
        retirada.Value.Available.Should().Be(NotaTotal);
        orden.NetAmount.Should().Be(60_000m);
        orden.Status.Should().BeOneOf(PaymentOrderState.Ready, PaymentOrderState.Pending);
        _t.E.Db.IntegrationMessages.Count(m => m.Type == SaldoAFavorDeProveedorAplicadoV1.Type).Should().Be(2);
        (await RetirarAsync(r.Value.Applications[0].PublicId)).Error.Code.Should().Be("Treasury.SupplierCredit.AlreadyReversed");
    }

    [Fact]
    public async Task No_se_retira_si_el_pago_ya_salio()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        var orden = await FacturaNuevaAsync(200_000m);
        var r = await UsarAsync(c, 10_000m, orden);
        orden.Status = PaymentOrderState.Sent;
        await _t.E.Db.SaveChangesAsync();
        (await RetirarAsync(r.Value.Applications[0].PublicId)).Error.Code.Should().Be("Treasury.SupplierCredit.PaymentAlreadySent");
        (await UsarAsync(c, 10_000m, orden)).Error.Code.Should().Be("Treasury.SupplierCredit.OrderNotOpen");
    }

    [Fact]
    public async Task No_paga_facturas_de_otro_proveedor_ni_mas_de_lo_que_se_debe()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        var orden = await FacturaNuevaAsync(10_000m);
        (await UsarAsync(c, 10_000.01m, orden)).Error.Code.Should().Be("Treasury.SupplierCredit.OverPending");

        var otro = new Person { FirstName = "Otro", LastName = "Proveedor", TaxId = "3003", IdType = "C" };
        _t.E.Db.People.Add(otro);
        await _t.E.Db.SaveChangesAsync();
        orden = await _t.E.Db.PaymentOrders.SingleAsync(o => o.PublicId == orden.PublicId);
        orden.BeneficiaryPersonId = otro.Id;
        await _t.E.Db.SaveChangesAsync();
        (await UsarAsync(await _t.E.Db.SupplierCredits.SingleAsync(), 1_000m, orden)).Error.Code.Should().Be("Treasury.SupplierCredit.OtherSupplier");
    }

    [Fact]
    public async Task Paga_una_cuenta_por_pagar_contable_sin_orden_y_baja_lo_que_queda_por_programar()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        EnLibros("B-7", 80_000m);
        _t.Contabilidad.CuentasPorPagarAsync(Arg.Any<FiltroDeCuentasPorPagar>(), Arg.Any<CancellationToken>())
            .Returns([new CuentaPorPagarDto(Guid.NewGuid(), _t.Beneficiaria.PublicId, "B-7", EscenarioDeRecaudo.Hoy, 80_000m)]);

        Bien(await UsarAsync(c, 70_000m, cruce: "B-7"));
        (await _t.Deuda.PendienteAsync(_t.Beneficiaria.PublicId, "B-7", default)).Should().Be(10_000m);
        var fila = (await new ListPayablesQueryHandler(_t.E.Db, _t.Deuda).Handle(new ListPayablesQuery(), default)).Value.Single();
        (fila.Pending, fila.SupplierCreditAvailable).Should().Be((10_000m, 4_653.20m));
        (await UsarAsync(c, 4_653.20m, cruce: "B-7")).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task La_nota_con_saldo_usado_no_se_anula_y_la_factura_pagada_con_el_tampoco()
    {
        var c = await NotaAsync("A-100", NotaTotal);
        var orden = await FacturaNuevaAsync(200_000m);
        var r = await UsarAsync(c, 10_000m, orden);

        var impedimento = await Puerto.BloquearPorAnulacionAsync(c.NotePublicId, default);
        impedimento!.Code.Should().Be(ErroresDeSaldosAFavor.CodigoUsado);
        impedimento.Message.Should().Contain("FE-200");
        (await Puerto.ImpedimentoParaAnularFacturaAsync(orden.OriginOrderPublicId, default))!.Code.Should().Be("Treasury.SupplierCredit.AppliedToInvoice");

        Bien(await RetirarAsync(r.Value.Applications[0].PublicId));
        (await Puerto.BloquearPorAnulacionAsync(c.NotePublicId, default)).Should().BeNull();
        await _t.E.Db.SaveChangesAsync();
        (await UsarAsync(c, 10_000m, orden)).Error.Code.Should().Be("Treasury.SupplierCredit.NotAvailable", "la nota se está anulando");
        (await Puerto.ImpedimentoParaAnularFacturaAsync(orden.OriginOrderPublicId, default)).Should().BeNull();
    }
}
