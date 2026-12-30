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
/// Genera los documentos de nómina electrónica de un mes (FR-028): uno por empleado con todo lo que se le pagó. <b>No transmite</b>. Se
/// puede repetir: lo que no cambió queda igual, lo que cambió y no se ha transmitido se rehace, lo que está en la cola no se toca y lo
/// aceptado que cambió se informa para ajustarlo con una nota. Un rechazado se conserva y se genera otro.
/// </summary>
/// <param name="EmployeePublicIds">Nulo o vacío: todos los pagados en el mes.</param>
public sealed record GenerateElectronicPayrollCommand(short Year, byte Month, IReadOnlyList<Guid>? EmployeePublicIds = null)
    : IRequest<Result<ElectronicPayrollGeneratedDto>>;

public sealed class GenerateElectronicPayrollCommandValidator : AbstractValidator<GenerateElectronicPayrollCommand>
{
    public GenerateElectronicPayrollCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween((short)2000, (short)2100);
        RuleFor(x => x.Month).InclusiveBetween((byte)1, (byte)12);
        RuleForEach(x => x.EmployeePublicIds).NotEmpty();
    }
}

public sealed class GenerateElectronicPayrollCommandHandler(
    IApplicationDbContext db, ElectronicPayrollMonthLoader loader, IDateTimeService clock, ICurrentUserService user, PayrollAuditEmitter audit)
    : IRequestHandler<GenerateElectronicPayrollCommand, Result<ElectronicPayrollGeneratedDto>>
{
    public const string OwnerEntityType = nameof(ElectronicPayrollDocument);

    public async Task<Result<ElectronicPayrollGeneratedDto>> Handle(GenerateElectronicPayrollCommand request, CancellationToken ct)
    {
        List<int>? solo = null;
        if (request.EmployeePublicIds is { Count: > 0 } pedidos)
            solo = await db.Employees.AsNoTracking().Where(e => pedidos.Contains(e.PublicId)).Select(e => e.Id).ToListAsync(ct);

        var load = await loader.LoadAsync(request.Year, request.Month, solo, ct);
        var documentos = (await db.ElectronicPayrollDocuments
                .Where(d => d.Year == request.Year && d.Month == request.Month && d.Environment == load.Environment && (solo == null || solo.Contains(d.EmployeeId)))
                .ToListAsync(ct))
            .ToLookup(d => d.EmployeeId);
        if (load.Employees.Count == 0 && documentos.Count == 0) return Result.Failure<ElectronicPayrollGeneratedDto>(ElectronicPayrollErrors.NothingPaid);

        var ahora = clock.UtcNow;
        int creados = 0, rehechos = 0, iguales = 0, enProceso = 0, porAjustar = 0, descartados = 0;
        var bloqueados = new List<ElectronicPayrollBlockedDto>();
        var tocados = new List<ElectronicPayrollDocument>();

        var porEmpleado = load.Employees.ToDictionary(e => e.EmployeeId);
        foreach (var id in porEmpleado.Keys.Union(documentos.Select(g => g.Key)).ToList())
        {
            var mes = porEmpleado.GetValueOrDefault(id);
            var vigente = ElectronicPayrollLifecycle.Current(documentos[id]);
            if (vigente is not null && ElectronicPayrollLifecycle.InFlight(vigente)) { enProceso++; continue; }
            if (vigente is { Status: ElectronicPayrollDocumentStatus.Accepted })
            {
                if (ElectronicPayrollLifecycle.SourceChanged(vigente, mes)) porAjustar++; else iguales++;
                continue;
            }
            if (vigente is not null && ElectronicPayrollLifecycle.UpToDate(vigente, mes)) { iguales++; continue; }
            if (mes is { Translation.HasBlocking: true })
            {
                bloqueados.Add(new ElectronicPayrollBlockedDto(mes.EmployeePublicId, mes.EmployeeName, mes.Translation.Issues.Select(ElectronicPayrollIssueDto.From).ToList()));
                continue;
            }

            if (vigente is null)
            {
                if (mes is null) continue; // eliminado o rechazado, y sin pagos en el mes
                var nuevo = ElectronicPayrollLifecycle.New(id, request.Year, request.Month, load.Environment);
                ElectronicPayrollLifecycle.Fill(nuevo, mes, ahora, user.UserName, isNew: true);
                db.ElectronicPayrollDocuments.Add(nuevo);
                tocados.Add(nuevo);
                creados++;
                continue;
            }

            // Generado y sin transmitir, y la nómina cambió.
            if (vigente.AdjustsDocumentId is { } ajustaA)
            {
                var original = documentos[id].FirstOrDefault(d => d.Id == ajustaA);
                if (original is not null && ElectronicPayrollLifecycle.UpToDate(original, mes)) Descartar(vigente); // volvió a lo aceptado: la nota sobra
                else if (mes is null) { ElectronicPayrollLifecycle.FillElimination(vigente, ahora, user.UserName, isNew: false); Rehecho(vigente); }
                else { vigente.NoteType = AdjustmentNoteType.Replace; ElectronicPayrollLifecycle.Fill(vigente, mes, ahora, user.UserName, isNew: false); Rehecho(vigente); }
            }
            else if (mes is null) Descartar(vigente);
            else { ElectronicPayrollLifecycle.Fill(vigente, mes, ahora, user.UserName, isNew: false); Rehecho(vigente); }
        }

        await db.SaveChangesAsync(ct);

        foreach (var d in tocados)
            await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollGenerated, OwnerEntityType, d.PublicId, null, new
            {
                period = $"{d.Year}-{d.Month:00}", type = d.DocumentType, note = d.NoteType?.ToString(), version = d.Version, environment = d.Environment.ToString(),
                accrued = d.TotalAccrued, deductions = d.TotalDeductions, net = d.TotalNet, fingerprint = d.SourceFingerprint, discarded = d.IsDeleted,
            }, ct);

        return Result.Success(new ElectronicPayrollGeneratedDto(creados, rehechos, iguales, enProceso, porAjustar, descartados, bloqueados));

        void Rehecho(ElectronicPayrollDocument d) { rehechos++; tocados.Add(d); }
        void Descartar(ElectronicPayrollDocument d)
        {
            // Nunca salió hacia la DIAN: se retira con borrado lógico y queda en la auditoría.
            d.IsDeleted = true; d.DeletedAt = ahora; d.DeletedBy = user.UserName;
            descartados++;
            tocados.Add(d);
        }
    }
}
