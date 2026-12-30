using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Payroll;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>
/// Crea la nota de ajuste de un documento aceptado cuyo mes cambió (FR-030): reemplazar si el empleado conserva pagos en el mes, eliminar si
/// ya no tiene ninguno. No transmite. El original sigue rigiendo hasta que la DIAN acepte la nota, y una nota aceptada se ajusta igual.
/// </summary>
public sealed record AdjustElectronicPayrollCommand(Guid DocumentPublicId) : IRequest<Result<ElectronicPayrollAdjustmentDto>>;

public sealed class AdjustElectronicPayrollCommandValidator : AbstractValidator<AdjustElectronicPayrollCommand>
{
    public AdjustElectronicPayrollCommandValidator() => RuleFor(x => x.DocumentPublicId).NotEmpty();
}

public sealed record ElectronicPayrollAdjustmentDto(Guid DocumentPublicId, AdjustmentNoteType NoteType);

public sealed class AdjustElectronicPayrollCommandHandler(
    IApplicationDbContext db, ElectronicPayrollMonthLoader loader, IDateTimeService clock, ICurrentUserService user, PayrollAuditEmitter audit)
    : IRequestHandler<AdjustElectronicPayrollCommand, Result<ElectronicPayrollAdjustmentDto>>
{
    public async Task<Result<ElectronicPayrollAdjustmentDto>> Handle(AdjustElectronicPayrollCommand request, CancellationToken ct)
    {
        var original = await db.ElectronicPayrollDocuments.FirstOrDefaultAsync(d => d.PublicId == request.DocumentPublicId, ct);
        if (original is null) return Failure(ElectronicPayrollErrors.DocumentNotFound);
        if (original.Status != ElectronicPayrollDocumentStatus.Accepted || original.NoteType == AdjustmentNoteType.Eliminate) return Failure(ElectronicPayrollErrors.NotAccepted);
        if (await db.ElectronicPayrollDocuments.AnyAsync(d => d.AdjustsDocumentId == original.Id && d.Status != ElectronicPayrollDocumentStatus.Rejected, ct))
            return Failure(ElectronicPayrollErrors.AdjustmentPending);

        var load = await loader.LoadAsync(original.Year, original.Month, [original.EmployeeId], ct);
        var mes = load.Employees.FirstOrDefault(e => e.EmployeeId == original.EmployeeId);
        if (ElectronicPayrollLifecycle.UpToDate(original, mes)) return Failure(ElectronicPayrollErrors.NoChange);
        if (mes is { Translation.HasBlocking: true }) return Failure(ElectronicPayrollErrors.Blocked(mes.Translation.Issues));

        var ahora = clock.UtcNow;
        var nota = ElectronicPayrollLifecycle.New(original.EmployeeId, original.Year, original.Month, original.Environment, original);
        if (mes is null) ElectronicPayrollLifecycle.FillElimination(nota, ahora, user.UserName, isNew: true);
        else ElectronicPayrollLifecycle.Fill(nota, mes, ahora, user.UserName, isNew: true);
        db.ElectronicPayrollDocuments.Add(nota);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // El índice único de la nota viva: otra persona la creó a la vez.
            return Failure(ElectronicPayrollErrors.AdjustmentPending);
        }

        await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollGenerated, GenerateElectronicPayrollCommandHandler.OwnerEntityType, nota.PublicId,
            new { number = original.Number, net = original.TotalNet, fingerprint = original.SourceFingerprint },
            new { note = nota.NoteType?.ToString(), adjusts = original.Number, net = nota.TotalNet, fingerprint = nota.SourceFingerprint }, ct);
        return Result.Success(new ElectronicPayrollAdjustmentDto(nota.PublicId, nota.NoteType!.Value));
    }

    private static Result<ElectronicPayrollAdjustmentDto> Failure(Error error) => Result.Failure<ElectronicPayrollAdjustmentDto>(error);
}
