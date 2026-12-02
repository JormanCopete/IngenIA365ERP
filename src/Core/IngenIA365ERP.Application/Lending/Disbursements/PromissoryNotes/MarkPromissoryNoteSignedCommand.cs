using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;

namespace IngenIA365ERP.Application.Lending.Disbursements.PromissoryNotes;

/// <summary>
/// Marca firmado el pagaré físico (2026-12-02, pedido del dueño: generar el pagaré en la solicitud, hacerlo firmar y desembolsar sin escanearlo;
/// <c>POST /api/lending/promissory-notes/{id}/signed</c>, <c>Lending.PromissoryNotes.Manage</c>, con clave). Sólo un físico creado o pendiente de
/// firma (<c>Lending.PromissoryNote.InvalidState</c>), con la fecha de firma, que no puede ser futura ni anterior a la emisión. Queda
/// <c>Signed</c>, que ya perfecciona el físico para desembolsar (FR-044); la custodia con el escaneo se puede registrar después. (nuevo)
/// </summary>
public sealed record MarkPromissoryNoteSignedCommand(Guid PromissoryNotePublicId, DateOnly SignedOn) : IRequest<Result<PromissoryNoteDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class MarkPromissoryNoteSignedCommandValidator : AbstractValidator<MarkPromissoryNoteSignedCommand>
{
    public MarkPromissoryNoteSignedCommandValidator()
    {
        RuleFor(x => x.PromissoryNotePublicId).NotEmpty();
        RuleFor(x => x.SignedOn).NotEmpty().WithMessage("Indique cuándo firmó el deudor el pagaré.");
    }
}

public sealed class MarkPromissoryNoteSignedCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    IDateTimeService reloj) : IRequestHandler<MarkPromissoryNoteSignedCommand, Result<PromissoryNoteDto>>
{
    public async Task<Result<PromissoryNoteDto>> Handle(MarkPromissoryNoteSignedCommand request, CancellationToken ct)
    {
        var leido = await DepositoDelPagare.LeerAsync(db, alcance, auditoria, request.PromissoryNotePublicId, seguir: true, ct);
        if (leido.IsFailure) return Falla(leido.Error);
        var p = leido.Value.Pagare;
        if (p.Kind != PromissoryNoteKind.Physical || p.Status is not (PromissoryNoteStatus.Created or PromissoryNoteStatus.PendingSignature))
            return Falla(ErroresDePagare.EstadoInvalido(p.Status.ToString(), p.Kind == PromissoryNoteKind.Physical
                ? "sólo se marca firmado un pagaré físico creado o pendiente de firma."
                : "la firma del desmaterializado la informa el depósito: actualice el estado del pagaré."));

        var hoy = reloj.HoyLocal;
        if (request.SignedOn > hoy)
            return Falla(new ErrorConDatos(ErroresDePagare.CodigoEstadoInvalido, "La fecha de firma no puede ser futura.", new { signedOn = request.SignedOn }));
        if (request.SignedOn < p.IssuedOn)
            return Falla(new ErrorConDatos(ErroresDePagare.CodigoEstadoInvalido,
                $"La fecha de firma no puede ser anterior a la emisión del pagaré ({p.IssuedOn:dd/MM/yyyy}).", new { signedOn = request.SignedOn, issuedOn = p.IssuedOn }));

        p.Status = PromissoryNoteStatus.Signed;
        // Firmado hoy: el instante; otro día: ese día a la misma hora (UTC, como todo instante).
        var ahora = reloj.UtcNow;
        p.SignedAt = request.SignedOn == hoy ? ahora : request.SignedOn.ToDateTime(TimeOnly.FromDateTime(ahora), DateTimeKind.Utc);
        await db.SaveChangesAsync(ct);
        return Result.Success((await DepositoDelPagare.DtosAsync(db, null, [p], ct))[0]);
    }

    private static Result<PromissoryNoteDto> Falla(Error e) => Result.Failure<PromissoryNoteDto>(e);
}
