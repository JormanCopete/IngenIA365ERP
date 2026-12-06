using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;
using CierreDelPuntoDeVentaDto = IngenIA365ERP.Application.Inventory.Cash.DayCloseDto;
using DiaDelPuntoDeVentaParaRecaudoDto = IngenIA365ERP.Application.Inventory.Cash.DiaDelPuntoDeVentaParaRecaudoDto;
using ExecuteDayCloseCommand = IngenIA365ERP.Application.Inventory.Cash.ExecuteDayCloseCommand;
using ListPosDaysForReceiptsQuery = IngenIA365ERP.Application.Inventory.Cash.ListPosDaysForReceiptsQuery;
using ListPosWithdrawalsToSafeQuery = IngenIA365ERP.Application.Inventory.Cash.ListPosWithdrawalsToSafeQuery;
using ReopenDayCloseCommand = IngenIA365ERP.Application.Inventory.Cash.ReopenDayCloseCommand;
using RetiroDelPuntoDeVentaDto = IngenIA365ERP.Application.Inventory.Cash.RetiroDelPuntoDeVentaDto;
using SesionAbiertaDto = IngenIA365ERP.Application.Inventory.Cash.SesionAbiertaDto;

namespace IngenIA365ERP.Application.Tests.Receipts.Sessions;

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas, paso 4, <c>Caja.CierreDelDiaUnico</c>): con el cierre único y la oficina concentrando en su caja
/// principal, cerrar el día de un punto de recaudo cierra el de toda la oficina, también el de sus puntos de venta (ligado al cierre de Recaudo), sólo si
/// la lista de verificación está completa; reabrirlo reabre todo junto. Sin el cierre único, el cierre de siempre. El punto de venta lo simula el
/// <c>ISender</c>: Recaudo no lee sus tablas. (nuevo)
/// </summary>
public class CierreDelDiaDeLaOficinaTests
{
    private readonly CajaDePrueba _c = new();
    private readonly List<DiaDelPuntoDeVentaParaRecaudoDto> _delPunto = [];
    private readonly List<RetiroDelPuntoDeVentaDto> _retiros = [];
    private readonly List<ExecuteDayCloseCommand> _cierresDelPunto = [];
    private readonly List<ReopenDayCloseCommand> _reaperturasDelPunto = [];
    private readonly List<CloseCollectionPointDayCommand> _cierresDeRecaudo = [];
    private readonly Guid _puntoDeVenta = Guid.NewGuid();

    public CierreDelDiaDeLaOficinaTests()
    {
        _c.Sender.Send(Arg.Any<CloseCollectionPointDayCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _cierresDeRecaudo.Add(ci.Arg<CloseCollectionPointDayCommand>());
            return _c.CerrarDia().Handle(ci.Arg<CloseCollectionPointDayCommand>(), default);
        });
        _c.Sender.Send(Arg.Any<ReopenCollectionPointDayCommand>(), Arg.Any<CancellationToken>())
            .Returns(ci => _c.ReabrirDia().Handle(ci.Arg<ReopenCollectionPointDayCommand>(), default));
        _c.Sender.Send(Arg.Any<ListPosDaysForReceiptsQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto> lista = _delPunto.ToList();
            return Task.FromResult(Result.Success(lista));
        });
        _c.Sender.Send(Arg.Any<ListPosWithdrawalsToSafeQuery>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            IReadOnlyList<RetiroDelPuntoDeVentaDto> lista = _retiros.ToList();
            return Task.FromResult(Result.Success(lista));
        });
        _c.Sender.Send(Arg.Any<ExecuteDayCloseCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var q = ci.Arg<ExecuteDayCloseCommand>();
            _cierresDelPunto.Add(q);
            return Task.FromResult(Result.Success(CierreDelPunto(q.OperatingDate)));
        });
        _c.Sender.Send(Arg.Any<ReopenDayCloseCommand>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _reaperturasDelPunto.Add(ci.Arg<ReopenDayCloseCommand>());
            return Task.FromResult(Result.Success(CierreDelPunto(EscenarioDeRecaudo.Hoy)));
        });
    }

    private static CierreDelPuntoDeVentaDto CierreDelPunto(DateOnly dia) =>
        new(Guid.NewGuid(), new IngenIA365ERP.Application.Inventory.Documents.ReferenciaDto(Guid.NewGuid(), "ALM", "Almacén"), dia, 1,
            IngenIA365ERP.Domain.Enums.Inventory.DayCloseStatus.Closed, DateTime.UtcNow, "Supervisor", null, null, 0m, ClosedFromReceipts: true);

    private CierreDelDiaDeLaOficina Oficina() => new(_c.E.Db, _c.E.Alcance, _c.E.Parametros, _c.E.Reloj, _c.Sender);

    /// <summary>La oficina A concentra en su caja principal (<c>C2</c>) y rige el cierre del día único.</summary>
    private void CierreUnico()
    {
        _c.C2.IsMainCashBox = true;
        _c.Boveda.Mode = VaultMode.MainCashBox;
        _c.Boveda.MainCashBoxId = _c.C2.Id;
        _c.E.Db.SaveChanges();
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoConcentrar);
        _c.E.Parametro(ParametrosDeRecaudoYTesoreria.CajaCierreDelDiaUnico, "true");
    }

    /// <summary>Abre y cierra cuadrada la caja <c>C1</c> de la cajera; queda el supervisor.</summary>
    private async Task CajaCerradaAsync()
    {
        var sesion = await _c.AbrirAsync();
        await _c.Contar().Handle(new RegisterClosingCountCommand(sesion.PublicId, [_c.EnBilletes(null, (_c.B50, 10))]), default);
        _c.E.Como(_c.E.Supervisor);
    }

    private void DiaDelPuntoDeVenta(bool cajaAbierta = false, Guid? cierre = null, Guid? deRecaudo = null) =>
        _delPunto.Add(new DiaDelPuntoDeVentaParaRecaudoDto(_puntoDeVenta, "ALM", "Almacén", 1,
            cajaAbierta ? [new SesionAbiertaDto(Guid.NewGuid(), "CAJA1", "Cajera del almacén")] : [], [], cierre, deRecaudo));

    private CollectionPointDay Dia(int punto) =>
        _c.E.Db.CollectionPointDays.AsNoTracking().Single(d => d.CollectionPointId == punto && d.BusinessDate == EscenarioDeRecaudo.Hoy);

    [Fact]
    public async Task Sin_el_cierre_unico_cierra_solo_el_punto_como_siempre()
    {
        await CajaCerradaAsync();
        DiaDelPuntoDeVenta();
        var clave = Guid.NewGuid();

        var lista = await Oficina().ListaAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, default);
        var r = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, clave, default);

        lista.Value.Applies.Should().BeFalse();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        _cierresDeRecaudo.Should().ContainSingle().Which.OperationKey.Should().Be(clave, "es el comando de siempre con la clave de la petición");
        _cierresDelPunto.Should().BeEmpty("sin el cierre único el punto de venta cierra su día");
    }

    [Fact]
    public async Task Con_una_caja_del_punto_de_venta_abierta_no_cierra_nada_y_dice_lo_que_falta()
    {
        CierreUnico();
        await CajaCerradaAsync();
        DiaDelPuntoDeVenta(cajaAbierta: true);

        var lista = await Oficina().ListaAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, default);
        var r = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, Guid.NewGuid(), default);

        lista.Value.Applies.Should().BeTrue();
        lista.Value.Ready.Should().BeFalse();
        lista.Value.Steps.Should().Contain(p => p.Area == "Punto de venta" && p.State == EstadoEnElCierreDeLaOficina.Falta && p.Detail.Contains("CAJA1"));
        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoDiaDeLaOficinaPendiente);
        Dia(_c.Punto.Id).Status.Should().Be(CollectionPointDayStatus.Open, "con algo pendiente no se cierra nada");
        _cierresDelPunto.Should().BeEmpty();
    }

    [Fact]
    public async Task Con_todo_listo_cierra_los_puntos_de_recaudo_y_el_punto_de_venta_ligado_al_cierre_de_recaudo()
    {
        CierreUnico();
        await CajaCerradaAsync();
        var otro = _c.E.Punto("P2");
        _c.E.Db.CollectionPointDays.Add(new CollectionPointDay { CollectionPointId = otro.Id, BusinessDate = EscenarioDeRecaudo.Hoy });
        await _c.E.Db.SaveChangesAsync();
        DiaDelPuntoDeVenta();
        _retiros.Add(new RetiroDelPuntoDeVentaDto(Guid.NewGuid(), "MC-7", EscenarioDeRecaudo.Hoy, 80_000, _c.Efectivo.Id, "CAJA1", "Almacén",
            _c.E.CajeraBis.Id, "Cajera del almacén", true, DateTime.UtcNow));
        var clave = Guid.NewGuid();

        var lista = await Oficina().ListaAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, default);
        var r = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, clave, default);

        lista.Value.Ready.Should().BeTrue("la entrega por recibir es un aviso, no impide cerrar");
        lista.Value.Steps.Should().Contain(p => p.State == EstadoEnElCierreDeLaOficina.Aviso && p.Detail.StartsWith("1 entrega(s) por recibir"));
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        Dia(_c.Punto.Id).Status.Should().Be(CollectionPointDayStatus.Closed);
        Dia(otro.Id).Status.Should().Be(CollectionPointDayStatus.Closed, "el día de la oficina cierra todos sus puntos de recaudo");
        var delPunto = _cierresDelPunto.Should().ContainSingle().Subject;
        delPunto.DesdeRecaudo.Should().BeTrue();
        delPunto.PointOfSalePublicId.Should().Be(_puntoDeVenta);
        delPunto.ReceiptsDayClosePublicId.Should().Be(r.Value.PublicId, "el cierre del punto de venta queda ligado al del punto elegido");
        delPunto.OperationKey.Should().Be(CajaUnica.Derivada(clave, $"punto-de-venta:{_puntoDeVenta:N}"));
    }

    [Fact]
    public async Task Un_dia_solo_con_el_punto_de_venta_crea_el_dia_de_recaudo_y_lo_cierra()
    {
        CierreUnico();
        _c.E.Como(_c.E.Supervisor);
        DiaDelPuntoDeVenta();

        var r = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        Dia(_c.Punto.Id).Status.Should().Be(CollectionPointDayStatus.Closed);
        _cierresDelPunto.Should().ContainSingle();
    }

    [Fact]
    public async Task Reabrir_reabre_los_puntos_de_recaudo_y_el_punto_de_venta_juntos()
    {
        CierreUnico();
        await CajaCerradaAsync();
        var otro = _c.E.Punto("P2");
        _c.E.Db.CollectionPointDays.Add(new CollectionPointDay { CollectionPointId = otro.Id, BusinessDate = EscenarioDeRecaudo.Hoy });
        await _c.E.Db.SaveChangesAsync();
        DiaDelPuntoDeVenta();
        var cerrado = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, Guid.NewGuid(), default);
        _delPunto.Clear();
        var cierreDelPunto = Guid.NewGuid();
        DiaDelPuntoDeVenta(cierre: cierreDelPunto, deRecaudo: cerrado.Value.PublicId);

        var r = await Oficina().ReabrirAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, "Faltó un recibo", Guid.NewGuid(), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        Dia(_c.Punto.Id).Status.Should().Be(CollectionPointDayStatus.Open);
        Dia(otro.Id).Status.Should().Be(CollectionPointDayStatus.Open);
        var delPunto = _reaperturasDelPunto.Should().ContainSingle().Subject;
        delPunto.DayClosePublicId.Should().Be(cierreDelPunto);
        delPunto.DesdeRecaudo.Should().BeTrue();
        delPunto.Reason.Should().Be("Faltó un recibo");
    }

    [Fact]
    public async Task Quien_no_tiene_la_oficina_en_su_alcance_no_cierra_el_dia_de_la_oficina_ni_un_dia_que_no_ha_llegado()
    {
        CierreUnico();
        await CajaCerradaAsync();
        DiaDelPuntoDeVenta();

        var manana = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy.AddDays(1), Guid.NewGuid(), default);
        _c.E.Alcance.SoloPuntos(_c.Punto.Id);
        var fuera = await Oficina().CerrarAsync(_c.Punto.PublicId, EscenarioDeRecaudo.Hoy, Guid.NewGuid(), default);

        manana.Error.Code.Should().Be(ErroresDeRecaudo.CodigoDiaQueNoHaLlegado);
        fuera.Error.Code.Should().Be(ErroresDeRecaudo.CodigoDiaDeLaOficinaFueraDeAlcance);
        Dia(_c.Punto.Id).Status.Should().Be(CollectionPointDayStatus.Open);
        _cierresDelPunto.Should().BeEmpty();
    }
}
