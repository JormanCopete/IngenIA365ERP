using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Connectors;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033 (FR-040, FR-041, FR-061): la consulta de una transacción y la lista. El integrador ve sólo las suyas y sólo los eventos
// públicos; el administrador ve todas, con todo el registro.

public sealed record FacturaDeTransaccionDto(Guid PublicId, string? Numero);

public sealed record AvisoDeTransaccionDto(string Estado, string? Motivo);

public sealed record EventoDeTransaccionDto(
    DateTime En,
    string Tipo,
    string? De,
    string? A,
    string? Resultado,
    int? DuracionMs,
    string? Codigo,
    string? Detalle,
    string? Actor);

public sealed record TransaccionEntranteDto(
    Guid PublicId,
    string TransactionId,
    string ClientId,
    string ClientName,
    string Estado,
    string? MotivoCodigo,
    string? Motivo,
    DateTime RecibidoEn,
    int Intentos,
    DateTime? ProximoIntento,
    FacturaDeTransaccionDto? Factura,
    AvisoDeTransaccionDto Aviso,
    IReadOnlyList<EventoDeTransaccionDto> Eventos,
    string? Cuerpo,
    string? Correccion,
    IReadOnlyList<EntregaDeWebhookDto>? Webhooks = null,
    string Tipo = TiposDeRegistro.Facturacion,
    FacturaDeTransaccionDto? Recibo = null);

/// <summary>Una entrega del webhook (sólo la ve el administrador).</summary>
public sealed record EntregaDeWebhookDto(Guid PublicId, string Evento, string Estado, int Intentos, DateTime? ProximoIntento, int? UltimoCodigo,
    DateTime? EntregadoEn, DateTime CreadoEn);

public sealed record TransaccionEntranteResumenDto(
    Guid PublicId,
    string TransactionId,
    string ClientName,
    string Estado,
    string? Motivo,
    DateTime RecibidoEn,
    int Intentos,
    string? FacturaNumero,
    string Aviso,
    string Tipo = TiposDeRegistro.Facturacion);

/// <summary>
/// Una transacción. Con <see cref="ClientPublicId"/> (la puerta del integrador) se busca por su <c>transactionId</c> entre las de ese
/// cliente y sólo trae lo público; sin él (el administrador) se busca por <see cref="PublicId"/> y trae todo, con el cuerpo.
/// </summary>
public sealed record GetInboundTransactionQuery(Guid? ClientPublicId, string? TransactionId, Guid? PublicId = null)
    : IRequest<Result<TransaccionEntranteDto>>;

public sealed class GetInboundTransactionQueryHandler(IApplicationDbContext db) : IRequestHandler<GetInboundTransactionQuery, Result<TransaccionEntranteDto>>
{
    public async Task<Result<TransaccionEntranteDto>> Handle(GetInboundTransactionQuery request, CancellationToken ct)
    {
        var integrador = request.ClientPublicId is not null;
        var q = db.InboundTransactions.AsNoTracking().Include(t => t.InboundClient).AsQueryable();
        q = integrador
            ? q.Where(t => t.InboundClient!.PublicId == request.ClientPublicId && t.ExternalTransactionId == request.TransactionId)
            : q.Where(t => t.PublicId == request.PublicId);
        var t = await q.FirstOrDefaultAsync(ct);
        if (t is null) return Result.Failure<TransaccionEntranteDto>(ErroresDeTransacciones.NoExiste(request.TransactionId ?? request.PublicId?.ToString() ?? ""));

        var eventos = await db.InboundTransactionEvents.AsNoTracking().Where(e => e.TransactionId == t.Id && (!integrador || e.IsPublic))
            .OrderBy(e => e.Id).ToListAsync(ct);
        var vivos = await AvisoVivo.ResolverAsync(db, [t], ct);
        var dto = Mapa(t, eventos, integrador, vivos.GetValueOrDefault(t.Id, t.NoticeStatus));
        if (integrador) return Result.Success(dto);
        var webhooks = await db.InboundWebhookDeliveries.AsNoTracking().Where(d => d.TransactionId == t.Id).OrderBy(d => d.Id)
            .Select(d => new { d.PublicId, d.EventType, d.Status, d.Attempts, d.NextAttemptAt, d.LastHttpStatus, d.DeliveredAt, d.CreatedAt })
            .ToListAsync(ct);
        return Result.Success(dto with
        {
            Webhooks = webhooks.Select(d => new EntregaDeWebhookDto(d.PublicId, d.EventType, EstadosDeWebhook.Nombre(d.Status), d.Attempts,
                d.NextAttemptAt, d.LastHttpStatus, d.DeliveredAt, d.CreatedAt)).ToList(),
        });
    }

    internal static TransaccionEntranteDto Mapa(InboundTransaction t, IReadOnlyList<InboundTransactionEvent> eventos, bool integrador,
        InboundNoticeStatus? aviso = null) =>
        new(t.PublicId, t.ExternalTransactionId, t.InboundClient?.ClientId ?? "", t.InboundClient?.Name ?? "", EstadosDeEntrada.Nombre(t.Status),
            t.StatusReasonCode, t.StatusReason, t.ReceivedAt, t.Attempts, t.NextAttemptAt,
            t.SalesDocumentPublicId is Guid f ? new FacturaDeTransaccionDto(f, t.SalesDocumentNumber) : null,
            new AvisoDeTransaccionDto(EstadosDeEntrada.Aviso(aviso ?? t.NoticeStatus), t.NoticeReason),
            eventos.Select(e => new EventoDeTransaccionDto(e.At, EstadosDeEntrada.Evento(e.Type),
                e.FromStatus is { } de ? EstadosDeEntrada.Nombre(de) : null, e.ToStatus is { } a ? EstadosDeEntrada.Nombre(a) : null,
                e.Outcome, integrador ? null : e.DurationMs, e.ErrorCode, integrador ? null : e.DetailJson, integrador ? null : e.Actor)).ToList(),
            integrador ? null : t.PayloadJson,
            integrador ? null : t.CorrectionJson,
            null,
            TiposDeRegistro.Nombre(t.Kind),
            t.ReceiptPublicId is Guid r ? new FacturaDeTransaccionDto(r, t.ReceiptNumber) : null);
}

/// <summary>La lista paginada (máx. 200 por página). Con <see cref="ClientPublicId"/> sólo las de ese cliente.</summary>
public sealed record ListInboundTransactionsQuery(
    Guid? ClientPublicId,
    DateTime? Desde,
    DateTime? Hasta,
    string? Estado,
    string? Buscar,
    int Pagina = 1,
    int Tamano = 50) : IRequest<Result<PaginaDeTransaccionesDto>>;

public sealed record PaginaDeTransaccionesDto(IReadOnlyList<TransaccionEntranteResumenDto> Items, int Total, int Pagina, int Tamano);

public sealed class ListInboundTransactionsQueryHandler(IApplicationDbContext db) : IRequestHandler<ListInboundTransactionsQuery, Result<PaginaDeTransaccionesDto>>
{
    public async Task<Result<PaginaDeTransaccionesDto>> Handle(ListInboundTransactionsQuery request, CancellationToken ct)
    {
        var pagina = Math.Max(1, request.Pagina);
        var tamano = Math.Clamp(request.Tamano, 1, 200);
        var q = db.InboundTransactions.AsNoTracking().AsQueryable();
        if (request.ClientPublicId is Guid c) q = q.Where(t => t.InboundClient!.PublicId == c);
        if (RangoDeConsulta.Desde(request.Desde) is DateTime d) q = q.Where(t => t.ReceivedAt >= d);
        if (RangoDeConsulta.HastaExcluido(request.Hasta) is DateTime h) q = q.Where(t => t.ReceivedAt < h);
        if (!string.IsNullOrWhiteSpace(request.Estado))
        {
            if (EstadosDeEntrada.Leer(request.Estado) is not InboundTransactionStatus s)
                return Result.Failure<PaginaDeTransaccionesDto>("Validation.Integracion.Estado",
                    $"«{request.Estado}» no es un estado. Son: Recibido, Procesando, Reintentando, EnRevision, Facturado, Aplicado, Detenido.");
            q = q.Where(t => t.Status == s);
        }
        if (!string.IsNullOrWhiteSpace(request.Buscar))
        {
            var b = request.Buscar.Trim();
            q = q.Where(t => t.ExternalTransactionId.Contains(b) || (t.SalesDocumentNumber != null && t.SalesDocumentNumber.Contains(b))
                             || (t.ReceiptNumber != null && t.ReceiptNumber.Contains(b)));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(t => t.ReceivedAt).ThenByDescending(t => t.Id).Skip((pagina - 1) * tamano).Take(tamano)
            .Select(t => new { t.Id, t.ServiceChargePublicId, t.PublicId, t.ExternalTransactionId, ClientName = t.InboundClient!.Name, t.Status, t.StatusReason, t.ReceivedAt, t.Attempts,
                t.SalesDocumentNumber, t.ReceiptNumber, t.NoticeStatus, t.Kind })
            .ToListAsync(ct);
        var vivos = await AvisoVivo.ResolverAsync(db, items.Select(t => (t.Id, t.ServiceChargePublicId, t.NoticeStatus)), ct);
        return Result.Success(new PaginaDeTransaccionesDto(items.Select(t => new TransaccionEntranteResumenDto(t.PublicId, t.ExternalTransactionId,
            t.ClientName, EstadosDeEntrada.Nombre(t.Status), t.StatusReason, t.ReceivedAt, t.Attempts, t.SalesDocumentNumber ?? t.ReceiptNumber,
            EstadosDeEntrada.Aviso(vivos.GetValueOrDefault(t.Id, t.NoticeStatus)), TiposDeRegistro.Nombre(t.Kind))).ToList(), total, pagina, tamano));
    }
}

/// <summary>
/// El estado vivo del aviso (feature 033, I2; FR-033): la transacción guarda «Pendiente» cuando nació el envío al sistema externo, y el
/// envío sigue su vida en el tablero de Transporte. Al consultar se lee ese envío: salió (o se resolvió a mano) es «Avisado»; en revisión o
/// con el pago anulado, «Rechazado»; lo demás sigue «Pendiente». No se escribe nada.
/// </summary>
public static class AvisoVivo
{
    public static InboundNoticeStatus DesdeEnvio(ConnectorRequestStatus? envio) => envio switch
    {
        ConnectorRequestStatus.Sent or ConnectorRequestStatus.SentWithWarning or ConnectorRequestStatus.ResolvedManually => InboundNoticeStatus.Notified,
        ConnectorRequestStatus.Review or ConnectorRequestStatus.PaymentVoided => InboundNoticeStatus.Rejected,
        _ => InboundNoticeStatus.Pending,
    };

    internal static Task<Dictionary<int, InboundNoticeStatus>> ResolverAsync(IApplicationDbContext db, IEnumerable<InboundTransaction> ts,
        CancellationToken ct) => ResolverAsync(db, ts.Select(t => (t.Id, t.ServiceChargePublicId, t.NoticeStatus)), ct);

    /// <summary>Por transacción (su Id) el estado vivo de las que están «Pendiente» con cargo; las demás no aparecen.</summary>
    internal static async Task<Dictionary<int, InboundNoticeStatus>> ResolverAsync(IApplicationDbContext db,
        IEnumerable<(int Id, Guid? Cargo, InboundNoticeStatus Aviso)> ts, CancellationToken ct)
    {
        var pendientes = ts.Where(t => t.Aviso == InboundNoticeStatus.Pending && t.Cargo is not null).ToList();
        var resultado = new Dictionary<int, InboundNoticeStatus>();
        if (pendientes.Count == 0) return resultado;
        var cargos = pendientes.Select(t => t.Cargo!.Value).Distinct().ToList();
        var envios = await db.ServiceCharges.AsNoTracking().Where(c => cargos.Contains(c.PublicId) && c.NotifiedRequestPublicId != null)
            .Select(c => new { c.PublicId, Envio = c.NotifiedRequestPublicId!.Value }).ToListAsync(ct);
        var idsDeEnvio = envios.Select(e => e.Envio).Distinct().ToList();
        var estados = await db.ConnectorRequests.AsNoTracking().Where(r => idsDeEnvio.Contains(r.PublicId))
            .Select(r => new { r.PublicId, r.Status }).ToDictionaryAsync(r => r.PublicId, r => r.Status, ct);
        var porCargo = envios.ToDictionary(e => e.PublicId, e => estados.TryGetValue(e.Envio, out var s) ? s : (ConnectorRequestStatus?)null);
        foreach (var t in pendientes)
            resultado[t.Id] = DesdeEnvio(porCargo.GetValueOrDefault(t.Cargo!.Value));
        return resultado;
    }
}
