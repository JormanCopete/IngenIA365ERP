using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Integration;

/// <summary>
/// Feature 039 (B2): el hecho contable de una operación cuyos movimientos no guardan el mensaje que los llevó. Es el caso del desembolso (y de lo que nace
/// de una venta o de un cargo masivo): escribe su movimiento antes de emitir. Se busca por el origen del mensaje, que es la operación, así que sirve también
/// para lo ya registrado. Si la operación emitió varios, manda el que va a Contabilidad.
/// </summary>
public static class HechosDeLasOperaciones
{
    public static async Task<IReadOnlyDictionary<Guid, Guid>> DeAsync(IApplicationDbContext db, IReadOnlyCollection<Guid> operaciones, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(operaciones);
        if (operaciones.Count == 0) return new Dictionary<Guid, Guid>();
        var emitidos = await db.IntegrationMessages.AsNoTracking()
            .Where(m => m.OriginModule == ModulosDeOrigen.Cartera && operaciones.Contains(m.OriginPublicId))
            .Select(m => new
            {
                m.Id, m.PublicId, m.OriginPublicId,
                VaAContabilidad = db.IntegrationMessageDeliveries.Any(e => !e.IsDeleted && e.MessageId == m.Id && e.Destination == IntegrationDestinations.Accounting
                    && e.Status != DeliveryStatus.NotApplicable),
            })
            .ToListAsync(ct);
        return emitidos.GroupBy(m => m.OriginPublicId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.VaAContabilidad).ThenBy(m => m.Id).First().PublicId);
    }
}
