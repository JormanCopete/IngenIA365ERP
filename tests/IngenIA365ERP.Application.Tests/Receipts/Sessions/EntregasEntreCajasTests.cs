using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-01 (pedido del dueño), Caja.EntregaConConfirmacion (por defecto «Sí»): la entrega a otra caja sale de inmediato de quien entrega y entra a la que
/// recibe cuando su cajero la cuenta; la diferencia vuelve al arqueo de quien entregó; la devuelve quien recibe o la retira quien entregó; ninguna de las dos
/// cierra con entregas por recibir; sólo la recepción emite el hecho contable. (nuevo)
/// </summary>
public class EntregasEntreCajasTests
{
    private readonly CajaDePrueba _c = new(estricto: false);

    private async Task<(CashSessionDto Origen, CashSessionDto Destino, CashMovementDto Entrega)> EntregarAsync(int billetes = 2)
    {
        var origen = await _c.AbrirAsync();
        var destino = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        _c.E.Como(_c.E.Cajera);
        var r = await _c.Mover().Handle(new RegisterCashMovementCommand(origen.PublicId, CashMovementKindR.TransferBetweenBoxes,
            CajaDePrueba.Billetes((_c.B50, billetes)), "Entrega", destino.PublicId), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        return (origen, destino, r.Value);
    }

    private async Task<decimal> EfectivoAsync(CashSessionDto sesion) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == sesion.PublicId), default);

    private Task<Result<CashMovementDto>> RecibirAsync(CashSessionDto destino, CashMovementDto entrega, int billetes, string? motivo = null) =>
        _c.Recibir().Handle(new ReceiveCashDeliveryCommand(destino.PublicId, entrega.PublicId, CajaDePrueba.Billetes((_c.B50, billetes)), motivo), default);

    private async Task<IReadOnlyList<EntregaPorRecibirDto>> PendientesAsync(CashSessionDto sesion) =>
        (await _c.Pendientes().Handle(new ListPendingDeliveriesQuery(sesion.PublicId), default)).Value;

    [Fact]
    public async Task La_entrega_sale_de_quien_entrega_y_entra_a_la_otra_caja_solo_cuando_la_recibe()
    {
        var (origen, destino, entrega) = await EntregarAsync();

        entrega.Kind.Should().Be(CashMovementKindR.DeliveryToBox);
        (await EfectivoAsync(origen)).Should().Be(400_000);
        (await EfectivoAsync(destino)).Should().Be(500_000, "todavía no la recibe");
        (await PendientesAsync(destino)).Should().ContainSingle().Which.Should().Match<EntregaPorRecibirDto>(p =>
            p.Incoming && p.Amount == 100_000 && p.Denominations.Single().Quantity == 2);
        (await PendientesAsync(origen)).Should().ContainSingle().Which.Incoming.Should().BeFalse();
        (await _c.E.Db.IntegrationMessages.CountAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type)).Should().Be(0, "la entrega no emite");

        _c.E.Como(_c.E.OtroCajero);
        var r = await RecibirAsync(destino, entrega, 2);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        (await EfectivoAsync(origen)).Should().Be(400_000);
        (await EfectivoAsync(destino)).Should().Be(600_000);
        (await PendientesAsync(destino)).Should().BeEmpty();
        (await _c.E.Db.IntegrationMessages.CountAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type && m.OriginPublicId == r.Value.PublicId))
            .Should().Be(1, "la recepción emite Caja ← Caja");
    }

    [Fact]
    public async Task Si_cuenta_menos_pide_motivo_y_la_diferencia_vuelve_al_arqueo_de_quien_entrego()
    {
        var (origen, destino, entrega) = await EntregarAsync();
        _c.E.Como(_c.E.OtroCajero);

        (await RecibirAsync(destino, entrega, 1)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido, "sin motivo");
        (await RecibirAsync(destino, entrega, 1, "Faltó un billete de 50")).IsSuccess.Should().BeTrue();

        (await EfectivoAsync(destino)).Should().Be(550_000);
        (await EfectivoAsync(origen)).Should().Be(450_000, "los 50.000 que no llegaron vuelven a lo esperado de quien entregó: si no los tiene, es su faltante");
        var movimientos = (await new ListSessionCashMovesQueryHandler(_c.E.Db, _c.E.Alcance).Handle(new ListSessionCashMovesQuery(origen.PublicId), default)).Value;
        movimientos.Should().HaveCount(2);
        movimientos.Sum(m => m.Amount).Should().Be(-50_000);
        movimientos.Should().Contain(m => m.Description.StartsWith("Diferencia en la entrega") && m.Amount == 50_000);
    }

    [Fact]
    public async Task Quien_entrego_no_confirma_su_propia_entrega()
    {
        var (_, destino, entrega) = await EntregarAsync();

        var r = await RecibirAsync(destino, entrega, 2);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
    }

    [Fact]
    public async Task Devuelta_vuelve_entera_y_no_se_recibe_dos_veces()
    {
        var (origen, destino, entrega) = await EntregarAsync();
        _c.E.Como(_c.E.OtroCajero);

        (await _c.Devolver().Handle(new ReturnCashDeliveryCommand(entrega.PublicId, "No es para esta caja"), default)).IsSuccess.Should().BeTrue();

        (await EfectivoAsync(origen)).Should().Be(500_000);
        (await EfectivoAsync(destino)).Should().Be(500_000);
        (await RecibirAsync(destino, entrega, 2)).Error.Code.Should().Be(ErroresDeRecaudo.CodigoMovimientoInvalido);
        (await _c.E.Db.IntegrationMessages.CountAsync(m => m.Type == MovimientoDeCajaDeRecaudoRegistradoV1.Type)).Should().Be(0);
    }

    [Fact]
    public async Task Retirada_por_quien_entrego_no_se_rotula_como_devuelta_por_la_otra_caja()
    {
        // 2026-12-07 (pruebas de cajas): las dos quedaban como «Entrega devuelta».
        var (origen, _, entrega) = await EntregarAsync();
        _c.E.Como(_c.E.Cajera);

        (await _c.Devolver().Handle(new ReturnCashDeliveryCommand(entrega.PublicId, "Me equivoqué de caja"), default)).IsSuccess.Should().BeTrue();

        var recepcion = await _c.E.Db.CashMovements.SingleAsync(m => m.Kind == CashMovementKindR.DeliveryReceived);
        recepcion.Reason.Should().Be("Entrega retirada por quien entregó: Me equivoqué de caja");
        var sesion = await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == origen.PublicId);
        (await DestinosDelEfectivo.MovimientosAsync(_c.E.Db, sesion, default)).Select(m => m.Description)
            .Should().Contain(EntregasEntreCajas.RetiradaPorQuienEntrego);
    }

    [Fact]
    public async Task Devuelta_por_la_caja_que_la_recibia_lo_dice()
    {
        var (_, _, entrega) = await EntregarAsync();
        _c.E.Como(_c.E.OtroCajero);

        (await _c.Devolver().Handle(new ReturnCashDeliveryCommand(entrega.PublicId, "No es para esta caja"), default)).IsSuccess.Should().BeTrue();

        var recepcion = await _c.E.Db.CashMovements.SingleAsync(m => m.Kind == CashMovementKindR.DeliveryReceived);
        EntregasEntreCajas.RotuloDeLaDevolucion(recepcion.Reason).Should().Be(EntregasEntreCajas.DevueltaPorLaCajaQueLaRecibia);
    }

    [Theory]
    [InlineData(true, false, "Entrega retirada por quien entregó")]
    [InlineData(false, true, "Entrega devuelta por la caja principal")]
    [InlineData(false, false, "Entrega devuelta por la caja que la recibía")]
    public void El_rotulo_sale_del_motivo_guardado(bool retirada, bool principal, string rotulo) =>
        EntregasEntreCajas.RotuloDeLaDevolucion(EntregasEntreCajas.MotivoDeLaDevolucion(retirada, principal, " motivo ")).Should().Be(rotulo);

    [Fact]
    public void Las_de_antes_y_las_del_sistema_siguen_como_entrega_devuelta() =>
        EntregasEntreCajas.RotuloDeLaDevolucion("Entrega devuelta: la caja se reabrió").Should().Be("Entrega devuelta");

    [Fact]
    public async Task Ninguna_de_las_dos_cajas_cierra_con_entregas_por_recibir()
    {
        var (origen, destino, entrega) = await EntregarAsync();

        var cierraOrigen = await _c.Contar().Handle(new RegisterClosingCountCommand(origen.PublicId, [_c.EnBilletes(null, (_c.B50, 8))]), default);
        cierraOrigen.Error.Message.Should().Contain("todavía no recibe");
        _c.E.Como(_c.E.OtroCajero);
        var cierraDestino = await _c.Contar().Handle(new RegisterClosingCountCommand(destino.PublicId, [_c.EnBilletes(null, (_c.B50, 10))]), default);
        cierraDestino.Error.Message.Should().Contain("por recibir");

        (await RecibirAsync(destino, entrega, 2)).IsSuccess.Should().BeTrue();
        (await _c.Contar().Handle(new RegisterClosingCountCommand(destino.PublicId, [_c.EnBilletes(null, (_c.B50, 12))]), default))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Sin_confirmacion_el_traslado_es_de_un_paso()
    {
        _c.E.Parametro(Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.CajaEntregaConConfirmacion, "false");

        var (origen, destino, entrega) = await EntregarAsync();

        entrega.Kind.Should().Be(CashMovementKindR.TransferBetweenBoxes);
        (await EfectivoAsync(destino)).Should().Be(600_000);
        (await PendientesAsync(origen)).Should().BeEmpty();
    }
}
