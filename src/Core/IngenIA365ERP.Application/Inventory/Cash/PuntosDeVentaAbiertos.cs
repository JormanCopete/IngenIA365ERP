using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-03 (pedido del dueño): la caja principal de Recaudo ve en vivo los puntos de venta abiertos de su oficina —quién atiende, desde cuándo, cuánto
// ha vendido por medio, cuánto efectivo hay en la caja y cuánto ha retirado—, para saber qué le van a entregar. Informativo: tarjetas y transferencias sólo
// se ven, no se reciben. Esta consulta no tiene ruta y sólo la usa Recaudo del lado del servidor. Las cajas de la caja única no cuentan: lo suyo entra a
// Recaudo con su arqueo. (nuevo)

/// <summary>Lo vendido con un medio en una sesión abierta del punto de venta (ventas menos devoluciones). (nuevo)</summary>
public sealed record VentaDelPuntoPorMedioDto(string Code, string Name, PaymentMeansClass Class, decimal Sold, int PaymentsCount);

/// <summary>
/// Una sesión abierta de una caja del punto de venta. <see cref="CashInRegister"/>: el efectivo que debería haber en la caja ahora (base + ventas − retiros);
/// <see cref="CashWithdrawn"/>: lo retirado de la caja (a la caja fuerte, a consignar o a otra caja). (nuevo)
/// </summary>
public sealed record PuntoDeVentaAbiertoDto(Guid SessionPublicId, string CashRegisterCode, string PointOfSaleName, string CashierName, DateTime OpenedAt,
    int SalesCount, decimal SalesTotal, decimal CreditSalesTotal, decimal CashInRegister, decimal CashWithdrawn, IReadOnlyList<VentaDelPuntoPorMedioDto> ByMeans);

/// <summary>Las sesiones abiertas de las cajas del punto de venta de una oficina, sin las de la caja única. (nuevo)</summary>
public sealed record ListOpenPosSessionsOfBranchQuery(int BranchId) : IRequest<Result<IReadOnlyList<PuntoDeVentaAbiertoDto>>>;

public sealed class ListOpenPosSessionsOfBranchQueryHandler(IApplicationDbContext db, SesionesDeCaja sesiones)
    : IRequestHandler<ListOpenPosSessionsOfBranchQuery, Result<IReadOnlyList<PuntoDeVentaAbiertoDto>>>
{
    public async Task<Result<IReadOnlyList<PuntoDeVentaAbiertoDto>>> Handle(ListOpenPosSessionsOfBranchQuery request, CancellationToken ct)
    {
        var abiertas = await (from s in db.CashSessions.AsNoTracking()
                              join p in db.PointsOfSale.AsNoTracking() on s.PointOfSaleId equals p.Id
                              where s.Status == CashSessionStatus.Open && s.LinkedSessionPublicId == null && p.BranchId == request.BranchId
                              orderby s.OpenedAt
                              select s).ToListAsync(ct);
        if (abiertas.Count == 0) return Result.Success<IReadOnlyList<PuntoDeVentaAbiertoDto>>([]);
        var dtos = await sesiones.DtosAsync(abiertas, ct);
        var nombres = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(m => m.Id, m => m.Name, ct);
        var lista = new List<PuntoDeVentaAbiertoDto>(abiertas.Count);
        for (var i = 0; i < abiertas.Count; i++)
        {
            var (sesion, dto) = (abiertas[i], dtos[i]);
            var esperado = await sesiones.EsperadoAsync(sesion, null, ct);
            var efectivo = esperado.Lines.Where(l => l.Medio.Class == PaymentMeansClass.Cash).ToList();
            var porMedio = esperado.Lines.Where(l => l.Sales != 0m || l.Refunds != 0m)
                .Select(l => new VentaDelPuntoPorMedioDto(l.Medio.Code, nombres.GetValueOrDefault(l.Medio.PaymentMeansId) ?? l.Medio.Code, l.Medio.Class,
                    l.Sales - l.Refunds, l.PaymentsCount))
                .ToList();
            lista.Add(new PuntoDeVentaAbiertoDto(sesion.PublicId, dto.CashRegister.Code, dto.PointOfSale.Name, sesion.CashierName, sesion.OpenedAt,
                dto.SalesCount, dto.SalesTotal, dto.CreditSalesTotal, efectivo.Sum(l => l.Expected), efectivo.Sum(l => l.MovementsOut), porMedio));
        }
        return Result.Success<IReadOnlyList<PuntoDeVentaAbiertoDto>>(lista);
    }
}
