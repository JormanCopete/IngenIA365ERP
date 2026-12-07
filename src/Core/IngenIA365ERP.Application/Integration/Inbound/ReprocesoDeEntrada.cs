using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Mensajeria;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033, I2 (T025; FR-041, FR-042): una persona corrige o reprocesa una transacción en revisión o detenida. Lo recibido no se toca: la
// corrección queda aparte (CorrectionJson) y en el registro, con quién y por qué.

/// <summary>Corrige vehículo, placa del externo o servicio de una transacción en revisión o detenida y la deja para procesar ya.</summary>
public sealed record CorrectInboundTransactionCommand(Guid PublicId, string? VehiculoReferencia, string? PlacaExterno, string? Servicio, string Reason)
    : IRequest<Result<ResultadoDeEntradaDto>>, IConMotivo;

/// <summary>Vuelve a poner en fila una transacción en revisión o detenida, sin cambiar nada de lo recibido.</summary>
public sealed record ReprocessInboundTransactionCommand(Guid PublicId, string Reason) : IRequest<Result<ResultadoDeEntradaDto>>, IConMotivo;

public sealed class CorrectInboundTransactionCommandValidator : AbstractValidator<CorrectInboundTransactionCommand>
{
    public CorrectInboundTransactionCommandValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.VehiculoReferencia) || !string.IsNullOrWhiteSpace(x.PlacaExterno)
                                  || !string.IsNullOrWhiteSpace(x.Servicio))
            .WithName("correccion").WithMessage("Indique qué corrige: el vehículo, la placa del externo o el servicio.");
        RuleFor(x => x.VehiculoReferencia).MaximumLength(20);
        RuleFor(x => x.PlacaExterno).MaximumLength(10);
        RuleFor(x => x.Servicio).MaximumLength(40);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo.").Length(10, 500);
    }
}

public sealed class ReprocessInboundTransactionCommandValidator : AbstractValidator<ReprocessInboundTransactionCommand>
{
    public ReprocessInboundTransactionCommandValidator() =>
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escriba el motivo.").Length(10, 500);
}

public sealed class ReprocesoDeEntradaHandler(
    IApplicationDbContext db,
    ICurrentUserService usuario,
    IAlertas alertas,
    IDateTimeService reloj,
    PublicacionDeAvisos? publicacion = null) :
    IRequestHandler<CorrectInboundTransactionCommand, Result<ResultadoDeEntradaDto>>,
    IRequestHandler<ReprocessInboundTransactionCommand, Result<ResultadoDeEntradaDto>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<ResultadoDeEntradaDto>> Handle(CorrectInboundTransactionCommand request, CancellationToken ct)
    {
        var t = await db.InboundTransactions.FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (t is null) return Result.Failure<ResultadoDeEntradaDto>(ErroresDeTransacciones.NoExiste(request.PublicId.ToString("D")));
        if (!Reanudable(t)) return Result.Failure<ResultadoDeEntradaDto>(ErroresDeReproceso.NoReanudable(t.Status));

        // Lo corregido se suma a lo que ya se había corregido: un campo vacío deja el anterior.
        var previa = t.CorrectionJson is null ? null : JsonSerializer.Deserialize<CorreccionDeEntradaDto>(t.CorrectionJson, Json);
        var nueva = new CorreccionDeEntradaDto(
            Limpio(request.VehiculoReferencia) ?? previa?.VehiculoReferencia,
            Limpio(request.PlacaExterno) ?? previa?.PlacaExterno,
            Limpio(request.Servicio)?.ToUpperInvariant() ?? previa?.Servicio);
        t.CorrectionJson = JsonSerializer.Serialize(nueva, Json);

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "sistema";
        RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.Correction, publico: false, resultado: "Corregida",
            detalle: new { antes = previa, despues = nueva, motivo = request.Reason }, actor: quien);
        return await ReanudarAsync(t, ahora, quien, request.Reason, ct);
    }

    public async Task<Result<ResultadoDeEntradaDto>> Handle(ReprocessInboundTransactionCommand request, CancellationToken ct)
    {
        var t = await db.InboundTransactions.FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (t is null) return Result.Failure<ResultadoDeEntradaDto>(ErroresDeTransacciones.NoExiste(request.PublicId.ToString("D")));
        if (!Reanudable(t)) return Result.Failure<ResultadoDeEntradaDto>(ErroresDeReproceso.NoReanudable(t.Status));
        return await ReanudarAsync(t, reloj.UtcNow, usuario.UserName ?? "sistema", request.Reason, ct);
    }

    /// <summary>En revisión o detenida (con el arrendamiento libre): lo único que una persona vuelve a poner en fila.</summary>
    public static bool Reanudable(InboundTransaction t) => t.Status is InboundTransactionStatus.InReview or InboundTransactionStatus.Stopped;

    private async Task<Result<ResultadoDeEntradaDto>> ReanudarAsync(InboundTransaction t, DateTime ahora, string quien, string motivo, CancellationToken ct)
    {
        ReanudacionDeEntrada.Reanudar(db, t, ahora, quien, motivo);
        await db.SaveChangesAsync(ct);
        foreach (var tipo in new[] { TiposDeAlerta.IntegracionEntradaEnRevision, TiposDeAlerta.IntegracionEntradaDetenida })
            await alertas.AtenderPorProcesoAsync(ProcessInboundTransactionCommandHandler.ClaveDeAlerta(tipo, t), $"Reprocesada: {motivo}", ct);
        publicacion?.AvisarTrasElCommit(TiposDeAviso.EntradaProcesar, t.PublicId, "reproceso");
        return Result.Success(new ResultadoDeEntradaDto(false, EstadosDeEntrada.Nombre(t.Status), null));
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

/// <summary>
/// Volver a poner en fila una transacción (lo comparten el reproceso de Integraciones de entrada y el de Mensajes muertos): cuenta de intentos
/// en cero, para ya, estado <c>Recibido</c> y el evento <c>Reproceso</c> con quién y por qué. Agrega a la unidad de trabajo; no guarda.
/// </summary>
public static class ReanudacionDeEntrada
{
    public static void Reanudar(IApplicationDbContext db, InboundTransaction t, DateTime ahora, string quien, string motivo)
    {
        t.Attempts = 0;
        t.NextAttemptAt = ahora;
        t.LockedUntil = null;
        t.FinishedAt = null;
        RegistroDeEntrada.Anotar(db, t, ahora, InboundEventType.Reprocess, publico: false, resultado: "Reprocesada",
            detalle: new { motivo, estadoAnterior = EstadosDeEntrada.Nombre(t.Status) }, actor: quien);
        RegistroDeEntrada.CambiarEstado(db, t, InboundTransactionStatus.Received, ahora, actor: quien);
    }
}

public static class ErroresDeReproceso
{
    public static Error NoReanudable(InboundTransactionStatus estado) => new("Integracion.Transaccion.NotReprocessable",
        $"Sólo se corrige o reprocesa una transacción en revisión o detenida; ésta está {EstadosDeEntrada.Nombre(estado)}.");
}
