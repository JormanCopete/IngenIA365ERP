using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Persistence.Integration;

/// <summary>
/// Implementación de <see cref="IArrendamientoDeEntrada"/> (feature 033, I2): el <c>UPDATE</c> condicionado como <c>ExecuteUpdateAsync</c>, portable
/// entre PostgreSQL y SQL Server. Se toma antes de cargar la fila, así que no hay entidad seguida que poner al día. (nuevo)
/// </summary>
public sealed class ArrendamientoDeEntradas(ApplicationDbContext db) : IArrendamientoDeEntrada
{
    public async Task<bool> TomarAsync(int transaccionId, DateTime ahora, DateTime hasta, CancellationToken ct) =>
        await db.InboundTransactions
            .Where(t => t.Id == transaccionId && (t.LockedUntil == null || t.LockedUntil < ahora)
                        && (t.Status == InboundTransactionStatus.Received || t.Status == InboundTransactionStatus.Retrying)
                        && t.NextAttemptAt != null && t.NextAttemptAt <= ahora)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedUntil, hasta), ct) == 1;
}
