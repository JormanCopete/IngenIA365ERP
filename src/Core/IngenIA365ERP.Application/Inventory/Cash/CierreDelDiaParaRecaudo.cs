using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-04 (pedido del dueño, fase 2 de las cajas, Caja.CierreDelDiaUnico): con el cierre del día único, Recaudo cierra el día de toda la oficina, también
// el de sus puntos de venta. Recaudo no lee las tablas de Inventario: pregunta aquí qué tiene cada punto ese día y lo cierra con ExecuteDayCloseCommand
// { DesdeRecaudo = true }. Sin ruta. (nuevo)

/// <summary>
/// El día de un punto de venta de la oficina, para el cierre del día de Recaudo: sus sesiones, las abiertas, las diferencias de arqueo por aprobar y su
/// cierre vigente (con el cierre de Recaudo que lo cerró, si fue así). (nuevo)
/// </summary>
public sealed record DiaDelPuntoDeVentaParaRecaudoDto(
    Guid PointOfSalePublicId,
    string Code,
    string Name,
    int Sessions,
    IReadOnlyList<SesionAbiertaDto> OpenSessions,
    IReadOnlyList<string> DifferencesPending,
    Guid? DayClosePublicId,
    Guid? ReceiptsDayClosePublicId);

/// <summary>Los puntos de venta de la oficina <see cref="BranchId"/> con sesiones o con cierre el día <see cref="Day"/>. Sin alcance: lo pide Recaudo. (nuevo)</summary>
public sealed record ListPosDaysForReceiptsQuery(int BranchId, DateOnly Day) : IRequest<Result<IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto>>>;

public sealed class ListPosDaysForReceiptsQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListPosDaysForReceiptsQuery, Result<IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto>>>
{
    public async Task<Result<IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto>>> Handle(ListPosDaysForReceiptsQuery request, CancellationToken ct)
    {
        var puntos = await db.PointsOfSale.AsNoTracking().Where(p => p.BranchId == request.BranchId && !p.IsDeleted)
            .OrderBy(p => p.Code).Select(p => new { p.Id, p.PublicId, p.Code, p.Name }).ToListAsync(ct);
        if (puntos.Count == 0) return Result.Success<IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto>>([]);
        var ids = puntos.Select(p => p.Id).ToList();
        var sesiones = await db.CashSessions.AsNoTracking().Where(s => ids.Contains(s.PointOfSaleId) && s.OperatingDate == request.Day)
            .OrderBy(s => s.Id).ToListAsync(ct);
        var cierres = await db.DayCloses.AsNoTracking()
            .Where(d => ids.Contains(d.PointOfSaleId) && d.OperatingDate == request.Day && d.Status == DayCloseStatus.Closed)
            .Select(d => new { d.PointOfSaleId, d.PublicId, d.ReceiptsDayClosePublicId, d.Version }).ToListAsync(ct);
        var cajas = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters()
            .Where(c => sesiones.Select(s => s.CashRegisterId).Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var idsDeSesiones = sesiones.Select(s => s.Id).ToList();
        var porAprobar = await db.InventoryDocuments.AsNoTracking()
            .Where(d => d.Class == DocumentClass.CashCountDifference && d.Status == DocumentStatus.PendingApproval
                        && d.CashSessionId != null && idsDeSesiones.Contains(d.CashSessionId.Value))
            .OrderBy(d => d.Id).Select(d => new { SesionId = d.CashSessionId!.Value, d.Prefix, d.Number }).ToListAsync(ct);

        var dias = new List<DiaDelPuntoDeVentaParaRecaudoDto>();
        foreach (var p in puntos)
        {
            var suyas = sesiones.Where(s => s.PointOfSaleId == p.Id).ToList();
            var cierre = cierres.Where(c => c.PointOfSaleId == p.Id).MaxBy(c => c.Version);
            if (suyas.Count == 0 && cierre is null) continue;
            var deSusSesiones = suyas.Select(s => s.Id).ToHashSet();
            dias.Add(new DiaDelPuntoDeVentaParaRecaudoDto(p.PublicId, p.Code, p.Name, suyas.Count,
                suyas.Where(s => s.EstaAbierta).Select(s => new SesionAbiertaDto(s.PublicId, cajas.GetValueOrDefault(s.CashRegisterId) ?? string.Empty, s.CashierName))
                    .ToList(),
                porAprobar.Where(d => deSusSesiones.Contains(d.SesionId)).Select(d => VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number) ?? "sin número").ToList(),
                cierre?.PublicId, cierre?.ReceiptsDayClosePublicId));
        }
        return Result.Success<IReadOnlyList<DiaDelPuntoDeVentaParaRecaudoDto>>(dias);
    }
}

/// <summary>
/// <c>GET /api/inventory/day-closes/closed-by-receipts?date=</c> (<c>Inventory.CashSessions.View</c>): los puntos de venta del alcance cuyo día
/// <see cref="Day"/> se cierra desde Recaudo (<c>Caja.CierreDelDiaUnico</c>). La pantalla del cierre del día del punto de venta lo dice y no ofrece
/// cerrarlo. (nuevo)
/// </summary>
public sealed record ListPointsClosedByReceiptsQuery(DateOnly Day) : IRequest<Result<IReadOnlyList<Guid>>>;

public sealed class ListPointsClosedByReceiptsQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeInventario alcanceDeLaPeticion,
    IngenIA365ERP.Application.Receipts.Common.ParametrosDeCaja? parametros = null)
    : IRequestHandler<ListPointsClosedByReceiptsQuery, Result<IReadOnlyList<Guid>>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListPointsClosedByReceiptsQuery request, CancellationToken ct)
    {
        if (parametros is null || !await IngenIA365ERP.Application.Receipts.Common.CierreDelDiaUnico.RigeAsync(parametros, request.Day, ct))
            return Result.Success<IReadOnlyList<Guid>>([]);
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var puntos = await db.PointsOfSale.AsNoTracking().Where(p => !p.IsDeleted).PorPunto(alcance, p => p.Id)
            .Select(p => new { p.PublicId, p.BranchId }).ToListAsync(ct);
        var deRecaudo = new List<Guid>();
        foreach (var oficina in puntos.Select(p => p.BranchId).Distinct())
            if (await IngenIA365ERP.Application.Receipts.Common.CierreDelDiaUnico.LoCierraRecaudoAsync(db, parametros, oficina, request.Day, ct))
                deRecaudo.AddRange(puntos.Where(p => p.BranchId == oficina).Select(p => p.PublicId));
        return Result.Success<IReadOnlyList<Guid>>(deRecaudo);
    }
}
