using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

// 2026-12-04 (pedido del dueño, fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo): las Cajas del día de Recaudo muestran también las cajas del punto de
// venta —las unidas a una caja de Recaudo en la caja única y las sueltas— con su estado y el efectivo que debería haber en cada una. Esta consulta no tiene
// ruta y sólo la usa Recaudo del lado del servidor, que decide qué oficinas ve quien pregunta. (nuevo)

/// <summary>
/// Una sesión de una caja del punto de venta vista desde Recaudo. <see cref="CashInRegister"/>: el efectivo que debería haber en la caja ahora (base + ventas
/// − retiros; cerrada, lo que quedó). <see cref="CashWithdrawn"/>: lo que ya salió de la caja (a la caja fuerte, a la caja principal, a consignar o a otra
/// caja). <see cref="LinkedSessionPublicId"/>: la sesión de Recaudo con la que va en la caja única, o nula si es suelta. (nuevo)
/// </summary>
public sealed record CajaDelPuntoDeVentaParaRecaudoDto(Guid SessionPublicId, Guid? LinkedSessionPublicId, int BranchId, int CashierUserId,
    DateOnly OperatingDate, string PointOfSaleCode, string PointOfSaleName, string CashRegisterCode, string CashierName, bool Open, DateTime OpenedAt,
    DateTime? ClosedAt, decimal OpeningBase, string BaseMode, bool IsBlindCount, int SalesCount, decimal SalesTotal, decimal CashInRegister,
    decimal CashWithdrawn);

/// <summary>
/// Las sesiones del punto de venta del día <see cref="Day"/> más las que siguen abiertas de cualquier día, de las oficinas <see cref="BranchIds"/> (nulo:
/// todas), más las unidas a las sesiones de Recaudo <see cref="LinkedTo"/> sin mirar la oficina. (nuevo)
/// </summary>
public sealed record ListPosSessionsForReceiptsQuery(IReadOnlyCollection<int>? BranchIds, DateOnly Day, IReadOnlyCollection<Guid>? LinkedTo = null)
    : IRequest<Result<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>>>;

public sealed class ListPosSessionsForReceiptsQueryHandler(IApplicationDbContext db, SesionesDeCaja sesiones)
    : IRequestHandler<ListPosSessionsForReceiptsQuery, Result<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>>>
{
    private const int Maximo = 200;

    public async Task<Result<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>>> Handle(ListPosSessionsForReceiptsQuery request, CancellationToken ct)
    {
        var oficinas = request.BranchIds?.ToList();
        var unidas = request.LinkedTo?.ToList() ?? [];
        var filas = await (from s in db.CashSessions.AsNoTracking()
                           join p in db.PointsOfSale.AsNoTracking().IgnoreQueryFilters() on s.PointOfSaleId equals p.Id
                           where ((s.OperatingDate == request.Day || s.Status == CashSessionStatus.Open)
                                  && (oficinas == null || oficinas.Contains(p.BranchId)))
                                 || (s.LinkedSessionPublicId != null && unidas.Contains(s.LinkedSessionPublicId.Value))
                           orderby s.Id descending
                           select new { Sesion = s, p.BranchId }).Take(Maximo).ToListAsync(ct);
        if (filas.Count == 0) return Result.Success<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>>([]);

        var lista = filas.Select(f => f.Sesion).ToList();
        var dtos = await sesiones.DtosAsync(lista, ct);
        var resultado = new List<CajaDelPuntoDeVentaParaRecaudoDto>(lista.Count);
        for (var i = 0; i < lista.Count; i++)
        {
            var (sesion, dto) = (lista[i], dtos[i]);
            var (efectivo, retirado) = await EfectivoAsync(sesiones, sesion, ct);
            resultado.Add(new CajaDelPuntoDeVentaParaRecaudoDto(sesion.PublicId, sesion.LinkedSessionPublicId, filas[i].BranchId, sesion.CashierUserId,
                sesion.OperatingDate, dto.PointOfSale.Code, dto.PointOfSale.Name, dto.CashRegister.Code, sesion.CashierName, sesion.EstaAbierta,
                sesion.OpenedAt, sesion.ClosedAt, sesion.OpeningBase, sesion.BaseMode, sesion.IsBlindCount, dto.SalesCount, dto.SalesTotal, efectivo,
                retirado));
        }
        return Result.Success<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>>(resultado
            .OrderByDescending(c => c.OperatingDate).ThenBy(c => c.PointOfSaleCode).ThenBy(c => c.CashRegisterCode).ToList());
    }

    /// <summary>El efectivo que debería haber en la caja y lo que ya salió de ella, sumando los medios de clase efectivo.</summary>
    public static async Task<(decimal EnLaCaja, decimal Retirado)> EfectivoAsync(SesionesDeCaja sesiones, CashSession sesion, CancellationToken ct)
    {
        var esperado = await sesiones.EsperadoAsync(sesion, null, ct);
        var efectivo = esperado.Lines.Where(l => l.Medio.Class == PaymentMeansClass.Cash).ToList();
        return (efectivo.Sum(l => l.Expected), efectivo.Sum(l => l.MovementsOut));
    }
}
