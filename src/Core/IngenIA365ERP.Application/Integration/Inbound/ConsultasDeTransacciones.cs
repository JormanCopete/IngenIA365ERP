using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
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
    string? Correccion);

public sealed record TransaccionEntranteResumenDto(
    Guid PublicId,
    string TransactionId,
    string ClientName,
    string Estado,
    string? Motivo,
    DateTime RecibidoEn,
    int Intentos,
    string? FacturaNumero,
    string Aviso);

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
        return Result.Success(Mapa(t, eventos, integrador));
    }

    internal static TransaccionEntranteDto Mapa(InboundTransaction t, IReadOnlyList<InboundTransactionEvent> eventos, bool integrador) =>
        new(t.PublicId, t.ExternalTransactionId, t.InboundClient?.ClientId ?? "", t.InboundClient?.Name ?? "", EstadosDeEntrada.Nombre(t.Status),
            t.StatusReasonCode, t.StatusReason, t.ReceivedAt, t.Attempts, t.NextAttemptAt,
            t.SalesDocumentPublicId is Guid f ? new FacturaDeTransaccionDto(f, t.SalesDocumentNumber) : null,
            new AvisoDeTransaccionDto(EstadosDeEntrada.Aviso(t.NoticeStatus), t.NoticeReason),
            eventos.Select(e => new EventoDeTransaccionDto(e.At, EstadosDeEntrada.Evento(e.Type),
                e.FromStatus is { } de ? EstadosDeEntrada.Nombre(de) : null, e.ToStatus is { } a ? EstadosDeEntrada.Nombre(a) : null,
                e.Outcome, integrador ? null : e.DurationMs, e.ErrorCode, integrador ? null : e.DetailJson, integrador ? null : e.Actor)).ToList(),
            integrador ? null : t.PayloadJson,
            integrador ? null : t.CorrectionJson);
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
        if (request.Desde is DateTime d) q = q.Where(t => t.ReceivedAt >= d);
        if (request.Hasta is DateTime h) q = q.Where(t => t.ReceivedAt < h);
        if (!string.IsNullOrWhiteSpace(request.Estado))
        {
            if (EstadosDeEntrada.Leer(request.Estado) is not InboundTransactionStatus s)
                return Result.Failure<PaginaDeTransaccionesDto>("Validation.Integracion.Estado",
                    $"«{request.Estado}» no es un estado. Son: Recibido, Procesando, Reintentando, EnRevision, Facturado, Detenido.");
            q = q.Where(t => t.Status == s);
        }
        if (!string.IsNullOrWhiteSpace(request.Buscar))
        {
            var b = request.Buscar.Trim();
            q = q.Where(t => t.ExternalTransactionId.Contains(b) || (t.SalesDocumentNumber != null && t.SalesDocumentNumber.Contains(b)));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(t => t.ReceivedAt).ThenByDescending(t => t.Id).Skip((pagina - 1) * tamano).Take(tamano)
            .Select(t => new { t.PublicId, t.ExternalTransactionId, ClientName = t.InboundClient!.Name, t.Status, t.StatusReason, t.ReceivedAt, t.Attempts,
                t.SalesDocumentNumber, t.NoticeStatus })
            .ToListAsync(ct);
        return Result.Success(new PaginaDeTransaccionesDto(items.Select(t => new TransaccionEntranteResumenDto(t.PublicId, t.ExternalTransactionId,
            t.ClientName, EstadosDeEntrada.Nombre(t.Status), t.StatusReason, t.ReceivedAt, t.Attempts, t.SalesDocumentNumber,
            EstadosDeEntrada.Aviso(t.NoticeStatus))).ToList(), total, pagina, tamano));
    }
}
