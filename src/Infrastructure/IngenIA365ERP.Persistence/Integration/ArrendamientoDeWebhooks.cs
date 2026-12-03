using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Persistence.Integration;

/// <summary>
/// Implementación de <see cref="IArrendamientoDeWebhook"/> (feature 033, I4): como <see cref="ArrendamientoDeEntradas"/>, un <c>UPDATE</c>
/// condicionado por <c>ExecuteUpdateAsync</c> sobre la entrega pendiente, vencida y libre. (nuevo)
/// </summary>
public sealed class ArrendamientoDeWebhooks(ApplicationDbContext db) : IArrendamientoDeWebhook
{
    public async Task<bool> TomarAsync(int entregaId, DateTime ahora, DateTime hasta, CancellationToken ct) =>
        await db.InboundWebhookDeliveries
            .Where(d => d.Id == entregaId && (d.LockedUntil == null || d.LockedUntil < ahora) && d.Status == InboundWebhookStatus.Pending
                        && d.NextAttemptAt != null && d.NextAttemptAt <= ahora)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedUntil, hasta), ct) == 1;
}
