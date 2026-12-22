using IngenIA365ERP.Application.Assistant.Conversaciones;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Execution;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Assistant;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Application.Assistant.Uso;

/// <summary>
/// El mantenimiento diario del asistente en una cooperativa (feature 041, FR-072, plan §4): vacía el texto que pasó su retención y concilia el
/// consumo de los últimos días. Sin ruta. Corre aunque el módulo esté apagado: apagarlo no alarga lo que se conserva. Repetirlo no cambia nada.
/// </summary>
public sealed record MaintainAssistantCommand : IRequest<Result<MantenimientoDelAsistente>>;

public sealed record MantenimientoDelAsistente(int ConversacionesDepuradas) : IResultadoConEfecto
{
    public bool HuboEfecto => ConversacionesDepuradas > 0;
}

public sealed class MaintainAssistantCommandHandler(IApplicationDbContext db, ILectorDeParametros parametros, ConsolidadorDeUso consolidador, IDateTimeService reloj)
    : IRequestHandler<MaintainAssistantCommand, Result<MantenimientoDelAsistente>>
{
    private const int Tanda = 200;
    private const int DiasQueConcilia = 3;

    public async Task<Result<MantenimientoDelAsistente>> Handle(MaintainAssistantCommand request, CancellationToken ct)
    {
        var retencion = await parametros.LeerComoAsync<int>(ParametrosDelAsistente.Modulo, ParametrosDelAsistente.RetencionEnDias, reloj.HoyLocal, ct: ct);
        if (retencion.IsFailure) return Result.Failure<MantenimientoDelAsistente>(retencion.Error);
        var limite = reloj.UtcNow.AddDays(-retencion.Value);
        var depuradas = 0;
        while (true)
        {
            var vencidas = await db.AssistantConversations.Include(c => c.Messages)
                .Where(c => c.TextPurgedAt == null && c.LastMessageAt < limite).OrderBy(c => c.Id).Take(Tanda).ToListAsync(ct);
            if (vencidas.Count == 0) break;
            await DepuradorDeTexto.DepurarAsync(db, vencidas, reloj.UtcNow, ct);
            await db.SaveChangesAsync(ct);
            depuradas += vencidas.Count;
        }

        // En una conversación que sigue viva, lo viejo se vacía igual: la retención es de cada mensaje.
        while (true)
        {
            var viejos = await db.AssistantMessages.Where(m => m.Text != null && m.CreatedAt < limite).OrderBy(m => m.Id).Take(Tanda).ToListAsync(ct);
            if (viejos.Count == 0) break;
            var ids = viejos.Select(m => m.Id).ToList();
            foreach (var m in viejos) m.DepurarTexto();
            foreach (var f in await db.AssistantFeedback.Where(f => ids.Contains(f.MessageId) && f.Comment != null).ToListAsync(ct)) f.DepurarTexto();
            await db.SaveChangesAsync(ct);
        }
        for (var i = 0; i < DiasQueConcilia; i++) await consolidador.ConsolidarAsync(reloj.HoyLocal.AddDays(-i), ct);
        return Result.Success(new MantenimientoDelAsistente(depuradas));
    }
}

/// <summary>La tarea programada <c>asistente.mantenimiento</c>: una vez al día por cooperativa.</summary>
public sealed class TareaDeMantenimientoDelAsistente : ITareaProgramada
{
    public const string NombreDeLaTarea = "asistente.mantenimiento";

    public string Nombre => NombreDeLaTarea;

    public bool DebeCorrer(DateTimeOffset ahoraLocal, DateTimeOffset? ultimaCorrida) =>
        ultimaCorrida is null || DateOnly.FromDateTime(ultimaCorrida.Value.DateTime) < DateOnly.FromDateTime(ahoraLocal.DateTime);

    public async Task EjecutarAsync(IServiceProvider servicios, CancellationToken ct) =>
        await servicios.GetRequiredService<ISender>().Send(new MaintainAssistantCommand(), ct);
}
