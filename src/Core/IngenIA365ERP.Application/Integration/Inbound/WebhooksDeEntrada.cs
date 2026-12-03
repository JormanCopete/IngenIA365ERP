using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.Connectors;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033, I4 (FR-042, FR-043; plan §3.6; contracts/api-integraciones.md §4): el webhook al integrador. Una entrega por evento
// (COR_InboundWebhookDeliveries) que nace en la misma unidad de trabajo que el cambio de estado; la firma es HMAC-SHA256 con el secreto propio
// del cliente; sale por la única salida HTTP de los conectores (guarda de direcciones y circuito). El webhook avisa: la verdad es la consulta.

/// <summary>Los nombres de los eventos y de qué estado sale cada uno.</summary>
public static class EventosDeWebhook
{
    public const string Facturada = "transaccion.facturada";

    /// <summary>I5: un registro de recaudo con su recibo. Va con la suscripción de «facturada».</summary>
    public const string Aplicada = "transaccion.aplicada";
    public const string EnRevision = "transaccion.en_revision";
    public const string Detenida = "transaccion.detenida";
    public const string Avisada = "transaccion.avisada";
    public const string Prueba = "prueba";

    public static string Nombre(InboundWebhookEvents e) => e switch
    {
        InboundWebhookEvents.Invoiced => Facturada,
        InboundWebhookEvents.InReview => EnRevision,
        InboundWebhookEvents.Stopped => Detenida,
        InboundWebhookEvents.Notified => Avisada,
        _ => throw new ArgumentOutOfRangeException(nameof(e), e, "Un solo evento."),
    };

    /// <summary>El evento que dispara llegar a un estado; los demás estados no avisan.</summary>
    public static InboundWebhookEvents? DelEstado(InboundTransactionStatus s) => s switch
    {
        InboundTransactionStatus.Invoiced or InboundTransactionStatus.Applied => InboundWebhookEvents.Invoiced,
        InboundTransactionStatus.InReview => InboundWebhookEvents.InReview,
        InboundTransactionStatus.Stopped => InboundWebhookEvents.Stopped,
        _ => null,
    };
}

/// <summary>
/// La firma del webhook: <c>X-Ingenia-Signature: t={unix},v1={hex(HMAC-SHA256(secreto, t + "." + cuerpo))}</c>, con el secreto y el cuerpo en
/// UTF-8 y el hex en minúsculas. Pura: el manual del integrador trae el mismo vector de prueba que fija la prueba unitaria.
/// </summary>
public static class FirmaDeWebhook
{
    public const string Cabecera = "X-Ingenia-Signature";
    public const string CabeceraDeEvento = "X-Ingenia-Event-Id";

    public static string Firmar(string secreto, long unix, string cuerpo)
    {
        var t = unix.ToString(CultureInfo.InvariantCulture);
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes($"{t}.{cuerpo}"));
        return $"t={t},v1={Convert.ToHexStringLower(mac)}";
    }

    /// <summary>Lo que hace el integrador al recibir: misma firma (en tiempo constante) y a lo sumo <paramref name="tolerancia"/> de diferencia.</summary>
    public static bool Verificar(string secreto, string cabecera, string cuerpo, DateTimeOffset ahora, TimeSpan tolerancia)
    {
        var partes = cabecera.Split(',', StringSplitOptions.TrimEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        if (!partes.TryGetValue("t", out var t) || !partes.TryGetValue("v1", out var v1)
            || !long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var unix)) return false;
        if (Math.Abs(ahora.ToUnixTimeSeconds() - unix) > tolerancia.TotalSeconds) return false;
        var esperada = Encoding.ASCII.GetBytes(Firmar(secreto, unix, cuerpo));
        return CryptographicOperations.FixedTimeEquals(esperada, Encoding.ASCII.GetBytes($"t={t},v1={v1}"));
    }
}

/// <summary>Las esperas entre intentos de un webhook: 1, 5, 30 min, 2, 6, 12 y 24 h; si el octavo intento falla, la entrega queda Fallida.</summary>
public static class EsperasDeWebhook
{
    private static readonly TimeSpan[] Esperas =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6),
        TimeSpan.FromHours(12), TimeSpan.FromHours(24),
    ];

    public static readonly TimeSpan Arrendamiento = TimeSpan.FromMinutes(2);
    public const int SegundosDeEspera = 10;

    /// <summary>La espera tras el intento número <paramref name="intento"/> (desde 1) que falló; <c>null</c> = no hay más intentos.</summary>
    public static TimeSpan? Tras(int intento) => intento >= 1 && intento <= Esperas.Length ? Esperas[intento - 1] : null;

    public static int MaximoDeIntentos => Esperas.Length + 1;
}

/// <summary>
/// Encola la entrega de un evento si el cliente tiene webhook (URL y secreto) y está suscrito a ese evento. Agrega a la unidad de trabajo; no
/// guarda. Lo llaman <see cref="RegistroDeEntrada.CambiarEstado"/> (con el cliente cargado) y la confirmación del aviso.
/// </summary>
public static class ColaDeWebhooks
{
    public static InboundWebhookDelivery? Encolar(IApplicationDbContext db, InboundTransaction transaccion, InboundWebhookEvents evento, DateTime ahora,
        string? nombre = null)
    {
        var cliente = transaccion.InboundClient;
        if (cliente is null || string.IsNullOrWhiteSpace(cliente.WebhookUrl) || cliente.WebhookSecretProtected is null
            || (cliente.WebhookEvents & evento) == 0) return null;
        var entrega = new InboundWebhookDelivery
        {
            Transaction = transaccion, EventType = nombre ?? EventosDeWebhook.Nombre(evento), Status = InboundWebhookStatus.Pending, NextAttemptAt = ahora,
            CreatedAt = ahora, CreatedBy = "integracion",
        };
        db.InboundWebhookDeliveries.Add(entrega);
        return entrega;
    }

    /// <summary>Las pendientes con la espera cumplida y libres, las más viejas primero.</summary>
    public static async Task<IReadOnlyList<Guid>> ElegiblesAsync(IApplicationDbContext db, DateTime ahora, int tanda, CancellationToken ct) =>
        await db.InboundWebhookDeliveries.AsNoTracking()
            .Where(d => d.Status == InboundWebhookStatus.Pending && d.NextAttemptAt != null && d.NextAttemptAt <= ahora
                        && (d.LockedUntil == null || d.LockedUntil < ahora))
            .OrderBy(d => d.NextAttemptAt).Select(d => d.PublicId).Take(Math.Max(1, tanda)).ToListAsync(ct);

    /// <summary>Publica, después del commit, las entregas pendientes de una transacción (la cola las toma ya; si no, el barrido).</summary>
    public static async Task AvisarPendientesAsync(IApplicationDbContext db, PublicacionDeAvisos? publicacion, int transaccionId, string origen,
        CancellationToken ct)
    {
        if (publicacion is null) return;
        var ids = await db.InboundWebhookDeliveries.AsNoTracking()
            .Where(d => d.TransactionId == transaccionId && d.Status == InboundWebhookStatus.Pending).Select(d => d.PublicId).ToListAsync(ct);
        foreach (var id in ids) publicacion.AvisarTrasElCommit(TiposDeAviso.EntradaWebhook, id, origen);
    }
}

/// <summary>El arrendamiento por fila de una entrega (como el de la transacción): <c>ExecuteUpdateAsync</c> condicionado, antes de cargarla.</summary>
public interface IArrendamientoDeWebhook
{
    Task<bool> TomarAsync(int entregaId, DateTime ahora, DateTime hasta, CancellationToken ct);
}

/// <summary>El cuerpo del webhook: corto y sin datos personales; quien quiera más consulta.</summary>
public static class CuerpoDeWebhook
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Armar(Guid eventId, string evento, InboundTransaction t, DateTime en) => JsonSerializer.Serialize(new
    {
        evento,
        eventId,
        transactionId = t.ExternalTransactionId,
        estado = EstadosDeEntrada.Nombre(t.Status),
        motivo = t.StatusReasonCode,
        factura = t.SalesDocumentNumber,
        recibo = t.ReceiptNumber,
        aviso = EstadosDeEntrada.Aviso(t.NoticeStatus),
        en = DateTime.SpecifyKind(en, DateTimeKind.Utc),
        consulta = RutasDeEntrada.Consulta(t.ExternalTransactionId),
    }, Json);

    public static string Prueba(Guid eventId, DateTime en) => JsonSerializer.Serialize(new
    {
        evento = EventosDeWebhook.Prueba,
        eventId,
        en = DateTime.SpecifyKind(en, DateTimeKind.Utc),
        mensaje = "Prueba del webhook: verifique la firma y responda 2xx.",
    }, Json);
}

// ---------------------------------------------------------------- entrega

public sealed record ResultadoDeWebhookDto(bool Intentado, string Estado, int? Codigo);

/// <summary>Un intento de entrega. Idempotente: si no está pendiente, vencida y libre, no hace nada.</summary>
public sealed record DeliverInboundWebhookCommand(Guid PublicId) : IRequest<Result<ResultadoDeWebhookDto>>;

public sealed class DeliverInboundWebhookCommandHandler(
    IApplicationDbContext db,
    IEjecutorDeConector http,
    ProtectorDeSecretosDeWebhook protector,
    IArrendamientoDeWebhook arrendamiento,
    IDateTimeService reloj,
    ILogger<DeliverInboundWebhookCommandHandler> logger) : IRequestHandler<DeliverInboundWebhookCommand, Result<ResultadoDeWebhookDto>>
{
    public async Task<Result<ResultadoDeWebhookDto>> Handle(DeliverInboundWebhookCommand request, CancellationToken ct)
    {
        var ahora = reloj.UtcNow;
        var fila = await db.InboundWebhookDeliveries.AsNoTracking().Where(d => d.PublicId == request.PublicId)
            .Select(d => new { d.Id, d.Status }).FirstOrDefaultAsync(ct);
        if (fila is null) return Result.Failure<ResultadoDeWebhookDto>(ErroresDeWebhook.NoExiste());
        if (fila.Status != InboundWebhookStatus.Pending || !await arrendamiento.TomarAsync(fila.Id, ahora, ahora + EsperasDeWebhook.Arrendamiento, ct))
            return Result.Success(new ResultadoDeWebhookDto(false, EstadosDeWebhook.Nombre(fila.Status), null));

        var entrega = await db.InboundWebhookDeliveries.Include(d => d.Transaction).ThenInclude(t => t!.InboundClient)
            .FirstAsync(d => d.Id == fila.Id, ct);
        var t = entrega.Transaction!;
        var cliente = t.InboundClient!;
        entrega.Attempts++;

        RespuestaHttp respuesta;
        if (string.IsNullOrWhiteSpace(cliente.WebhookUrl) || cliente.WebhookSecretProtected is null
            || !Uri.TryCreate(cliente.WebhookUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            // Se retiró el webhook después de encolar: no hay a dónde mandar; queda Fallida y visible.
            respuesta = new RespuestaHttp(0, null, 0, "El cliente ya no tiene webhook (URL https y secreto).", DireccionBloqueada: true);
        }
        else
        {
            var cuerpo = CuerpoDeWebhook.Armar(entrega.PublicId, entrega.EventType, t, entrega.CreatedAt);
            respuesta = await http.EjecutarAsync(Solicitud(url, protector.Revelar(cliente.WebhookSecretProtected), entrega.PublicId, cuerpo,
                new DateTimeOffset(DateTime.SpecifyKind(ahora, DateTimeKind.Utc)).ToUnixTimeSeconds(), cliente.PublicId), ct);
        }

        var despues = reloj.UtcNow;
        entrega.LastHttpStatus = respuesta.Codigo == 0 ? null : respuesta.Codigo;
        entrega.LockedUntil = null;
        entrega.UpdatedAt = despues;
        entrega.UpdatedBy = "integracion";
        string resultado;
        if (respuesta.EsExito)
        {
            entrega.Status = InboundWebhookStatus.Delivered;
            entrega.DeliveredAt = despues;
            entrega.NextAttemptAt = null;
            resultado = "Entregado";
        }
        else if (!respuesta.DireccionBloqueada && EsperasDeWebhook.Tras(entrega.Attempts) is { } espera)
        {
            entrega.NextAttemptAt = despues + espera;
            resultado = "Reintentar";
        }
        else
        {
            entrega.Status = InboundWebhookStatus.Failed;
            entrega.NextAttemptAt = null;
            resultado = "Fallido";
            logger.LogWarning("[Integracion.Webhook.Fallido] {Entrega} {Evento} tras {Intentos} intentos: {Codigo} {Error}", entrega.PublicId,
                entrega.EventType, entrega.Attempts, respuesta.Codigo, respuesta.Error);
        }

        RegistroDeEntrada.Anotar(db, t, despues, InboundEventType.WebhookAttempt, publico: false, resultado: resultado, duracionMs: respuesta.DuracionMs,
            codigo: respuesta.Codigo == 0 ? "SinRespuesta" : respuesta.Codigo.ToString(CultureInfo.InvariantCulture),
            detalle: new
            {
                evento = entrega.EventType, eventId = entrega.PublicId, intento = entrega.Attempts, host = HostDe(cliente.WebhookUrl),
                codigo = respuesta.Codigo, error = respuesta.Error, proximo = entrega.NextAttemptAt,
            });
        await db.SaveChangesAsync(ct);
        return Result.Success(new ResultadoDeWebhookDto(true, EstadosDeWebhook.Nombre(entrega.Status), respuesta.Codigo == 0 ? null : respuesta.Codigo));
    }

    /// <summary>La solicitud firmada; la comparte la prueba. El circuito es por cliente: un integrador caído no frena a otro.</summary>
    internal static SolicitudHttp Solicitud(Uri url, string secreto, Guid eventId, string cuerpo, long unix, Guid cliente) =>
        new("POST", url, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [FirmaDeWebhook.CabeceraDeEvento] = eventId.ToString("D"),
            [FirmaDeWebhook.Cabecera] = FirmaDeWebhook.Firmar(secreto, unix, cuerpo),
        }, cuerpo, EsperasDeWebhook.SegundosDeEspera, $"INT-WH:{cliente:N}");

    internal static string? HostDe(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;
}

public static class EstadosDeWebhook
{
    public static string Nombre(InboundWebhookStatus s) => s switch
    {
        InboundWebhookStatus.Pending => "Pendiente",
        InboundWebhookStatus.Delivered => "Entregado",
        InboundWebhookStatus.Failed => "Fallido",
        _ => s.ToString(),
    };
}

public static class ErroresDeWebhook
{
    public static Error NoExiste() => new("Integracion.Webhook.NotFound", "La entrega del webhook no existe.");
    public static Error SinWebhook() => new("Integracion.Webhook.NotConfigured",
        "El cliente no tiene webhook: ponga la URL https, guarde y genere el secreto de firma.");
    public static Error NoReenviable() => new("Integracion.Webhook.NotResendable", "Sólo se reenvía una entrega fallida o ya entregada.");
}

/// <summary><c>entrada.webhook</c>: un intento de la entrega del aviso, en la cooperativa del aviso.</summary>
public sealed class ManejadorDeAvisoDeWebhook(ILogger<ManejadorDeAvisoDeWebhook> logger) : IManejadorDeAviso
{
    public string Tipo => TiposDeAviso.EntradaWebhook;

    public async Task ManejarAsync(Aviso aviso, IServiceProvider servicios, CancellationToken ct)
    {
        if (aviso.EntidadComoGuid is not { } entrega) return;
        var r = await servicios.GetRequiredService<ISender>().Send(new DeliverInboundWebhookCommand(entrega), ct);
        if (r.IsFailure)
            logger.LogInformation("[Integracion.Webhook.Cola.SinIntento] {TenantPublicId} {Entrega}: {Codigo}", aviso.Cooperativa, entrega, r.Error.Code);
    }
}

// ---------------------------------------------------------------- reenviar y probar

/// <summary>Vuelve a entregar un evento fallido o ya entregado (mismo <c>X-Ingenia-Event-Id</c>: el integrador lo reconoce), con motivo.</summary>
public sealed record ResendInboundWebhookCommand(Guid PublicId, string Reason) : IRequest<Result<ResultadoDeWebhookDto>>, IConMotivo;

public sealed class ResendInboundWebhookCommandValidator : AbstractValidator<ResendInboundWebhookCommand>
{
    public ResendInboundWebhookCommandValidator() => RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo.").Length(10, 500);
}

public sealed class ResendInboundWebhookCommandHandler(IApplicationDbContext db, ICurrentUserService usuario, IDateTimeService reloj,
    PublicacionDeAvisos? publicacion = null) : IRequestHandler<ResendInboundWebhookCommand, Result<ResultadoDeWebhookDto>>
{
    public async Task<Result<ResultadoDeWebhookDto>> Handle(ResendInboundWebhookCommand request, CancellationToken ct)
    {
        var entrega = await db.InboundWebhookDeliveries.Include(d => d.Transaction).FirstOrDefaultAsync(d => d.PublicId == request.PublicId, ct);
        if (entrega is null) return Result.Failure<ResultadoDeWebhookDto>(ErroresDeWebhook.NoExiste());
        if (entrega.Status == InboundWebhookStatus.Pending) return Result.Failure<ResultadoDeWebhookDto>(ErroresDeWebhook.NoReenviable());

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "sistema";
        var anterior = entrega.Status;
        entrega.Status = InboundWebhookStatus.Pending;
        entrega.Attempts = 0;
        entrega.NextAttemptAt = ahora;
        entrega.LockedUntil = null;
        entrega.UpdatedAt = ahora;
        entrega.UpdatedBy = quien;
        RegistroDeEntrada.Anotar(db, entrega.Transaction!, ahora, InboundEventType.WebhookAttempt, publico: false, resultado: "Reenvío pedido",
            detalle: new { evento = entrega.EventType, eventId = entrega.PublicId, estadoAnterior = EstadosDeWebhook.Nombre(anterior), motivo = request.Reason },
            actor: quien);
        await db.SaveChangesAsync(ct);
        publicacion?.AvisarTrasElCommit(TiposDeAviso.EntradaWebhook, entrega.PublicId, "reenvio");
        return Result.Success(new ResultadoDeWebhookDto(false, EstadosDeWebhook.Nombre(entrega.Status), null));
    }
}

public sealed record PruebaDeWebhookDto(bool Aceptado, int Codigo, int DuracionMs, string? Error);

/// <summary>«Enviar prueba»: un evento <c>prueba</c> firmado, en el momento, sin entrega guardada ni reintentos.</summary>
public sealed record SendInboundWebhookTestCommand(Guid ClientPublicId) : IRequest<Result<PruebaDeWebhookDto>>;

public sealed class SendInboundWebhookTestCommandHandler(IApplicationDbContext db, IEjecutorDeConector http, ProtectorDeSecretosDeWebhook protector,
    IDateTimeService reloj) : IRequestHandler<SendInboundWebhookTestCommand, Result<PruebaDeWebhookDto>>
{
    public async Task<Result<PruebaDeWebhookDto>> Handle(SendInboundWebhookTestCommand request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == request.ClientPublicId, ct);
        if (cliente is null) return Result.Failure<PruebaDeWebhookDto>(ErroresDeIntegracionEntrada.ClienteNoExiste());
        if (string.IsNullOrWhiteSpace(cliente.WebhookUrl) || cliente.WebhookSecretProtected is null
            || !Uri.TryCreate(cliente.WebhookUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
            return Result.Failure<PruebaDeWebhookDto>(ErroresDeWebhook.SinWebhook());

        var ahora = reloj.UtcNow;
        var id = Guid.NewGuid();
        var cuerpo = CuerpoDeWebhook.Prueba(id, ahora);
        var r = await http.EjecutarAsync(DeliverInboundWebhookCommandHandler.Solicitud(url, protector.Revelar(cliente.WebhookSecretProtected), id, cuerpo,
            new DateTimeOffset(DateTime.SpecifyKind(ahora, DateTimeKind.Utc)).ToUnixTimeSeconds(), cliente.PublicId), ct);
        return Result.Success(new PruebaDeWebhookDto(r.EsExito, r.Codigo, r.DuracionMs, r.EsExito ? null : r.Error ?? r.Extracto()));
    }
}

// ---------------------------------------------------------------- confirmación del aviso

/// <summary>
/// Pone al día el aviso de las transacciones facturadas que lo esperan: el envío del conector ya se resolvió (avisado o rechazado). Guarda el
/// estado, deja el evento público <c>Aviso</c> y, si quedó avisada, encola <c>transaccion.avisada</c>. La corre el barrido; idempotente.
/// </summary>
public sealed record ConfirmInboundNoticesCommand(int Tanda = 50) : IRequest<Result<int>>;

public sealed class ConfirmInboundNoticesCommandHandler(IApplicationDbContext db, IDateTimeService reloj, PublicacionDeAvisos? publicacion = null)
    : IRequestHandler<ConfirmInboundNoticesCommand, Result<int>>
{
    public async Task<Result<int>> Handle(ConfirmInboundNoticesCommand request, CancellationToken ct)
    {
        var candidatas = await db.InboundTransactions.Include(t => t.InboundClient)
            .Where(t => t.Status == InboundTransactionStatus.Invoiced && t.NoticeStatus == InboundNoticeStatus.Pending && t.ServiceChargePublicId != null)
            .OrderBy(t => t.Id).Take(Math.Clamp(request.Tanda, 1, 500)).ToListAsync(ct);
        if (candidatas.Count == 0) return Result.Success(0);
        var vivos = await AvisoVivo.ResolverAsync(db, candidatas, ct);
        var ahora = reloj.UtcNow;
        var cambiadas = new List<InboundWebhookDelivery>();
        var n = 0;
        foreach (var t in candidatas)
        {
            if (!vivos.TryGetValue(t.Id, out var vivo) || vivo == InboundNoticeStatus.Pending) continue;
            t.NoticeStatus = vivo;
            t.UpdatedAt = ahora;
            t.UpdatedBy = "integracion";
            RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.Notice, publico: true, resultado: EstadosDeEntrada.Aviso(vivo));
            if (vivo == InboundNoticeStatus.Notified && ColaDeWebhooks.Encolar(db, t, InboundWebhookEvents.Notified, ahora) is { } e) cambiadas.Add(e);
            n++;
        }
        if (n == 0) return Result.Success(0);
        await db.SaveChangesAsync(ct);
        foreach (var e in cambiadas) publicacion?.AvisarTrasElCommit(TiposDeAviso.EntradaWebhook, e.PublicId, "aviso");
        return Result.Success(n);
    }
}
