using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using IngenIA365ERP.Domain.Entities.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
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
    private readonly Guid _posSesion = Guid.NewGuid();
    private EfectivoPorTraspasarDto? _porTraspasar;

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
        _c.Sender.Send(Arg.Any<GetLinkedCashToSweepQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
            Task.FromResult(Result.Success<EfectivoPorTraspasarDto?>(_porTraspasar)));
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

    private CajaUnica Coordinador() =>
        new(_c.E.Db, _c.Sender, _c.E.Parametros, _c.E.Reloj, _c.E.Alcance, _c.E.Actor, _c.E.Segregacion, NullLogger<CajaUnica>.Instance);

    private static Task<Result> Bien() => Task.FromResult(Result.Success());

    /// <summary>Lo que el punto de venta dice que el traspaso se llevaría (el medio efectivo de la sesión).</summary>
    private void HayEnElPuntoDeVenta(decimal valor) => _porTraspasar = new EfectivoPorTraspasarDto(_c.Efectivo.Id, valor);

    /// <summary>El traspaso del punto de venta: se lleva lo que hay (o hasta el tope pedido) y lo deja listo para entrar a Recaudo.</summary>
    private void TraspasosQueSalen() =>
        _c.Sender.Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var pedido = ci.Arg<SweepLinkedCashSessionCommand>();
            var valor = Math.Min(_porTraspasar?.Amount ?? 0m, pedido.Amount ?? decimal.MaxValue);
            if (valor <= 0m) return Task.FromResult(Result.Success<TraspasoDelPuntoDeVentaDto?>(null));
            var queda = _porTraspasar!.Amount - valor;
            _porTraspasar = queda > 0m ? _porTraspasar with { Amount = queda } : null;
            var traspaso = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), $"MC-{_traspasos.Count + 1}", _c.Efectivo.Id, valor, "CAJA1", "Almacén",
                PosSessionPublicId: _posSesion);
            _traspasos.Add(traspaso);
            return Task.FromResult(Result.Success<TraspasoDelPuntoDeVentaDto?>(traspaso));
        });

    /// <summary>El traspaso inverso: trae a la caja del punto de venta lo pedido y lo deja listo para salir de Recaudo.</summary>
    private void CubiertasQueEntran() =>
        _c.Sender.Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var pedido = ci.Arg<CoverLinkedCashSessionCommand>();
            var traido = new TraspasoDelPuntoDeVentaDto(Guid.NewGuid(), $"MC-{_traspasos.Count + 1}", _c.Efectivo.Id, pedido.Amount, "CAJA1", "Almacén",
                ToPointOfSale: true, PosSessionPublicId: pedido.PosSessionPublicId);
            _traspasos.Add(traido);
            _porTraspasar = new EfectivoPorTraspasarDto(_c.Efectivo.Id, (_porTraspasar?.Amount ?? 0m) + pedido.Amount);
            return Task.FromResult(Result.Success(traido));
        });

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
        // 2026-12-17: la caja del punto de venta que abrió al día siguiente no detiene el cierre atrasado de la principal.
        _delPunto[0] = _delPunto[0] with { OperatingDate = EscenarioDeRecaudo.Hoy.AddDays(1) };
        var delDiaSiguiente = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros, sesion, default);
        _delPunto.Clear();
        CajaDelPunto(unidaA: null, efectivo: 40_000, abierta: false);
        var cerradas = await EntregasDelPuntoDeVenta.BloqueoDelCierreAsync(_c.E.Db, _c.Sender, _c.E.Parametros, sesion, default);

        sinConcentrar.Should().BeNull();
        conConcentrar.Should().Contain("cierra de última").And.Contain("CAJA2");
        deOtraCaja.Should().BeNull("sólo la caja principal espera a las cajas del punto de venta");
        delDiaSiguiente.Should().BeNull();
        cerradas.Should().BeNull();
    }

    [Fact]
    public async Task En_la_caja_unica_el_efectivo_del_punto_de_venta_pasa_a_Recaudo_antes_de_entregar_una_sola_vez()
    {
        await ConCajaPrincipalAsync();
        Concentrar();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        TraspasosQueSalen();
        var salidas = 0;

        var primero = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(), _ => Bien(), () => Task.FromResult(Result.Success(++salidas)), default);
        var segundo = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(), _ => Bien(), () => Task.FromResult(Result.Success(++salidas)), default);

        CajaUnica.SaleConTraspaso(CashMovementKindR.SupplyFromVault).Should().BeFalse("abastecer no saca efectivo de la caja");
        CajaUnica.SaleConTraspaso(CashMovementKindR.TransferBetweenBoxes).Should().BeTrue();
        CajaUnica.SaleConTraspaso(CashMovementKindR.WithdrawToVault).Should().BeTrue();
        primero.IsSuccess.Should().BeTrue(primero.IsFailure ? $"{primero.Error.Code}: {primero.Error.Message}" : null);
        segundo.IsSuccess.Should().BeTrue();
        salidas.Should().Be(2);
        await _c.Sender.Received(1).Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
        var entradas = await _c.E.Db.CashMovements.Where(m => m.Kind == CashMovementKindR.FromPointOfSale).ToListAsync();
        entradas.Should().ContainSingle().Which.Amount.Should().Be(30_000);
        (await EfectivoAsync(sesion)).Should().Be(530_000, "lo del punto de venta ya cuenta en lo que la caja puede entregar");
    }

    [Fact]
    public async Task Para_consignar_al_banco_el_efectivo_del_punto_de_venta_pasa_a_Recaudo_y_se_cuenta_antes_en_el_tope()
    {
        await ConCajaPrincipalAsync();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        var sinConcentrar = await Coordinador().EfectivoPorTraspasarAsync(sesion.PublicId, default);
        Concentrar();
        var porTraspasar = await Coordinador().EfectivoPorTraspasarAsync(sesion.PublicId, default);
        _porTraspasar = new EfectivoPorTraspasarDto(999_999, 30_000);
        var deOtroMedio = await Coordinador().EfectivoPorTraspasarAsync(sesion.PublicId, default);
        HayEnElPuntoDeVenta(30_000);
        TraspasosQueSalen();
        decimal? comprobado = null;

        var r = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(), porEntrar =>
        {
            comprobado = porEntrar;
            return Bien();
        }, () => Task.FromResult(Result.Success(1)), default);

        sinConcentrar.Should().Be(0m);
        porTraspasar.Should().Be(30_000, "la misma cifra que da el punto de venta para el traspaso");
        deOtroMedio.Should().Be(0m, "la sesión no recibe ese medio: no se cuenta ni se traspasa");
        comprobado.Should().Be(30_000, "la salida se comprueba con lo que va a entrar");
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        (await EfectivoAsync(sesion)).Should().Be(530_000, "lo del punto de venta ya cuenta en lo que la caja puede consignar");
    }

    [Fact]
    public async Task Sin_concentrar_la_caja_unica_no_traspasa_nada_al_entregar()
    {
        await ConCajaPrincipalAsync();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        var comprobada = false;

        var r = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(), _ =>
        {
            comprobada = true;
            return Bien();
        }, () => Task.FromResult(Result.Success(1)), default);

        r.IsSuccess.Should().BeTrue();
        comprobada.Should().BeFalse("sin traspaso, la salida responde sola");
        await _c.Sender.DidNotReceive().Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------ 2026-12-05 (revisión del #416): comprobar antes y deshacer si la salida falla --

    [Fact]
    public async Task Si_la_salida_se_va_a_rechazar_el_efectivo_del_punto_de_venta_no_se_mueve()
    {
        await ConCajaPrincipalAsync();
        Concentrar();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        TraspasosQueSalen();
        var salio = false;

        var r = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(),
            porEntrar => Task.FromResult(Result.Failure(ErroresDeRecaudo.EfectivoInsuficiente(500_000 + porEntrar))), () =>
            {
                salio = true;
                return Task.FromResult(Result.Success(1));
            }, default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoEfectivoInsuficiente);
        salio.Should().BeFalse();
        await _c.Sender.DidNotReceive().Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
        (await _c.E.Db.CashMovements.AnyAsync(m => m.Kind == CashMovementKindR.FromPointOfSale)).Should().BeFalse();
        (await EfectivoAsync(sesion)).Should().Be(500_000);
    }

    [Fact]
    public async Task Si_la_salida_falla_despues_del_traspaso_el_efectivo_vuelve_al_punto_de_venta()
    {
        await ConCajaPrincipalAsync();
        Concentrar();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        TraspasosQueSalen();
        CubiertasQueEntran();

        var r = await Coordinador().ConTraspasoAsync(sesion.PublicId, Guid.NewGuid(), _ => Bien(),
            () => Task.FromResult(Result.Failure<int>(ErroresDeRecaudo.SesionNoAbierta())), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.SesionNoAbierta().Code, "la respuesta es la de la salida");
        await _c.Sender.Received(1).Send(Arg.Is<CoverLinkedCashSessionCommand>(c => c.PosSessionPublicId == _posSesion && c.Amount == 30_000),
            Arg.Any<CancellationToken>());
        var movimientos = await _c.E.Db.CashMovements.Where(m => m.Kind == CashMovementKindR.FromPointOfSale || m.Kind == CashMovementKindR.ToPointOfSale)
            .ToListAsync();
        movimientos.Should().HaveCount(2).And.OnlyContain(m => m.Amount == 30_000);
        (await EfectivoAsync(sesion)).Should().Be(500_000, "el efectivo volvió a la caja del punto de venta");
        _porTraspasar!.Amount.Should().Be(30_000);
    }

    [Fact]
    public async Task Repetir_la_peticion_despues_de_un_fallo_vuelve_a_traspasar_y_la_ya_hecha_no_traspasa()
    {
        await ConCajaPrincipalAsync();
        Concentrar();
        var sesion = await _c.AbrirAsync();
        HayEnElPuntoDeVenta(30_000);
        TraspasosQueSalen();
        CubiertasQueEntran();
        var clave = Guid.NewGuid();

        var falla = await Coordinador().ConTraspasoAsync(sesion.PublicId, clave, _ => Bien(),
            () => Task.FromResult(Result.Failure<int>(ErroresDeRecaudo.SesionNoAbierta())), default);
        var otraVez = await Coordinador().ConTraspasoAsync(sesion.PublicId, clave, _ => Bien(), () => Task.FromResult(Result.Success(1)), default);
        _c.E.Db.OperationKeys.Add(new OperationKey
        {
            Key = clave, Operation = nameof(RegisterCashMovementCommand), RequestSha256 = "huella", ActorName = "Cajera", ResultJson = "{}",
        });
        await _c.E.Db.SaveChangesAsync();
        HayEnElPuntoDeVenta(10_000);
        var repetida = await Coordinador().ConTraspasoAsync(sesion.PublicId, clave, _ => Bien(), () => Task.FromResult(Result.Success(2)), default);

        falla.IsFailure.Should().BeTrue();
        otraVez.IsSuccess.Should().BeTrue(otraVez.IsFailure ? $"{otraVez.Error.Code}: {otraVez.Error.Message}" : null);
        repetida.Value.Should().Be(2, "la petición ya hecha responde como la primera");
        var claves = _c.Sender.ReceivedCalls().Select(c => c.GetArguments()[0]).OfType<SweepLinkedCashSessionCommand>().Select(c => c.OperationKey).ToList();
        claves.Should().HaveCount(2, "la ya hecha no traspasa").And.OnlyHaveUniqueItems("tras deshacer, la misma petición vuelve a mover");
        (await EfectivoAsync(sesion)).Should().Be(530_000);
    }

    [Fact]
    public async Task La_comprobacion_del_movimiento_cuenta_lo_que_entraria_del_punto_de_venta_y_no_escribe()
    {
        var sesion = await _c.AbrirAsync();
        var antes = await _c.E.Db.CashMovements.CountAsync();
        var movimiento = new RegisterCashMovementCommand(sesion.PublicId, CashMovementKindR.WithdrawToVault, CajaDePrueba.Billetes((_c.B50, 12)), "prueba",
            null, _c.E.Supervisor.PublicId);
        var comprobar = new CheckCashMovementQueryHandler(_c.E.Db, _c.E.Alcance, _c.E.Actor, _c.E.Reloj, _c.E.Segregacion, _c.E.Parametros);

        var sinTraspaso = await comprobar.Handle(new CheckCashMovementQuery(movimiento, 0m), default);
        var conTraspaso = await comprobar.Handle(new CheckCashMovementQuery(movimiento, 100_000m), default);

        sinTraspaso.Error.Code.Should().Be(ErroresDeRecaudo.CodigoEfectivoInsuficiente);
        conTraspaso.IsSuccess.Should().BeTrue(conTraspaso.IsFailure ? $"{conTraspaso.Error.Code}: {conTraspaso.Error.Message}" : null);
        (await _c.E.Db.CashMovements.CountAsync()).Should().Be(antes, "comprobar no escribe");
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
        CubiertasQueEntran();
        var clave = Guid.NewGuid();

        var r = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), clave, () => Task.FromResult(Result.Success(1)), default);
        _c.E.Db.OperationKeys.Add(new OperationKey
        {
            Key = clave, Operation = "ConfirmInventoryDocumentCommand", RequestSha256 = "huella", ActorName = "Cajera", ResultJson = "{}",
        });
        await _c.E.Db.SaveChangesAsync();
        var repetida = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), clave, () => Task.FromResult(Result.Success(2)), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        repetida.Value.Should().Be(2);
        await _c.Sender.Received(1).Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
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
        var confirmada = false;

        var r = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), Guid.NewGuid(), () =>
        {
            confirmada = true;
            return Task.FromResult(Result.Failure<int>(new Error("Inventory.CreditNote.RefundExceedsCash", "No alcanza.")));
        }, default);

        r.Error.Code.Should().Be("Inventory.CreditNote.RefundExceedsCash");
        confirmada.Should().BeTrue("la confirmación dice lo que falta");
        await _c.Sender.DidNotReceive().Send(Arg.Any<CoverLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
        await _c.Sender.DidNotReceive().Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Si_la_nota_no_se_confirma_lo_traido_vuelve_a_Recaudo()
    {
        Concentrar();
        var sesion = await _c.AbrirAsync();
        var antes = await EfectivoAsync(sesion);
        FaltaEnLaCajaUnida(sesion.PublicId, 14_000m);
        CubiertasQueEntran();
        TraspasosQueSalen();

        var r = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), Guid.NewGuid(),
            () => Task.FromResult(Result.Failure<int>(new Error("Inventory.Document.TotalChanged", "Cambió el total."))), default);

        r.Error.Code.Should().Be("Inventory.Document.TotalChanged", "la respuesta es la de la confirmación");
        await _c.Sender.Received(1).Send(Arg.Is<SweepLinkedCashSessionCommand>(s => s.ReceiptsSessionPublicId == sesion.PublicId && s.Amount == 14_000m),
            Arg.Any<CancellationToken>());
        (await EfectivoAsync(sesion)).Should().Be(antes, "lo traído para la nota volvió a Recaudo");
    }

    [Fact]
    public async Task Sin_acceso_a_la_sesion_de_Recaudo_la_nota_dice_que_no_puede_traer_el_efectivo()
    {
        Concentrar();
        FaltaEnLaCajaUnida(Guid.NewGuid(), 14_000m);
        var confirmo = false;

        var r = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), Guid.NewGuid(),
            () => { confirmo = true; return Task.FromResult(Result.Success(1)); }, default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(IngenIA365ERP.Application.Inventory.Sales.ErroresDeVentas.RefundExceedsCashCode);
        r.Error.Message.Should().Contain("no tiene acceso a esa caja de Recaudo");
        confirmo.Should().BeFalse();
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
        var confirmo = false;

        var r = await Coordinador().ConReintegrosCubiertosAsync(Guid.NewGuid(), Guid.NewGuid(),
            () => { confirmo = true; return Task.FromResult(Result.Success(1)); }, default);

        r.IsSuccess.Should().BeTrue("no trae nada y la confirmación de la nota responde con lo que falta");
        confirmo.Should().BeTrue();
        await _c.Sender.DidNotReceive().Send(Arg.Any<SweepLinkedCashSessionCommand>(), Arg.Any<CancellationToken>());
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

        var decisiones = 0;
        Task<Result<int>> Decidir() { decisiones++; return Task.FromResult(Result.Success(1)); }

        var rechazo = await Coordinador().ConReintegrosDeLaAprobacionAsync(solicitud.PublicId, aprueba: false, Guid.NewGuid(), Decidir, default);
        var deOtra = await Coordinador().ConReintegrosDeLaAprobacionAsync(otra.PublicId, aprueba: true, Guid.NewGuid(), Decidir, default);
        var r = await Coordinador().ConReintegrosDeLaAprobacionAsync(solicitud.PublicId, aprueba: true, Guid.NewGuid(), Decidir, default);

        rechazo.IsSuccess.Should().BeTrue();
        deOtra.IsSuccess.Should().BeTrue();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        decisiones.Should().Be(3, "la decisión se toma siempre");
        await _c.Sender.Received(1).Send(Arg.Is<IngenIA365ERP.Application.Inventory.Sales.GetCashRefundShortfallsQuery>(q => q.DocumentPublicId == nota),
            Arg.Any<CancellationToken>());
        (await _c.E.Db.CashMovements.CountAsync(m => m.Kind == CashMovementKindR.ToPointOfSale)).Should().Be(1);
    }
}
