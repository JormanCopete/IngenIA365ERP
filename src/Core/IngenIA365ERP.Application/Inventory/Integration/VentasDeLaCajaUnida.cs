using IngenIA365ERP.Application.Common.Integration.Inventory;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Sales.Payments;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Integration;

/// <summary>
/// La implementación de Comercial de <see cref="IVentasDeLaCajaUnida"/> (2026-12-02): los pagos de las sesiones del punto de venta unidas a sesiones de
/// Recaudo, con la regla de <c>SesionesDeCaja.EsperadoAsync</c> (documento confirmado, pago vivo), sin los medios de crédito. Sólo lee tablas de Inventario. (nuevo)
/// </summary>
public sealed class VentasDeLaCajaUnida(IApplicationDbContext db) : IVentasDeLaCajaUnida
{
    public async Task<IReadOnlyList<PagoDeLaCajaUnidaDto>> PorSesionesDeRecaudoAsync(IReadOnlyCollection<Guid> sesionesDeRecaudo, CancellationToken ct)
    {
        if (sesionesDeRecaudo.Count == 0) return [];
        var lista = sesionesDeRecaudo.Select(g => (Guid?)g).ToList();
        var filas = await (from s in db.CashSessions.AsNoTracking()
                           join p in db.DocumentPayments.AsNoTracking() on s.Id equals p.CashSessionId
                           join d in db.InventoryDocuments.AsNoTracking() on p.DocumentId equals d.Id
                           where lista.Contains(s.LinkedSessionPublicId) && !p.IsDeleted && d.Status == DocumentStatus.Confirmed
                           orderby p.Id
                           select new { Recaudo = s.LinkedSessionPublicId!.Value, At = d.ConfirmedAt ?? p.CreatedAt, d.Prefix, d.Number, d.CounterpartyPersonId,
                               p.MeansCode, p.MeansClass, p.Direction, p.Amount })
            .ToListAsync(ct);
        return filas.Where(f => !ClasesDeMedio.EsCredito(f.MeansClass))
            .Select(f => new PagoDeLaCajaUnidaDto(f.Recaudo, f.At, VistaDeDocumentos.NumeroVisible(f.Prefix, f.Number) ?? string.Empty, f.CounterpartyPersonId, f.MeansCode,
                f.Direction == PaymentDirection.Refunded, f.Amount))
            .ToList();
    }
}
