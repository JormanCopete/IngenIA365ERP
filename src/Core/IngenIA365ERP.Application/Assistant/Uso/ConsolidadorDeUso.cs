using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Assistant.Uso;

/// <summary>
/// Lleva a <c>ADM_AssistantUsage</c> el uso de un día de la cooperativa actual (feature 041, FR-062). <b>Recalcula el día entero</b> desde los
/// mensajes, así que repetirlo no suma dos veces. Sólo cifras: ni textos ni usuarios.
/// </summary>
public sealed class ConsolidadorDeUso(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa, ILogger<ConsolidadorDeUso> logger)
{
    public async Task ConsolidarAsync(DateOnly dia, CancellationToken ct)
    {
        if (!Guid.TryParse(cooperativa.TenantId, out var tenant)) return;
        var desde = LectorDeSituacionDelAsistente.InicioDelDia(dia);
        var hasta = desde.AddDays(1);
        var delDia = await db.AssistantMessages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Role == AssistantRole.Assistant && m.CreatedAt >= desde && m.CreatedAt < hasta)
            .Select(m => new { m.Model, m.Level, m.Conversation!.UserId, m.InputTokens, m.CacheWriteTokens, m.CacheReadTokens, m.OutputTokens, m.CostUsd })
            .ToListAsync(ct);
        if (delDia.Count == 0) return;

        var filas = await admin.AssistantUsage.Where(u => u.TenantId == tenant && u.Day == dia).ToListAsync(ct);
        foreach (var grupo in delDia.GroupBy(m => (Modelo: m.Model ?? string.Empty, m.Level)))
        {
            var fila = filas.FirstOrDefault(f => f.Model == grupo.Key.Modelo && f.Level == grupo.Key.Level);
            if (fila is null)
            {
                fila = new AssistantUsage { TenantId = tenant, Day = dia, Model = grupo.Key.Modelo, Level = grupo.Key.Level };
                admin.AssistantUsage.Add(fila);
            }
            fila.Questions = grupo.Count();
            fila.Users = grupo.Select(m => m.UserId).Distinct().Count();
            fila.InputTokens = grupo.Sum(m => (long)m.InputTokens);
            fila.CacheWriteTokens = grupo.Sum(m => (long)m.CacheWriteTokens);
            fila.CacheReadTokens = grupo.Sum(m => (long)m.CacheReadTokens);
            fila.OutputTokens = grupo.Sum(m => (long)m.OutputTokens);
            fila.CostUsd = grupo.Sum(m => m.CostUsd);
        }
        try
        {
            await admin.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Dos respuestas a la vez escribieron la misma fila; la siguiente (o la tarea nocturna) recalcula el día completo.
            logger.LogInformation(ex, "[Asistente.UsoConcurrente] {Dia}: lo recalcula la siguiente pasada.", dia);
        }
    }
}
