using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;
using CashMovementDto = IngenIA365ERP.Application.Receipts.Sessions.CashMovementDto;
using CashSessionDto = IngenIA365ERP.Application.Receipts.Sessions.CashSessionDto;
using SesionesDeCaja = IngenIA365ERP.Application.Receipts.Sessions.SesionesDeCaja;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas, pasos 1 a 3, <c>Caja.PuntoDeVentaEnRecaudo</c>): con «Ver» las Cajas del día de Recaudo muestran el
/// efectivo de cada caja con el de la caja del punto de venta unida y las cajas sueltas del punto de venta, sin la cifra de la propia caja abierta al que
/// cuenta a ciegas; con «Concentrar» la caja principal cierra de última, y en la caja única el efectivo del punto de venta pasa a Recaudo antes de entregar,
/// una sola vez. Al cajero que cuenta a ciegas el rechazo por falta de efectivo no le dice la cifra. El punto de venta lo simula el <c>ISender</c>. (nuevo)
/// </summary>
public class PuntoDeVentaEnRecaudoTests
{
    private readonly CajaDePrueba _c = new(estricto: false);
    private readonly List<CajaDelPuntoDeVentaParaRecaudoDto> _delPunto = [];
    private readonly List<TraspasoDelPuntoDeVentaDto> _traspasos = [];

    public PuntoDeVentaEnRecaudoTests()
    {
        _c.Sender.Send(Arg.Any<ListPosSessionsForReceiptsQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto> lista = _delPunto.ToList();
            return Task.FromResult(Result.Success(lista));
        });
        _c.Sender.Send(Arg.Any<ListPosWithdrawalsToSafeQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
            Task.FromResult(Result.Success<IReadOnlyList<RetiroDelPuntoDeVentaDto>>([])));
        _c.Sender.Send(Arg.Any<ListLinkedSweepsQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            IReadOnlyList<TraspasoDelPuntoDeVentaDto> lista = _traspasos.ToList();
            return Task.FromResult(Result.Success(lista));
        });
        _c.Sender.Send(Arg.Any<RegisterPointOfSaleSweepCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new RegisterPointOfSaleSweepCommandHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.Numerador, _c.Emision)
                .Handle(ci.Arg<RegisterPointOfSaleSweepCommand>(), default));
    }

    private CajaDelPuntoDeVentaParaRecaudoDto CajaDelPunto(Guid? unidaA, decimal efectivo, bool abierta = true, int? cajero = null, int? oficina = null)
    {
        var caja = new CajaDelPuntoDeVentaParaRecaudoDto(Guid.NewGuid(), unidaA, oficina ?? _c.E.OficinaA.Id, cajero ?? _c.E.CajeraBis.Id,
            EscenarioDeRecaudo.Hoy, "ALM", "Almacén", unidaA is null ? "CAJA2" : "CAJA1", "Cajera del almacén", abierta, DateTime.UtcNow,
            abierta ? null : DateTime.UtcNow, 0m, "Fixed", false, 3, efectivo, efectivo, 0m);
        _delPunto.Add(caja);
        return caja;
    }

    private Task<Result<PanoramaDeCajasDto>> PanoramaAsync() =>
        new GetCashBoxesOverviewQueryHandler(_c.E.Db, _c.E.Alcance, _c.Sender, _c.E.Parametros, _c.E.Actor, _c.E.Reloj)
            .Handle(new GetCashBoxesOverviewQuery(EscenarioDeRecaudo.Hoy), default);

    private async Task ConCajaPrincipalAsync()
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        await _c.E.Db.SaveChangesAsync();
    }

    private void Concentrar() =>
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoConcentrar);

    private CajaUnica Coordinador() => new(_c.E.Db, _c.Sender, _c.E.Parametros, _c.E.Reloj, _c.E.Alcance, _c.E.Actor, _c.E.Segregacion);

    private async Task<decimal> EfectivoAsync(CashSessionDto sesion) =>
        await SesionesDeCaja.EfectivoAsync(_c.E.Db, await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == sesion.PublicId), default);

    [Fact]
    public async Task Con_no_el_panorama_no_muestra_nada_y_con_ver_suma_la_caja_unida_y_lista_las_sueltas()
    {
        var sesion = await _c.AbrirAsync();
        CajaDelPunto(unidaA: sesion.PublicId, efectivo: 30_000);
        var suelta = CajaDelPunto(unidaA: null, efectivo: 40_000);
        _c.E.Como(_c.E.Supervisor);

        var sinVer = await PanoramaAsync();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoVer);
        var conVer = await PanoramaAsync();

        sinVer.Value.Mode.Should().Be("No");
        sinVer.Value.Boxes.Should().BeEmpty();
        sinVer.Value.PointOfSale.Should().BeEmpty();
        conVer.Value.Mode.Should().Be("Ver");
        var caja = conVer.Value.Boxes.Should().ContainSingle(b => b.SessionPublicId == sesion.PublicId).Subject;
        caja.CashInReceipts.Should().Be(500_000);
        caja.CashInPointOfSale.Should().Be(30_000);
        caja.Total.Should().Be(530_000, "en la caja única el efectivo es el de las dos cajas juntas");
        conVer.Value.PointOfSale.Should().ContainSingle().Which.SessionPublicId.Should().Be(suelta.SessionPublicId);
    }

    [Fact]
    public async Task Al_cajero_que_cuenta_a_ciegas_el_panorama_no_le_dice_la_cifra_de_su_caja_abierta()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoVer);
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        var sesion = await _c.AbrirAsync();
        CajaDelPunto(unidaA: sesion.PublicId, efectivo: 30_000);
        CajaDelPunto(unidaA: null, efectivo: 40_000);

        var r = await PanoramaAsync();

        var propia = r.Value.Boxes.Single(b => b.SessionPublicId == sesion.PublicId);
        propia.CashInReceipts.Should().BeNull();
        propia.CashInPointOfSale.Should().BeNull();
        propia.Total.Should().BeNull();
        r.Value.PointOfSale.Single().CashInRegister.Should().Be(40_000, "la caja suelta es de otra cajera");
    }

    [Fact]
    public async Task Con_concentrar_la_caja_principal_no_cierra_mientras_quede_abierta_una_caja_suelta_del_punto_de_venta()
    {
        await ConCajaPrincipalAsync();
        var principal = await _c.AbrirAsync(_c.C2, _c.E.OtroCajero);
        CajaDelPunto(unidaA: null, efectivo: 40_000);
        var sesion = await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == principal.PublicId);

        var sinConcentrar = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros, sesion, default);
        Concentrar();
        var conConcentrar = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros, sesion, default);
        var otraCaja = await _c.AbrirAsync();
        var deOtraCaja = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros,
            await _c.E.Db.ReceiptsCashSessions.SingleAsync(s => s.PublicId == otraCaja.PublicId), default);
        _delPunto.Clear();
        CajaDelPunto(unidaA: null, efectivo: 40_000, abierta: false);
        var cerradas = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros, sesion, default);

        sinConcentrar.Should().BeNull();
        conConcentrar.Should().Contain("cierra de última").And.Contain("CAJA2");
        deOtraCaja.Should().BeNull("sólo la caja principal espera a las cajas del punto de venta");
        cerradas.Should().BeNull();
    }

    [Fact]
    public async Task En_la_caja_unica_el_efectivo_del_punto_de_venta_pasa_a_Recaudo_antes_de_entregar_una_sola_vez()
    {
        await ConCajaPrincipalAsync();
        Concentrar();
        var sesion = await _c.AbrirAsync();
        var traspaso = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), "MC-9", _c.Efectivo.Id, 30_000, "CAJA1", "Almacén");
        _c.Sender.Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (_traspasos.Count > 0) return Task.FromResult(Result.Success<TraspasoDelPuntoDeVentaDto?>(null));
            _traspasos.Add(traspaso);
            return Task.FromResult(Result.Success<TraspasoDelPuntoDeVentaDto?>(traspaso));
        });

        var deposito = await Coordinador().TraspasarAsync(sesion.PublicId, CashMovementKindR.SupplyFromVault, Guid.NewGuid(), default);
        var primero = await Coordinador().TraspasarAsync(sesion.PublicId, CashMovementKindR.TransferBetweenBoxes, Guid.NewGuid(), default);
        var segundo = await Coordinador().TraspasarAsync(sesion.PublicId, CashMovementKindR.WithdrawToVault, Guid.NewGuid(), default);

        deposito.IsSuccess.Should().BeTrue();
        primero.IsSuccess.Should().BeTrue(primero.IsFailure ? $"{primero.Error.Code}: {primero.Error.Message}" : null);
        segundo.IsSuccess.Should().BeTrue();
        await _c.Sender.Received(2).Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
        var entradas = await _c.E.Db.CashMovements.Where(m => m.Kind == CashMovementKindR.FromPointOfSale).ToListAsync();
        entradas.Should().ContainSingle().Which.PosMovementDocumentPublicId.Should().Be(traspaso.DocumentPublicId);
        (await EfectivoAsync(sesion)).Should().Be(530_000, "lo del punto de venta ya cuenta en lo que la caja puede entregar");
    }

    [Fact]
    public async Task Para_consignar_al_banco_el_efectivo_del_punto_de_venta_pasa_a_Recaudo_y_se_cuenta_antes_en_el_tope()
    {
        await ConCajaPrincipalAsync();
        var sesion = await _c.AbrirAsync();
        CajaDelPunto(unidaA: sesion.PublicId, efectivo: 30_000);
        CajaDelPunto(unidaA: null, efectivo: 40_000);
        var sinConcentrar = await Coordinador().EfectivoPorTraspasarAsync(sesion.PublicId, default);
        Concentrar();
        var porTraspasar = await Coordinador().EfectivoPorTraspasarAsync(sesion.PublicId, default);
        var traspaso = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), "MC-9", _c.Efectivo.Id, 30_000, "CAJA1", "Almacén");
        _c.Sender.Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _traspasos.Add(traspaso);
            return Task.FromResult(Result.Success<TraspasoDelPuntoDeVentaDto?>(traspaso));
        });

        var r = await Coordinador().TraspasarAsync(sesion.PublicId, Guid.NewGuid(), default);

        sinConcentrar.Should().Be(0m);
        porTraspasar.Should().Be(30_000, "sólo la caja unida a la sesión, no la suelta");
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await EfectivoAsync(sesion)).Should().Be(530_000, "lo del punto de venta ya cuenta en lo que la caja puede consignar");
    }

    [Fact]
    public async Task Sin_concentrar_la_caja_unica_no_traspasa_nada_al_entregar()
    {
        await ConCajaPrincipalAsync();
        var sesion = await _c.AbrirAsync();

        var r = await Coordinador().TraspasarAsync(sesion.PublicId, CashMovementKindR.TransferBetweenBoxes, Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue();
        await _c.Sender.DidNotReceive().Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Al_cajero_que_cuenta_a_ciegas_el_rechazo_por_falta_de_efectivo_no_le_dice_cuanto_hay()
    {
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo);
        var sesion = await _c.AbrirAsync();

        var r = await _c.Mover().Handle(new RegisterCashMovementCommand(sesion.PublicId, CashMovementKindR.WithdrawToVault,
            CajaDePrueba.Billetes((_c.B50, 12)), "prueba", null, _c.E.Supervisor.PublicId), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoEfectivoInsuficiente);
        r.Error.Message.Should().NotContain("500");
        r.Error.Should().NotBeOfType<ErrorConDatos>("los datos dirían lo disponible");
    }

    // ------------------------------------------------------------ 2026-12-05 (opción B): el traspaso inverso para una devolución --

    private void FaltaEnLaCajaUnida(Guid sesionDeRecaudo, decimal falta) =>
        _c.Sender.Send(Arg.Any<IngenIA365ERP.Application.Inventory.Sales.GetCashRefundShortfallsQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
            Task.FromResult(Result.Success<IReadOnlyList<IngenIA365ERP.Application.Inventory.Sales.FaltaDeEfectivoDto>>(
            [
                new(Guid.NewGuid(), sesionDeRecaudo, "CAJA1", "EFECTIVO", 0m, falta, falta),
            ])));

    [Fact]
    public async Task La_nota_que_devuelve_efectivo_ya_traspasado_lo_trae_de_Recaudo_una_sola_vez()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        var antes = await EfectivoAsync(sesion);
        FaltaEnLaCajaUnida(sesion.PublicId, 14_000m);
        _c.Sender.Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var pedido = ci.Arg<CoverLinkedCashSessionCommand>();
            var traido = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), "MC-17", _c.Efectivo.Id, pedido.Amount, "CAJA1", "Almacén", ToPointOfSale: true);
            _traspasos.Add(traido);
            return Task.FromResult(Result.Success(traido));
        });

        var r = await Coordinador().CubrirReintegrosAsync(Guid.NewGuid(), Guid.NewGuid(), default);
        var otra = await Coordinador().TraspasarAsync(sesion.PublicId, CashMovementKindR.SupplyFromVault, Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        otra.IsSuccess.Should().BeTrue();
        var salidas = await _c.E.Db.CashMovements.Where(m => m.Kind == CashMovementKindR.ToPointOfSale).ToListAsync();
        salidas.Should().ContainSingle("el mismo traspaso no sale dos veces").Which.Amount.Should().Be(14_000m);
        (await EfectivoAsync(sesion)).Should().Be(antes - 14_000m, "lo que volvió al punto de venta sale de lo esperado de Recaudo");
    }

    [Fact]
    public async Task Si_Recaudo_tampoco_alcanza_no_trae_nada_y_la_nota_responde_por_lo_que_falta()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        FaltaEnLaCajaUnida(sesion.PublicId, await EfectivoAsync(sesion) + 1m);

        var r = await Coordinador().CubrirReintegrosAsync(Guid.NewGuid(), Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue();
        await _c.Sender.DidNotReceive().Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sin_acceso_a_la_sesion_de_Recaudo_la_nota_dice_que_no_puede_traer_el_efectivo()
    {
        Concentrar();
        FaltaEnLaCajaUnida(Guid.NewGuid(), 14_000m);

        var r = await Coordinador().CubrirReintegrosAsync(Guid.NewGuid(), Guid.NewGuid(), default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(IngenIA365ERP.Application.Inventory.Sales.ErroresDeVentas.RefundExceedsCashCode);
        r.Error.Message.Should().Contain("no tiene acceso a esa caja de Recaudo");
        await _c.Sender.DidNotReceive().Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Si_otro_se_llevo_el_efectivo_de_Recaudo_entretanto_la_nota_responde_por_lo_que_falta()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        FaltaEnLaCajaUnida(sesion.PublicId, 14_000m);
        _c.Sender.Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
            Task.FromResult(Result.Failure<TraspasoDelPuntoDeVentaDto>(
                IngenIA365ERP.Application.Inventory.Sales.ErroresDeVentas.RefundExceedsCash("CAJA1", "EFECTIVO", 0m, 14_000m, includesReceipts: true))));

        var r = await Coordinador().CubrirReintegrosAsync(Guid.NewGuid(), Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue("no trae nada y la confirmación de la nota responde con lo que falta");
    }

    [Fact]
    public async Task El_traspaso_inverso_no_deja_Recaudo_en_negativo()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        var enCaja = await EfectivoAsync(sesion);
        var traspaso = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), "MC-18", _c.Efectivo.Id, enCaja + 1m, "CAJA1", "Almacén", ToPointOfSale: true);

        var r = await new RegisterPointOfSaleSweepCommandHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.Cerrojo, _c.Numerador, _c.Emision)
            .Handle(new RegisterPointOfSaleSweepCommand(sesion.PublicId, traspaso) { OperationKey = Guid.NewGuid() }, default);

        r.IsFailure.Should().BeTrue();
        (await _c.E.Db.CashMovements.AnyAsync(m => m.Kind == CashMovementKindR.ToPointOfSale)).Should().BeFalse();
        (await EfectivoAsync(sesion)).Should().Be(enCaja);
    }

    [Fact]
    public async Task Aprobar_una_nota_que_espera_aprobacion_trae_antes_el_efectivo_de_Recaudo()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        var nota = Guid.NewGuid();
        var solicitud = new IngenIA365ERP.Domain.Entities.Approvals.ApprovalRequest
        {
            SourceType = IngenIA365ERP.Domain.Approvals.ApprovalSourceTypes.InventoryDocument, SourcePublicId = nota,
        };
        var otra = new IngenIA365ERP.Domain.Entities.Approvals.ApprovalRequest
        {
            SourceType = IngenIA365ERP.Domain.Approvals.ApprovalSourceTypes.DocumentPayment, SourcePublicId = Guid.NewGuid(),
        };
        _c.E.Db.ApprovalRequests.AddRange(solicitud, otra);
        await _c.E.Db.SaveChangesAsync();
        FaltaEnLaCajaUnida(sesion.PublicId, 14_000m);
        _c.Sender.Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var traido = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), "MC-19", _c.Efectivo.Id, ci.Arg<CoverLinkedCashSessionCommand>().Amount, "CAJA1", "Almacén",
                ToPointOfSale: true);
            _traspasos.Add(traido);
            return Task.FromResult(Result.Success(traido));
        });

        var deOtra = await Coordinador().CubrirReintegrosDeLaAprobacionAsync(otra.PublicId, Guid.NewGuid(), default);
        var r = await Coordinador().CubrirReintegrosDeLaAprobacionAsync(solicitud.PublicId, Guid.NewGuid(), default);

        deOtra.IsSuccess.Should().BeTrue();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        await _c.Sender.Received(1).Send(Arg.Is<IngenIA365ERP.Application.Inventory.Sales.GetCashRefundShortfallsQuery>(q => q.DocumentPublicId == nota),
            Arg.Any<CancellationToken>());
        (await _c.E.Db.CashMovements.CountAsync(m => m.Kind == CashMovementKindR.ToPointOfSale)).Should().Be(1);
    }
}
