using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using IngenIA365ERP.Application.Assistant.Common;
using IngenIA365ERP.Application.Assistant.Conocimiento;
using IngenIA365ERP.Application.Assistant.Lecturas;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Application.Assistant.Uso;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Assistant;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Assistant.Conversaciones;

/// <summary>
/// Responde una pregunta ya recibida y va entregando los eventos (feature 041, plan §3.1). Si ya tenía respuesta (el panel repitió la petición) la
/// devuelve sin volver a llamar al modelo. Si quien pregunta corta, lo escrito hasta ahí queda guardado.
/// </summary>
/// <param name="Level">El nivel que decidió <see cref="AskAssistantCommand"/>.</param>
public sealed record AnswerQuestionStream(
    Guid ConversationPublicId, Guid MessagePublicId, TextoPrivado Text, PantallaDelUsuario Screen, int Level, string? Aviso) : IStreamRequest<EventoDelAsistente>;

public sealed class AnswerQuestionStreamHandler(
    IApplicationDbContext db, IAdminDbContext admin, LectorDeSituacionDelAsistente situacion, OrquestadorDelAsistente orquestador, BaseDeConocimiento conocimiento,
    MemoriaCorta memoria, ConsolidadorDeUso consolidador, ICurrentUserPermissions permisos, IDateTimeService reloj, IServiceProvider servicios,
    ILogger<AnswerQuestionStreamHandler> logger) : IStreamRequestHandler<AnswerQuestionStream, EventoDelAsistente>
{
    private const int TurnosQueSeRecuerdan = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async IAsyncEnumerable<EventoDelAsistente> Handle(AnswerQuestionStream request, [EnumeratorCancellation] CancellationToken ct)
    {
        // El trabajo corre aparte del que lee para poder guardar lo escrito aunque quien pregunta corte: un iterador no puede hacer las dos cosas.
        var canal = System.Threading.Channels.Channel.CreateUnbounded<EventoDelAsistente>(new UnboundedChannelOptions { SingleReader = true });
        var trabajo = ProducirAsync(request, canal.Writer, ct);
        try
        {
            await foreach (var evento in canal.Reader.ReadAllAsync(CancellationToken.None)) yield return evento;
        }
        finally
        {
            await trabajo;
        }
    }

    private async Task ProducirAsync(AnswerQuestionStream request, ChannelWriter<EventoDelAsistente> salida, CancellationToken ct)
    {
        try
        {
            await ResponderAsync(request, salida, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "[Asistente.Fallo] La pregunta {Mensaje} no se pudo responder.", request.MessagePublicId);
            var error = ErroresDelAsistente.NoDisponible();
            salida.TryWrite(new EventoError(error.Code, error.Message));
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("[Asistente.Cancelada] Quien preguntó cerró {Mensaje} antes de empezar la respuesta.", request.MessagePublicId);
        }
        finally
        {
            salida.TryComplete();
        }
    }

    private async Task ResponderAsync(AnswerQuestionStream request, ChannelWriter<EventoDelAsistente> salida, CancellationToken ct)
    {
        var leida = await situacion.LeerAsync(ct);
        if (leida.IsFailure) { salida.TryWrite(new EventoError(leida.Error.Code, leida.Error.Message)); return; }
        var s = leida.Value;
        var pregunta = await db.AssistantMessages.Include(m => m.Conversation).FirstOrDefaultAsync(m => m.PublicId == request.MessagePublicId
            && m.Conversation!.PublicId == request.ConversationPublicId && m.Conversation.UserId == s.UserId && m.Role == AssistantRole.User, ct);
        if (pregunta is null)
        {
            var error = ErroresDelAsistente.MensajeNoEncontrado();
            salida.TryWrite(new EventoError(error.Code, error.Message));
            return;
        }
        var conversacion = pregunta.Conversation!;

        var guardada = await db.AssistantMessages.AsNoTracking().FirstOrDefaultAsync(m => m.ReplyToMessageId == pregunta.Id, ct);
        if (guardada is not null)
        {
            if (guardada.StopReason == AssistantStopReason.Failed)
            {
                var fallo = ErroresDelAsistente.NoDisponible();
                salida.TryWrite(new EventoError(fallo.Code, fallo.Message));
                return;
            }
            salida.TryWrite(new EventoFin(guardada.PublicId, guardada.Text ?? "Esa respuesta ya se entregó y su texto no se guarda.", guardada.IsDoubtful,
                guardada.StopReason == AssistantStopReason.Cancelled, Fuentes(guardada.SourcesJson), request.Aviso));
            return;
        }

        // El historial y la tabla de equivalencias: de la base si la empresa guarda el texto; si no, de una memoria corta que se borra sola.
        var corta = s.GuardarTexto ? null : await memoria.LeerAsync(s.Cooperativa, conversacion.PublicId, ct);
        IReadOnlyList<TurnoAnterior> anteriores = corta?.Turnos ?? (await db.AssistantMessages.AsNoTracking()
                .Where(m => m.ConversationId == conversacion.Id && m.Sequence < pregunta.Sequence && m.Text != null)
                .OrderByDescending(m => m.Sequence).Take(TurnosQueSeRecuerdan).Select(m => new { m.Role, m.Text, m.Sequence }).ToListAsync(ct))
            .OrderBy(m => m.Sequence).Select(m => new TurnoAnterior(m.Role, m.Text!)).ToList();
        var enmascarador = EnmascaradorDeIdentidades.Desde(s.GuardarTexto ? conversacion.IdentityMapJson : corta?.Equivalencias);

        var trabajo = new TrabajoDeRespuesta(request.Level, request.Screen, await PermisosAsync(ct), enmascarador);
        var tarifa = await admin.AssistantModelRates.AsNoTracking().Where(r => r.Model == s.Modelo && r.ValidFrom <= reloj.HoyLocal)
            .OrderByDescending(r => r.ValidFrom).FirstOrDefaultAsync(ct);
        if (tarifa is null)
        {
            // Sin tarifa no se puede medir ni topar el gasto: no se responde a ciegas (FR-062).
            logger.LogError("[Asistente.SinTarifa] El modelo {Modelo} no tiene tarifa vigente.", s.Modelo);
            var error = ErroresDelAsistente.NoDisponible();
            salida.TryWrite(new EventoError(error.Code, error.Message));
            return;
        }

        var texto = request.Text.Leer().Trim();
        var r = await orquestador.ResponderAsync(texto, anteriores, trabajo, s.Modelo, tarifa.Tarifa(), reloj.HoyLocal, e => salida.WriteAsync(e, CancellationToken.None), ct);

        // Desde aquí se guarda aunque quien preguntó ya no esté: lo consumido se cobra y lo escrito se conserva.
        var respuesta = await GuardarAsync(conversacion, pregunta, s, trabajo, r);
        if (corta is not null || !s.GuardarTexto)
            await memoria.GuardarAsync(s.Cooperativa, conversacion.PublicId, new ConversacionCorta(
                [.. anteriores, new(AssistantRole.User, texto), new(AssistantRole.Assistant, r.Texto)], enmascarador.AJson()), TurnosQueSeRecuerdan);

        if (r.Motivo == AssistantStopReason.Failed)
        {
            var error = ErroresDelAsistente.NoDisponible();
            salida.TryWrite(new EventoError(error.Code, error.Message));
        }
        else
        {
            salida.TryWrite(new EventoFin(respuesta.PublicId, r.Texto, r.Dudosa, r.Motivo is AssistantStopReason.Cancelled or AssistantStopReason.MaxTokens, trabajo.Fuentes, request.Aviso));
        }
        salida.TryComplete();
        await DespuesAsync(s, respuesta, trabajo, r);
    }

    private async Task<AssistantMessage> GuardarAsync(
        AssistantConversation conversacion, AssistantMessage pregunta, SituacionDelAsistente s, TrabajoDeRespuesta trabajo, RespuestaArmada r)
    {
        var datos = new DatosDeRespuesta(s.GuardarTexto && r.Texto.Length > 0 ? r.Texto : null, trabajo.Nivel,
            trabajo.Fuentes.Count == 0 ? null : JsonSerializer.Serialize(trabajo.Fuentes, Json),
            trabajo.Lecturas.Count == 0 ? null : JsonSerializer.Serialize(trabajo.Lecturas, Json),
            s.Modelo, r.Motivo, r.Dudosa, r.Consumo, r.CostoUsd, r.DuracionMs, r.PrimerTextoMs);
        var respuesta = AssistantMessage.Respuesta(conversacion, pregunta, datos, reloj.UtcNow);
        db.AssistantMessages.Add(respuesta);
        if (s.GuardarTexto) conversacion.GuardarEquivalencias(trabajo.Enmascarador.AJson());
        await db.SaveChangesAsync(CancellationToken.None);
        return respuesta;
    }

    /// <summary>Auditoría, consumo de la plataforma y aviso del 80 %. Nada de esto puede tumbar una respuesta ya entregada.</summary>
    private async Task DespuesAsync(SituacionDelAsistente s, AssistantMessage respuesta, TrabajoDeRespuesta trabajo, RespuestaArmada r)
    {
        try
        {
            // Primero el gasto: el tope de la plataforma depende de él y un fallo de la auditoría no puede dejarlo sin contar.
            await consolidador.ConsolidarAsync(reloj.HoyLocal, CancellationToken.None);
            await AuditoriaEncadenada.RegistrarAsync(servicios, new AuditLogCommand
            {
                Action = "Assistant.Answered", EntityType = nameof(AssistantMessage), EntityId = respuesta.PublicId.ToString(), Module = ModuloDeAuditoria.Assistant,
                NewValues = new { level = trabajo.Nivel, model = s.Modelo, screen = respuesta.ScreenRoute, stop = r.Motivo.ToString(), doubtful = r.Dudosa, inputTokens = r.Consumo.EntradaTotal, outputTokens = r.Consumo.Salida, costUsd = r.CostoUsd },
                DurationMs = r.DuracionMs,
            }, CancellationToken.None);
            foreach (var lectura in trabajo.Lecturas)
                await AuditoriaEncadenada.RegistrarAsync(servicios, new AuditLogCommand
                {
                    Action = "Assistant.DataRead", EntityType = "Lectura", EntityId = respuesta.PublicId.ToString(), Module = ModuloDeAuditoria.Assistant,
                    NewValues = new { view = lectura.Clave, filters = lectura.Filtros, status = lectura.Estado },
                }, CancellationToken.None);

            var antes = s.Uso.GastoDelMes;
            var ahora = antes + r.CostoUsd;
            var tope = s.Uso.TopeDeLaCooperativa;
            var aviso = tope * ReglasDeUsoDelAsistente.FraccionDeAviso;
            if (tope > 0 && antes < aviso && ahora >= aviso && servicios.GetService<IAlertas>() is { } alertas)
                await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.AsistenteCercaDelTope, "El asistente va llegando al tope del mes",
                    $"El asistente ha gastado US$ {ahora:0.00} de los US$ {tope:0.00} del mes. Al llegar al tope pasa lo que diga «Al llegar al tope» en Administración › Asistente.",
                    DedupKey: $"asistente-tope-{reloj.HoyLocal:yyyyMM}"), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Asistente.DespuesDeResponder] {Mensaje}: la respuesta quedó guardada; la tarea nocturna concilia el consumo.", respuesta.PublicId);
        }
    }

    private async Task<IReadOnlySet<string>> PermisosAsync(CancellationToken ct)
    {
        var propios = (await permisos.ListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // El administrador de la plataforma no lleva códigos: abre todo.
        if (permisos.EsMaestroGlobal)
        {
            propios.UnionWith(conocimiento.Menu.SelectMany(o => o.PermisosDelMenu.Concat(o.PermisosDeAcceso)));
            propios.UnionWith(CatalogoDeLecturasDelAsistente.Todas.Select(l => l.PermisoDeDatosPersonales).OfType<string>());
        }
        return propios;
    }

    internal static IReadOnlyList<FuenteDelAsistente> Fuentes(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<List<FuenteDelAsistente>>(json, Json) ?? [];
}

/// <summary>El hilo de una conversación cuyo texto la empresa no guarda.</summary>
public sealed record ConversacionCorta(IReadOnlyList<TurnoAnterior> Turnos, string? Equivalencias);

/// <summary>Con <c>Asistente.GuardarTexto</c> en No, el hilo vive media hora en la caché para poder repreguntar, y se borra solo.</summary>
public sealed class MemoriaCorta(ICacheService cache)
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(30);

    public Task<ConversacionCorta?> LeerAsync(Guid cooperativa, Guid conversacion, CancellationToken ct) => cache.GetAsync<ConversacionCorta>(Clave(cooperativa, conversacion), ct);

    public Task GuardarAsync(Guid cooperativa, Guid conversacion, ConversacionCorta corta, int turnos) =>
        cache.SetAsync(Clave(cooperativa, conversacion), corta with { Turnos = corta.Turnos.TakeLast(turnos).ToList() }, Vigencia, CancellationToken.None);

    public Task BorrarAsync(Guid cooperativa, Guid conversacion, CancellationToken ct) => cache.RemoveAsync(Clave(cooperativa, conversacion), ct);

    private static string Clave(Guid cooperativa, Guid conversacion) => $"asistente:hilo:{cooperativa:N}:{conversacion:N}";
}
