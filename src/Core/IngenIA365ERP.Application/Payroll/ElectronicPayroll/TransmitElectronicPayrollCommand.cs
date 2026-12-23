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
/// La responsable pide transmitir los documentos elegidos (FR-029): es la única puerta por la que un documento sale. Congela lo que se
/// manda y lo pone en la cola; no llama al servicio. Un documento que ya no dice lo mismo que la nómina no se manda.
/// </summary>
public sealed record TransmitElectronicPayrollCommand(IReadOnlyList<Guid> DocumentPublicIds) : IRequest<Result<ElectronicPayrollQueuedDto>>;

public sealed class TransmitElectronicPayrollCommandValidator : AbstractValidator<TransmitElectronicPayrollCommand>
{
    public TransmitElectronicPayrollCommandValidator()
    {
        RuleFor(x => x.DocumentPublicIds).NotEmpty().WithMessage("Elija al menos un documento.");
        RuleForEach(x => x.DocumentPublicIds).NotEmpty();
    }
}

public sealed record ElectronicPayrollQueuedDto(int Queued, IReadOnlyList<ElectronicPayrollNotQueuedDto> NotQueued);

public sealed record ElectronicPayrollNotQueuedDto(Guid DocumentPublicId, string Reason);

public sealed class TransmitElectronicPayrollCommandHandler(
    IApplicationDbContext db, ElectronicPayrollMonthLoader loader, IElectronicPayrollGateway gateway, IDateTimeService clock, ICurrentUserService user,
    PayrollAuditEmitter audit) : IRequestHandler<TransmitElectronicPayrollCommand, Result<ElectronicPayrollQueuedDto>>
{
    public async Task<Result<ElectronicPayrollQueuedDto>> Handle(TransmitElectronicPayrollCommand request, CancellationToken ct)
    {
        var settings = await db.ElectronicPayrollSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (settings is not { IsEnabled: true }) return Result.Failure<ElectronicPayrollQueuedDto>(ElectronicPayrollErrors.NotEnabled);
        var faltan = ElectronicPayrollSettingsRules.Missing(settings);
        if (faltan.Count > 0) return Result.Failure<ElectronicPayrollQueuedDto>(ElectronicPayrollErrors.SettingsIncomplete(faltan));
        if (!gateway.Endpoints(settings.Environment).Contains(settings.ServiceEndpointKey!, StringComparer.OrdinalIgnoreCase))
            return Result.Failure<ElectronicPayrollQueuedDto>(ElectronicPayrollErrors.EndpointUnknown(settings.ServiceEndpointKey!));

        var pedidos = request.DocumentPublicIds.Distinct().ToList();
        var documentos = await db.ElectronicPayrollDocuments.Include(d => d.AdjustsDocument).Where(d => pedidos.Contains(d.PublicId)).ToListAsync(ct);
        var fuera = pedidos.Except(documentos.Select(d => d.PublicId))
            .Select(id => new ElectronicPayrollNotQueuedDto(id, ElectronicPayrollErrors.DocumentNotFound.Message)).ToList();

        var ahora = clock.UtcNow;
        var enCola = new List<ElectronicPayrollDocument>();
        foreach (var grupo in documentos.GroupBy(d => (d.Year, d.Month)))
        {
            var mes = (await loader.LoadAsync(grupo.Key.Year, grupo.Key.Month, grupo.Select(d => d.EmployeeId).Distinct().ToList(), ct))
                .Employees.ToDictionary(e => e.EmployeeId);
            foreach (var d in grupo)
            {
                if (WhyNot(d, settings.Environment, mes.GetValueOrDefault(d.EmployeeId)) is { } motivo)
                {
                    fuera.Add(new ElectronicPayrollNotQueuedDto(d.PublicId, motivo));
                    continue;
                }
                ElectronicPayrollRequest.Freeze(d, settings, d.AdjustsDocument, clock.HoyLocal);
                d.TranslatedErrorsJson = null;
                d.TransmitRequestedAt = d.NextAttemptAt = ahora;
                d.TransmitRequestedBy = user.UserName;
                enCola.Add(d);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ElectronicPayrollQueuedDto>(ElectronicPayrollErrors.Changed);
        }

        foreach (var d in enCola)
            await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollTransmitted, GenerateElectronicPayrollCommandHandler.OwnerEntityType, d.PublicId, null, new
            {
                period = $"{d.Year}-{d.Month:00}", type = d.DocumentType, note = d.NoteType?.ToString(), version = d.Version, environment = d.Environment.ToString(),
                net = d.TotalNet, fingerprint = d.SourceFingerprint, key = d.IdempotencyKey,
            }, ct);
        return Result.Success(new ElectronicPayrollQueuedDto(enCola.Count, fuera));
    }

    private static string? WhyNot(ElectronicPayrollDocument d, Domain.Enums.Dian.DianEnvironment environment, ElectronicPayrollEmployeeMonth? month)
    {
        if (d.Status != ElectronicPayrollDocumentStatus.Generated || d.TransmitRequestedAt is not null) return "Ya se pidió transmitirlo.";
        if (d.Environment != environment) return "Se generó en el otro ambiente (pruebas o producción): genere el mes de nuevo.";
        if (!ElectronicPayrollLifecycle.UpToDate(d, month)) return "La nómina cambió después de generarlo: genere el mes de nuevo.";
        if (d.AdjustsDocumentId is not null && d.AdjustsDocument is not { Status: ElectronicPayrollDocumentStatus.Accepted, Cune: not null })
            return "El documento que ajusta ya no está aceptado.";
        return null;
    }
}

/// <summary>Vuelve a poner en la cola un documento que agotó los reintentos. Conserva la clave: si la DIAN ya lo tiene, no se duplica.</summary>
public sealed record RetryElectronicPayrollCommand(Guid DocumentPublicId) : IRequest<Result>;

public sealed class RetryElectronicPayrollCommandValidator : AbstractValidator<RetryElectronicPayrollCommand>
{
    public RetryElectronicPayrollCommandValidator() => RuleFor(x => x.DocumentPublicId).NotEmpty();
}

public sealed class RetryElectronicPayrollCommandHandler(IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, PayrollAuditEmitter audit)
    : IRequestHandler<RetryElectronicPayrollCommand, Result>
{
    public async Task<Result> Handle(RetryElectronicPayrollCommand request, CancellationToken ct)
    {
        var d = await db.ElectronicPayrollDocuments.FirstOrDefaultAsync(x => x.PublicId == request.DocumentPublicId, ct);
        if (d is null) return Result.Failure(ElectronicPayrollErrors.DocumentNotFound);
        if (!ElectronicPayrollLifecycle.InFlight(d)) return Result.Failure(ElectronicPayrollErrors.NotRetryable);

        // Con reintentos pendientes sólo se adelanta el turno; agotado, la cuenta empieza de nuevo.
        if (d.DeadAt is not null) d.TransmitRequestedAt = clock.UtcNow;
        d.DeadAt = null;
        d.NextAttemptAt = clock.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(ElectronicPayrollErrors.Changed);
        }
        await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollTransmitted, GenerateElectronicPayrollCommandHandler.OwnerEntityType, d.PublicId, null,
            new { retry = true, by = user.UserName, key = d.IdempotencyKey, attempts = d.AttemptCount }, ct);
        return Result.Success();
    }
}
