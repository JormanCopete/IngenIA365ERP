using FluentValidation;
using IngenIA365ERP.Application.Accounting.Ajustes;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Approvals;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Lending.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-04 (pedido del dueño; feature 035): los comandos de las notas de ajuste de cartera (/api/lending/adjustments). Toda escritura lleva Idempotency-Key;
// los que piden motivo lo dejan en la auditoría del comando (IConMotivo). El ciclo: borrador (encabezado y líneas) → revisión con todas las reglas (huella) →
// enviar a aprobar → aprobar = aplicar en la misma transacción (FuenteDeAprobacionDeAjustes) → anular. (nuevos)

// ---------------------------------------------------------------------------------------------------------------- encabezado --

/// <summary><c>POST /api/lending/adjustments</c> (<c>Lending.Adjustments.Register</c>): crea el borrador con su número (<c>AJ-000001</c>). (nuevo)</summary>
public sealed record CreateAdjustmentNoteCommand(AdjustmentNoteHeaderInput Header) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

/// <summary>El encabezado: fecha, oficina y descripción. (nuevo)</summary>
public sealed class AdjustmentNoteHeaderInputValidator : AbstractValidator<AdjustmentNoteHeaderInput>
{
    public AdjustmentNoteHeaderInputValidator()
    {
        RuleFor(x => x.ValueDate).NotEmpty().WithMessage("Diga la fecha valor.");
        RuleFor(x => x.BranchPublicId).NotEmpty().WithMessage("Elija la oficina.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Diga en qué consiste la nota.").MaximumLength(500);
    }
}

public sealed class CreateAdjustmentNoteCommandValidator : AbstractValidator<CreateAdjustmentNoteCommand>
{
    public CreateAdjustmentNoteCommandValidator() => RuleFor(x => x.Header).NotNull().SetValidator(new AdjustmentNoteHeaderInputValidator());
}

public sealed class CreateAdjustmentNoteCommandHandler(
    IApplicationDbContext db,
    NotasDeAjuste notas,
    NumeradorDeCartera numerador,
    IActorActual actorActual,
    LendingAuditEmitter auditoria) : IRequestHandler<CreateAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(CreateAdjustmentNoteCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinUsuario());
        var encabezado = await EncabezadoDeNota.ResolverAsync(db, request.Header with { SupportAttachmentPublicId = null }, null, ct);
        if (encabezado.IsFailure) return Result.Failure<AdjustmentNoteDto>(encabezado.Error);

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            // El soporte se sube con la nota como dueña, así que una nota nueva todavía no lo tiene.
            var nota = new AdjustmentNote { Number = await numerador.NumeroDeNotaDeAjusteAsync(ct), PreparedByUserId = usuario };
            nota.Anotar(usuario);
            encabezado.Value.Poner(nota, request.Header with { SupportAttachmentPublicId = null });
            db.AdjustmentNotes.Add(nota);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentCreated, nota.PublicId,
                new { number = nota.Number, valueDate = nota.ValueDate, description = nota.Description, by = actor.Clave }, ct);
            await db.SaveChangesAsync(ct);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

/// <summary><c>PUT /api/lending/adjustments/{id}</c> (<c>Lending.Adjustments.Register</c>): cambia el encabezado del borrador; la revisión deja de valer. (nuevo)</summary>
public sealed record UpdateAdjustmentNoteHeaderCommand(Guid NotePublicId, AdjustmentNoteHeaderInput Header) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateAdjustmentNoteHeaderCommandValidator : AbstractValidator<UpdateAdjustmentNoteHeaderCommand>
{
    public UpdateAdjustmentNoteHeaderCommandValidator()
    {
        RuleFor(x => x.NotePublicId).NotEmpty();
        RuleFor(x => x.Header).NotNull().SetValidator(new AdjustmentNoteHeaderInputValidator());
    }
}

public sealed class UpdateAdjustmentNoteHeaderCommandHandler(IApplicationDbContext db, NotasDeAjuste notas, IActorActual actorActual)
    : IRequestHandler<UpdateAdjustmentNoteHeaderCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(UpdateAdjustmentNoteHeaderCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (!nota.EsBorrador) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.NoBorrador(nota.Number));
        var encabezado = await EncabezadoDeNota.ResolverAsync(db, request.Header, nota.PublicId, ct);
        if (encabezado.IsFailure) return Result.Failure<AdjustmentNoteDto>(encabezado.Error);
        encabezado.Value.Poner(nota, request.Header);
        nota.Cambiada();
        nota.Anotar(actor.UserId);
        await db.SaveChangesAsync(ct);
        return await notas.DtoAsync(nota.PublicId, ct);
    }
}

/// <summary>La oficina y el motivo del encabezado, resueltos. (nuevo)</summary>
internal sealed record EncabezadoDeNota(int Oficina, int? Motivo)
{
    public static async Task<Result<EncabezadoDeNota>> ResolverAsync(IApplicationDbContext db, AdjustmentNoteHeaderInput h, Guid? nota, CancellationToken ct)
    {
        // El soporte es un adjunto disponible de esta misma nota (AdjuntosDeModulo.SoporteDeNotaDeAjuste), nunca uno de otro dueño.
        if (h.SupportAttachmentPublicId is { } soporte
            && !await db.Attachments.AsNoTracking().AnyAsync(a => a.PublicId == soporte && a.OwnerEntityType == AdjuntosDeModulo.SoporteDeNotaDeAjuste
                                                                  && a.OwnerEntityPublicId == nota && a.Status == EstadoDeAdjunto.Available, ct))
            return Result.Failure<EncabezadoDeNota>(new Error("Lending.Adjustment.SupportNotFound",
                "El soporte no es un adjunto disponible de esta nota: súbalo desde la nota y vuelva a guardarla."));
        var oficina = await db.Branches.AsNoTracking().Where(b => b.PublicId == h.BranchPublicId && !b.IsDeleted).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        if (oficina is null) return Result.Failure<EncabezadoDeNota>(new Error("Lending.Adjustment.BranchNotFound", "La oficina no existe."));
        int? motivo = null;
        if (h.ReasonPublicId is { } m)
        {
            motivo = await db.AdjustmentReasons.AsNoTracking().Where(r => r.PublicId == m && !r.IsDeleted && r.IsActive).Select(r => (int?)r.Id).FirstOrDefaultAsync(ct);
            if (motivo is null) return Result.Failure<EncabezadoDeNota>(ErroresDeAjustes.MotivoInexistente());
        }
        return Result.Success(new EncabezadoDeNota(oficina.Value, motivo));
    }

    public void Poner(AdjustmentNote nota, AdjustmentNoteHeaderInput h)
    {
        nota.ValueDate = h.ValueDate;
        nota.BranchId = Oficina;
        nota.ReasonId = Motivo;
        nota.Description = h.Description.Trim();
        nota.SupportAttachmentPublicId = h.SupportAttachmentPublicId;
    }
}

// -------------------------------------------------------------------------------------------------------------------- líneas --

/// <summary>
/// <c>PUT /api/lending/adjustments/{id}/lines</c> (<c>Lending.Adjustments.Register</c>): reemplaza las líneas del borrador por las de la grilla, todo o nada; las
/// anteriores quedan de baja (Principio XI). Con un error de fila no se guarda ninguna (<c>data.errors[] { row, column }</c>). La revisión deja de valer. (nuevo)
/// </summary>
public sealed record SaveAdjustmentNoteLinesCommand(Guid NotePublicId, IReadOnlyList<AdjustmentLineInput> Lines) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SaveAdjustmentNoteLinesCommandValidator : AbstractValidator<SaveAdjustmentNoteLinesCommand>
{
    public SaveAdjustmentNoteLinesCommandValidator()
    {
        RuleFor(x => x.NotePublicId).NotEmpty();
        RuleFor(x => x.Lines).NotNull();
        RuleFor(x => x.Lines.Count).LessThanOrEqualTo(ParametrosDeCartera.AjustesTopeDeLineas)
            .WithMessage($"A lo sumo {ParametrosDeCartera.AjustesTopeDeLineas:N0} líneas por nota.").When(x => x.Lines is not null);
    }
}

public sealed class SaveAdjustmentNoteLinesCommandHandler(
    IApplicationDbContext db,
    NotasDeAjuste notas,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<SaveAdjustmentNoteLinesCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(SaveAdjustmentNoteLinesCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (!nota.EsBorrador) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.NoBorrador(nota.Number));
        var resueltas = await notas.ResolverAsync(nota, request.Lines, ct);
        if (resueltas.IsFailure) return Result.Failure<AdjustmentNoteDto>(resueltas.Error);

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await LineasDeLaNota.ReemplazarAsync(db, nota, resueltas.Value, actor.UserId, actor.Clave, reloj.UtcNow, ct);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentLinesSaved, nota.PublicId,
                new { number = nota.Number, lines = resueltas.Value.Count, total = nota.TotalAmount, source = "grid", by = actor.Clave }, ct);
            await db.SaveChangesAsync(ct);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

/// <summary>
/// Reemplazar las líneas vivas de un borrador (la grilla y el plano) y anotar a quien lo hizo entre los participantes. No guarda: guarda quien llama (la revisión del
/// plano descarta los cambios). (nuevo)
/// </summary>
internal static class LineasDeLaNota
{
    public static async Task ReemplazarAsync(IApplicationDbContext db, AdjustmentNote nota, IReadOnlyList<AdjustmentNoteLine> nuevas, int? usuario, string quien,
        DateTime ahora, CancellationToken ct)
    {
        var viejas = await db.AdjustmentNoteLines.Where(l => l.NoteId == nota.Id && !l.IsDeleted).ToListAsync(ct);
        foreach (var v in viejas)
        {
            v.IsDeleted = true;
            v.DeletedAt = ahora;
            v.DeletedBy = quien;
        }
        foreach (var n in nuevas) db.AdjustmentNoteLines.Add(n);
        nota.Cambiada();
        nota.Anotar(usuario);
        nota.Totalizar(nuevas.Where(ContenidoDeLaNota.EsDebito).Sum(l => l.Amount), nuevas.Count);
    }
}

// ------------------------------------------------------------------------------------------------------------------ revisión --

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/review</c> (<c>Lending.Adjustments.Register</c>): revisa el borrador con todas las reglas (FR-006), ensaya los recibos y
/// los saldos en una transacción que se revierte, y sella la huella si nada bloquea; si algo bloquea, la nota queda sin revisión. No aplica nada. (nuevo)
/// </summary>
public sealed record ReviewAdjustmentNoteCommand(Guid NotePublicId) : IRequest<Result<RevisionDeLaNotaDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ReviewAdjustmentNoteCommandValidator : AbstractValidator<ReviewAdjustmentNoteCommand>
{
    public ReviewAdjustmentNoteCommandValidator() => RuleFor(x => x.NotePublicId).NotEmpty();
}

public sealed class ReviewAdjustmentNoteCommandHandler(
    IApplicationDbContext db,
    IAjustesEnRecaudo recaudo,
    ReglasDeLaNotaDeAjuste reglas,
    NotasDeAjuste notas,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<ReviewAdjustmentNoteCommand, Result<RevisionDeLaNotaDto>>
{
    public async Task<Result<RevisionDeLaNotaDto>> Handle(ReviewAdjustmentNoteCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        // El ensayo corre en otra conexión y lee lo guardado: se revisa antes de tocar la nota en este contexto.
        var carga = await CargaDeLaNota.LeerAsync(db, recaudo, request.NotePublicId, seguimiento: false, ct);
        if (carga is null) return Result.Failure<RevisionDeLaNotaDto>(ErroresDeAjustes.Inexistente());
        if (!carga.Nota.EsBorrador) return Result.Failure<RevisionDeLaNotaDto>(ErroresDeAjustes.NoBorrador(carga.Nota.Number));
        var revisada = await reglas.RevisarAsync(carga, permisosDelActor: true, ensayar: true, ct);

        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<RevisionDeLaNotaDto>(ErroresDeAjustes.Inexistente());
        var revision = revisada.Revision;
        var total = Math.Max(revision.TotalDebits, revision.TotalCredits);
        // Quien revisa también participa: no aprueba lo que revisó (salvo Ajustes.UnaPersonaHaceTodo).
        nota.Anotar(actor.UserId);
        if (revisada.Bloquea)
        {
            nota.Cambiada();
            nota.Totalizar(total, revision.LineCount);
        }
        else
        {
            nota.SellarRevision(revisada.Huella, total, revision.LineCount, reloj.UtcNow);
        }
        await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentReviewed, nota.PublicId, new
        {
            number = nota.Number,
            canSubmit = revision.CanSubmit,
            blocking = revision.Problems.Count(p => p.Blocking),
            warnings = revision.Problems.Count(p => !p.Blocking),
            simulated = revision.Simulated,
            total,
            contentSha256 = revision.ContentSha256,
            by = actor.Clave,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(revision);
    }
}

// -------------------------------------------------------------------------------------------------------------------- enviar --

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/submit</c> (<c>Lending.Adjustments.Register</c>): envía a aprobar la nota que la persona revisó
/// (<see cref="ExpectedContentSha256"/>), si sigue igual y sus reglas siguen cumpliéndose con los saldos de ahora. Queda <c>PendingApproval</c> con una solicitud
/// del motor (regla fija de un nivel con <c>Lending.Adjustments.Approve</c>). Pedirlo otra vez con la misma huella devuelve la misma nota. (nuevo)
/// </summary>
public sealed record SubmitAdjustmentNoteCommand(Guid NotePublicId, string ExpectedContentSha256) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SubmitAdjustmentNoteCommandValidator : AbstractValidator<SubmitAdjustmentNoteCommand>
{
    public SubmitAdjustmentNoteCommandValidator()
    {
        RuleFor(x => x.NotePublicId).NotEmpty();
        RuleFor(x => x.ExpectedContentSha256).NotEmpty().WithMessage("Indique la huella de la revisión que vio (expectedContentSha256).");
    }
}

public sealed class SubmitAdjustmentNoteCommandHandler(
    IApplicationDbContext db,
    IAjustesEnRecaudo recaudo,
    ReglasDeLaNotaDeAjuste reglas,
    NotasDeAjuste notas,
    IMotorDeAprobaciones motor,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<SubmitAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(SubmitAdjustmentNoteCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinUsuario());
        var carga = await CargaDeLaNota.LeerAsync(db, recaudo, request.NotePublicId, seguimiento: true, ct);
        if (carga is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        var nota = carga.Nota;
        if (nota is { Status: AdjustmentNoteStatus.PendingApproval, ApprovalRequestPublicId: not null }
            && string.Equals(nota.ContentSha256, request.ExpectedContentSha256, StringComparison.OrdinalIgnoreCase))
            return await notas.DtoAsync(nota.PublicId, ct);
        if (!nota.EsBorrador) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.NoBorrador(nota.Number));
        if (nota.ContentSha256 is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinRevisar(nota.Number));
        var huella = ContenidoDeLaNota.Huella(nota, carga.Lineas);
        if (!string.Equals(nota.ContentSha256, request.ExpectedContentSha256, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(huella, nota.ContentSha256, StringComparison.Ordinal))
            return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.VistaCambiada(nota.Number));

        // Los saldos pudieron cambiar desde la revisión: las reglas otra vez (sin ensayo; la aprobación las repite antes de aplicar).
        var revisada = await reglas.RevisarAsync(carga, permisosDelActor: true, ensayar: false, ct);
        if (revisada.Bloquea) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Invalida(revisada.Bloqueantes));

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var rotulo = $"Nota de ajuste {nota.Number} · {nota.Description}";
            var solicitada = await motor.SolicitarAsync(new SolicitudDeAprobacion(
                ApprovalSubjects.AdjustmentNote,
                ApprovalSourceTypes.AdjustmentNote,
                nota.PublicId,
                ApprovalRequest.RotuloAcotado(rotulo),
                null,
                null,
                null,
                nota.TotalAmount,
                reloj.HoyLocal,
                nota.PreparedByUserId,
                // Quienes armaron, cambiaron o revisaron el borrador: el motor y esta fuente no los dejan aprobar (salvo Ajustes.UnaPersonaHaceTodo).
                [.. nota.Participantes(), usuario],
                huella,
                null), ct);
            if (solicitada.IsFailure) return Result.Failure<AdjustmentNoteDto>(solicitada.Error);
            if (solicitada.Value is not { } solicitud) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinPolitica());
            nota.Anotar(usuario);
            nota.PedirAprobacion(solicitud.PublicId, usuario, reloj.UtcNow);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentSubmitted, nota.PublicId,
                new { number = nota.Number, total = nota.TotalAmount, lines = nota.LineCount, contentSha256 = huella, by = actor.Clave }, ct);
            await db.SaveChangesAsync(ct);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

// ------------------------------------------------------------------------------------------------------- aprobar y rechazar --

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/approve</c> (<c>Lending.Adjustments.Approve</c>): aprueba la nota que la persona vio (<see cref="ExpectedContentSha256"/>) y,
/// en la misma transacción, la aplica (<see cref="FuenteDeAprobacionDeAjustes"/>). Si cambió, si una regla ya no se cumple o si un contrato la rechaza, no queda
/// nada. Lo mismo que decidir la solicitud desde la bandeja de aprobaciones. (nuevo)
/// </summary>
public sealed record ApproveAdjustmentNoteCommand(Guid NotePublicId, string ExpectedContentSha256, string? Reason = null)
    : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ApproveAdjustmentNoteCommandValidator : AbstractValidator<ApproveAdjustmentNoteCommand>
{
    public ApproveAdjustmentNoteCommandValidator()
    {
        RuleFor(x => x.NotePublicId).NotEmpty();
        RuleFor(x => x.ExpectedContentSha256).NotEmpty().WithMessage("Indique la huella de la nota que vio (expectedContentSha256).");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class ApproveAdjustmentNoteCommandHandler(IApplicationDbContext db, NotasDeAjuste notas, IMotorDeAprobaciones motor)
    : IRequestHandler<ApproveAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(ApproveAdjustmentNoteCommand request, CancellationToken ct)
    {
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (nota.Status == AdjustmentNoteStatus.Applied
            && string.Equals(nota.ContentSha256, request.ExpectedContentSha256, StringComparison.OrdinalIgnoreCase))
            return await notas.DtoAsync(nota.PublicId, ct);
        if (nota is not { Status: AdjustmentNoteStatus.PendingApproval, ApprovalRequestPublicId: { } solicitud })
            return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.EstadoInvalido(nota.Number, "aprobarla"));

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var decidida = await motor.DecidirAsync(new DecisionDeAprobacion(solicitud, ApprovalDecisionKind.Approve,
                string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(), request.ExpectedContentSha256), ct);
            if (decidida.IsFailure) return Result.Failure<AdjustmentNoteDto>(decidida.Error);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

/// <summary><c>POST /api/lending/adjustments/{id}/reject</c> (<c>Lending.Adjustments.Approve</c>): la nota vuelve a borrador con el motivo. (nuevo)</summary>
public sealed record RejectAdjustmentNoteCommand(Guid NotePublicId, string ExpectedContentSha256, string Reason)
    : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class RejectAdjustmentNoteCommandValidator : ValidadorConMotivo<RejectAdjustmentNoteCommand>
{
    public RejectAdjustmentNoteCommandValidator()
    {
        RuleFor(x => x.NotePublicId).NotEmpty();
        RuleFor(x => x.ExpectedContentSha256).NotEmpty();
    }
}

public sealed class RejectAdjustmentNoteCommandHandler(IApplicationDbContext db, NotasDeAjuste notas, IMotorDeAprobaciones motor)
    : IRequestHandler<RejectAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(RejectAdjustmentNoteCommand request, CancellationToken ct)
    {
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (nota is not { Status: AdjustmentNoteStatus.PendingApproval, ApprovalRequestPublicId: { } solicitud })
            return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.EstadoInvalido(nota.Number, "rechazarla"));

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var decidida = await motor.DecidirAsync(new DecisionDeAprobacion(solicitud, ApprovalDecisionKind.Reject, request.Reason.Trim(),
                request.ExpectedContentSha256), ct);
            if (decidida.IsFailure) return Result.Failure<AdjustmentNoteDto>(decidida.Error);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/withdraw</c> (<c>Lending.Adjustments.Register</c>): quien la envió (o la preparó) la retira de la aprobación; vuelve a
/// borrador con el motivo. (nuevo)
/// </summary>
public sealed record WithdrawAdjustmentNoteCommand(Guid NotePublicId, string Reason) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class WithdrawAdjustmentNoteCommandValidator : ValidadorConMotivo<WithdrawAdjustmentNoteCommand>
{
    public WithdrawAdjustmentNoteCommandValidator() => RuleFor(x => x.NotePublicId).NotEmpty();
}

public sealed class WithdrawAdjustmentNoteCommandHandler(IApplicationDbContext db, NotasDeAjuste notas, IMotorDeAprobaciones motor)
    : IRequestHandler<WithdrawAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(WithdrawAdjustmentNoteCommand request, CancellationToken ct)
    {
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (nota is not { Status: AdjustmentNoteStatus.PendingApproval, ApprovalRequestPublicId: { } solicitud })
            return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.EstadoInvalido(nota.Number, "retirarla"));

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var retirada = await motor.RetirarAsync(solicitud, request.Reason.Trim(), ct);
            if (retirada.IsFailure) return Result.Failure<AdjustmentNoteDto>(retirada.Error);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

// -------------------------------------------------------------------------------------------------------- anular y descartar --

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/void</c> (<c>Lending.Adjustments.Void</c>): anula una nota aplicada, con fecha de hoy y todo o nada: anula sus recibos sin
/// caja con el espejo de su asiento, revierte lo que hizo con saldos a favor y anticipos (falla si un saldo que creó ya se usó) y reversa su comprobante. Lo que
/// un contrato ya no admite deshacer (un crédito con pagos posteriores, una cuenta sin saldo) lo dice y no anula nada. (nuevo)
/// </summary>
public sealed record VoidAdjustmentNoteCommand(Guid NotePublicId, string Reason) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class VoidAdjustmentNoteCommandValidator : ValidadorConMotivo<VoidAdjustmentNoteCommand>
{
    public VoidAdjustmentNoteCommandValidator() => RuleFor(x => x.NotePublicId).NotEmpty();
}

public sealed class VoidAdjustmentNoteCommandHandler(
    IApplicationDbContext db,
    IAjustesEnRecaudo recaudo,
    IAjustesEnCuentas cuentas,
    AccountingPoster poster,
    NotasDeAjuste notas,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj,
    EmisorDeMensajes emisor,
    ComprobanteUnicoDeAjuste unico,
    ComprobanteDeLaNota comprobanteDeLaNota) : IRequestHandler<VoidAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(VoidAdjustmentNoteCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinUsuario());
        var motivo = request.Reason.Trim();

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var carga = await CargaDeLaNota.LeerAsync(db, recaudo, request.NotePublicId, seguimiento: true, ct);
            if (carga is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
            var nota = carga.Nota;
            if (nota.Status != AdjustmentNoteStatus.Applied) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.EstadoInvalido(nota.Number, "anularla"));
            var hoy = reloj.HoyLocal;
            var detalle = $"Anulación de la nota de ajuste {nota.Number}: {motivo}";

            // Cerrojos de Recaudo primero (pagadores y recibos), después Cartera y Contabilidad.
            var recibos = carga.Lineas.Where(l => l.ReceiptPublicId is not null).Select(l => l.ReceiptPublicId!.Value).Distinct().ToList();
            // 2026-12-08 (entrega D, D-D3): si la nota salió en un solo comprobante, su anulación también: un solo espejo.
            var unSolo = nota.AccountingDocumentPublicId is { } aplicado && AplicacionDeNotaDeAjuste.Toca(carga)
                         && await unico.EnElMismoComprobanteAsync(aplicado, recibos, ct);
            var marca = emisor.Marca;
            if (AplicacionDeNotaDeAjuste.Toca(carga))
                await recaudo.TomarCerrojosAsync(AplicacionDeNotaDeAjuste.PersonasEnOrden(carga).Select(p => p.PublicId).ToList(), recibos, ct);
            foreach (var recibo in recibos)
            {
                var anulado = await recaudo.AnularReciboAsync(recibo, detalle, ct);
                if (anulado.IsFailure) return Result.Failure<AdjustmentNoteDto>(anulado.Error);
            }
            if (carga.Lineas.Any(l => ContenidoDeLaNota.MueveSaldo(l.Kind)))
            {
                var revertidos = await recaudo.RevertirSaldosAsync(nota.PublicId, nota.Number, hoy, detalle, ct);
                if (revertidos.IsFailure) return Result.Failure<AdjustmentNoteDto>(revertidos.Error);
            }
            // 2026-12-10: las cuentas que bajó vuelven con el reverso de su operación (por su clave: una línea, una operación).
            foreach (var l in carga.Lineas.Where(ContenidoDeLaNota.EsBaja).OrderBy(l => l.Ordinal))
            {
                var reversada = await cuentas.ReversarAsync(AplicacionDeNotaDeAjuste.ClaveDeLaBaja(nota.PublicId, l.Ordinal), detalle, ct);
                if (reversada.IsFailure) return Result.Failure<AdjustmentNoteDto>(reversada.Error);
            }

            Guid? reverso = null;
            if (nota.AccountingDocumentPublicId is { } comprobante)
            {
                var original = await db.AccountingDocuments.Include(d => d.Lines).Include(d => d.VoucherType)
                    .FirstOrDefaultAsync(d => d.PublicId == comprobante, ct);
                if (original is null) return Result.Failure<AdjustmentNoteDto>(new Error("Lending.Adjustment.VoucherNotFound",
                    $"No se encontró el comprobante {nota.VoucherNumber} de la nota."));
                var origen = new AccountingOrigin(ModuloContable.Ajustes, ComprobanteDeLaNota.TipoDeOrigen, nota.PublicId);
                Result<AccountingDocument> reversado;
                if (unSolo)
                {
                    var tipo = original.VoucherType?.Code ?? string.Empty;
                    var propias = await comprobanteDeLaNota.ArmarAsync(carga, tipo, ct);
                    if (propias.IsFailure) return Result.Failure<AdjustmentNoteDto>(propias.Error);
                    // Los hechos de la anulación tienen que estar en la base (de esta transacción) para leerlos como los lee Contabilidad.
                    await db.SaveChangesAsync(ct);
                    // 2026-12-20: la anulación sale de la solicitud de la nota (si la tiene) para heredar lo que el comprobante de la nota le pidió al contrato
                    // («Ajustes.CualquierCuentaDelPlan»): su espejo usa las mismas cuentas.
                    var descripcion = detalle.Length <= AccountingPoster.LargoDeDescripcion ? detalle : detalle[..AccountingPoster.LargoDeDescripcion];
                    var anulacion = propias.Value?.Solicitud is { } deLaNota
                        ? deLaNota with { Date = hoy, Description = descripcion, Origin = origen, Lines = [] }
                        : new PostingRequest(tipo, hoy, descripcion, origen, []);
                    reversado = await unico.AnularAsync(original, propias.Value?.Solicitud.Lines ?? [], anulacion, emisor.AContabilidadDesde(marca), ct);
                }
                else reversado = await poster.PrepareReversalAsync(original, hoy, detalle, origen, ct);
                if (reversado.IsFailure) return Result.Failure<AdjustmentNoteDto>(reversado.Error);
                reverso = reversado.Value.PublicId;
            }

            nota.Anular(motivo, usuario, hoy, reverso, reloj.UtcNow);
            await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentVoided, nota.PublicId,
                new { number = nota.Number, reason = motivo, receipts = recibos.Count, voucher = nota.VoucherNumber, by = actor.Clave }, ct);
            await db.SaveChangesAsync(ct);
            return await notas.DtoAsync(nota.PublicId, ct);
        }, ct);
    }
}

/// <summary><c>POST /api/lending/adjustments/{id}/discard</c> (<c>Lending.Adjustments.Register</c>): descarta un borrador con motivo; no se borra. (nuevo)</summary>
public sealed record DiscardAdjustmentNoteCommand(Guid NotePublicId, string Reason) : IRequest<Result<AdjustmentNoteDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class DiscardAdjustmentNoteCommandValidator : ValidadorConMotivo<DiscardAdjustmentNoteCommand>
{
    public DiscardAdjustmentNoteCommandValidator() => RuleFor(x => x.NotePublicId).NotEmpty();
}

public sealed class DiscardAdjustmentNoteCommandHandler(
    IApplicationDbContext db,
    NotasDeAjuste notas,
    IActorActual actorActual,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<DiscardAdjustmentNoteCommand, Result<AdjustmentNoteDto>>
{
    public async Task<Result<AdjustmentNoteDto>> Handle(DiscardAdjustmentNoteCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.SinUsuario());
        var nota = await notas.NotaAsync(request.NotePublicId, ct);
        if (nota is null) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente());
        if (!nota.EsBorrador) return Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.NoBorrador(nota.Number));
        nota.Descartar(request.Reason.Trim(), usuario, reloj.UtcNow);
        await auditoria.EmitirNotaDeAjusteAsync(AuditEventTypes.LendingAdjustmentDiscarded, nota.PublicId,
            new { number = nota.Number, reason = request.Reason.Trim(), by = actor.Clave }, ct);
        await db.SaveChangesAsync(ct);
        return await notas.DtoAsync(nota.PublicId, ct);
    }
}
