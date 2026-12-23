using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Payroll.Vacations;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Payroll.Settlements.Calendar;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>El mes completo: cada empleado pagado, su documento y qué falta; los que no tienen marca de pago; y el plazo.</summary>
public sealed record GetElectronicPayrollMonthQuery(short Year, byte Month) : IRequest<Result<ElectronicPayrollMonthDto>>;

public sealed class GetElectronicPayrollMonthQueryValidator : AbstractValidator<GetElectronicPayrollMonthQuery>
{
    public GetElectronicPayrollMonthQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween((short)2000, (short)2100);
        RuleFor(x => x.Month).InclusiveBetween((byte)1, (byte)12);
    }
}

public sealed class GetElectronicPayrollMonthQueryHandler(IApplicationDbContext db, ElectronicPayrollMonthLoader loader, PayrollPolicyReader policies, IDateTimeService clock)
    : IRequestHandler<GetElectronicPayrollMonthQuery, Result<ElectronicPayrollMonthDto>>
{
    public async Task<Result<ElectronicPayrollMonthDto>> Handle(GetElectronicPayrollMonthQuery request, CancellationToken ct)
    {
        var load = await loader.LoadAsync(request.Year, request.Month, null, ct);
        var documentos = (await db.ElectronicPayrollDocuments.AsNoTracking()
            .Where(d => d.Year == request.Year && d.Month == request.Month && d.Environment == load.Environment).ToListAsync(ct)).ToLookup(d => d.EmployeeId);

        var filas = new List<ElectronicPayrollRowDto>();
        foreach (var e in load.Employees)
            filas.Add(Row(e.EmployeePublicId, e.EmployeeName, e.Document, e, documentos[e.EmployeeId]));

        // Con documento y ya sin pagos en el mes: un aceptado que hay que eliminar, o un borrador que sobra.
        var conPago = load.Employees.Select(e => e.EmployeeId).ToHashSet();
        var sinPago = documentos.Where(g => !conPago.Contains(g.Key) && ElectronicPayrollLifecycle.Current(g) is not null).Select(g => g.Key).ToList();
        if (sinPago.Count > 0)
        {
            var personas = await (from e in db.Employees.AsNoTracking() join p in db.People.AsNoTracking() on e.PersonId equals p.Id
                                  where sinPago.Contains(e.Id) select new { e.Id, e.PublicId, Person = p }).ToListAsync(ct);
            filas.AddRange(personas.Select(p => Row(p.PublicId, ElectronicPayrollMonthLoader.FullName(p.Person), p.Person.TaxId, null, documentos[p.Id])));
        }

        var fin = new DateOnly(request.Year, request.Month, 1).AddMonths(1).AddDays(-1);
        return Result.Success(new ElectronicPayrollMonthDto(
            request.Year, request.Month, load.Environment.ToString(), load.Settings?.IsEnabled ?? false,
            ElectronicPayrollSettingsRules.Missing(load.Settings), await DeadlineAsync(fin, ct), clock.HoyLocal > fin,
            filas.OrderBy(f => f.EmployeeName, StringComparer.CurrentCultureIgnoreCase).ToList(),
            load.Unpaid.Select(u => new ElectronicPayrollUnpaidDto(u.EmployeePublicId, u.EmployeeName, u.Label)).ToList()));
    }

    private static ElectronicPayrollRowDto Row(Guid publicId, string name, string document, ElectronicPayrollEmployeeMonth? month, IEnumerable<ElectronicPayrollDocument> docs)
    {
        var lista = docs.ToList();
        var vigente = ElectronicPayrollLifecycle.Current(lista);
        var rechazado = lista.Where(d => d.Status == ElectronicPayrollDocumentStatus.Rejected).MaxBy(d => d.Id);
        var estado = ElectronicPayrollLifecycle.StateOf(vigente, rechazado, month);
        var muestra = vigente ?? (estado == ElectronicPayrollRowState.Rejected ? rechazado : null);

        // Lo que ya salió se muestra con sus propios valores; lo que está por salir, con los de la nómina de hoy.
        var propio = vigente is not null && estado is not ElectronicPayrollRowState.Outdated;
        var t = month?.Translation;
        var avisos = t?.Issues.Select(ElectronicPayrollIssueDto.From).ToList() ?? [];
        // Una nota rechazada deja rigiendo al original, pero su motivo se tiene que ver.
        var conMotivo = rechazado is not null && (vigente is null || rechazado.Id > vigente.Id) ? rechazado : muestra;
        if (conMotivo is { TranslatedErrorsJson: { } errores })
            avisos.InsertRange(0, JsonSerializer.Deserialize<List<ElectronicPayrollIssueDto>>(errores, ElectronicPayrollMonthLoader.ContractJson) ?? []);
        return new ElectronicPayrollRowDto(publicId, name, document, estado,
            propio ? vigente!.TotalAccrued : t?.TotalAccrued ?? 0m, propio ? vigente!.TotalDeductions : t?.TotalDeductions ?? 0m,
            propio ? vigente!.TotalNet : t?.TotalNet ?? 0m, propio ? vigente!.RoundingDifference : t?.RoundingDifference ?? 0m,
            month?.PaymentDates ?? [], month?.Sources ?? [], avisos,
            muestra?.PublicId, muestra?.DocumentType, muestra?.NoteType, string.IsNullOrEmpty(muestra?.Number) ? null : muestra.Number, muestra?.Cune);
    }

    /// <summary>El plazo de la norma (días del mes siguiente), en calendario o hábiles según la política; nulo si no hay parámetro vigente.</summary>
    private async Task<DateOnly?> DeadlineAsync(DateOnly fin, CancellationToken ct)
    {
        var corte = fin.ToDateTime(TimeOnly.MinValue);
        var dias = await db.PayrollLegalParameters.AsNoTracking()
            .Where(p => p.Code == ElectronicPayrollParameterCodes.TransmissionDeadlineDays && p.ValidFrom <= corte && (p.ValidTo == null || p.ValidTo >= corte))
            .OrderByDescending(p => p.ValidFrom).Select(p => p.Value).FirstOrDefaultAsync(ct);
        if (dias is not > 0m) return null;
        var politicas = await policies.ReadAsync(fin, ct);
        if (politicas.DianPlazoComputo == ComputoDePlazo.Calendario) return fin.AddDays((int)dias.Value);
        var inicio = fin.AddDays(1);
        var festivos = await VacationQueriesSupport.FestivosAsync(db, inicio, inicio.AddMonths(2), ct);
        return DateOnly.FromDateTime(DiasHabiles.FinDeHabiles(inicio.ToDateTime(TimeOnly.MinValue), (int)dias.Value, SemanaLaboral.LunesAViernes, festivos.Keys));
    }
}

// ----------------------------------------------------------------------------------------------- detalle --

/// <summary>Un documento con su contenido traducido, sus intentos y sus archivos.</summary>
public sealed record GetElectronicPayrollDocumentQuery(Guid DocumentPublicId) : IRequest<Result<ElectronicPayrollDocumentDto>>;

public sealed class GetElectronicPayrollDocumentQueryValidator : AbstractValidator<GetElectronicPayrollDocumentQuery>
{
    public GetElectronicPayrollDocumentQueryValidator() => RuleFor(x => x.DocumentPublicId).NotEmpty();
}

public sealed record ElectronicPayrollDocumentDto(
    Guid PublicId, Guid EmployeePublicId, string EmployeeName, short Year, byte Month, string Environment, short DocumentType, AdjustmentNoteType? NoteType,
    string? AdjustsNumber, ElectronicPayrollDocumentStatus Status, bool InQueue, bool Stuck, int Version, string? Number, string? Cune, string? QrUrl,
    DateOnly IssueDate, DateTime? AcceptedAt, string? DianStatusCode, string? DianStatusDescription, int AttemptCount, DateTime? NextAttemptAt,
    decimal TotalAccrued, decimal TotalDeductions, decimal TotalNet, decimal RoundingDifference, IReadOnlyList<ElectronicPayrollLineDto> Lines,
    IReadOnlyList<ElectronicPayrollSourceRunDto> Sources, IReadOnlyList<ElectronicPayrollIssueDto> Errors, IReadOnlyList<ElectronicPayrollIssueDto> Warnings,
    bool HasXml, bool HasResponse, bool HasPdf, IReadOnlyList<ElectronicPayrollTransmissionDto> Transmissions);

public sealed record ElectronicPayrollTransmissionDto(
    int Attempt, TransmissionOperation Operation, DateTime RequestedAt, string RequestedBy, TransmissionOutcome Outcome, int? HttpStatus, string? Message);

public sealed class GetElectronicPayrollDocumentQueryHandler(IApplicationDbContext db) : IRequestHandler<GetElectronicPayrollDocumentQuery, Result<ElectronicPayrollDocumentDto>>
{
    public async Task<Result<ElectronicPayrollDocumentDto>> Handle(GetElectronicPayrollDocumentQuery request, CancellationToken ct)
    {
        var d = await db.ElectronicPayrollDocuments.AsNoTracking().Include(x => x.Transmissions).Include(x => x.AdjustsDocument)
            .FirstOrDefaultAsync(x => x.PublicId == request.DocumentPublicId, ct);
        if (d is null) return Result.Failure<ElectronicPayrollDocumentDto>(ElectronicPayrollErrors.DocumentNotFound);
        var quien = await (from e in db.Employees.AsNoTracking() join p in db.People.AsNoTracking() on e.PersonId equals p.Id
                           where e.Id == d.EmployeeId select new { e.PublicId, Person = p }).FirstAsync(ct);
        return Result.Success(new ElectronicPayrollDocumentDto(
            d.PublicId, quien.PublicId, ElectronicPayrollMonthLoader.FullName(quien.Person), d.Year, d.Month, d.Environment.ToString(), d.DocumentType, d.NoteType,
            d.AdjustsDocument?.Number, d.Status, ElectronicPayrollLifecycle.InFlight(d), d.DeadAt is not null, d.Version, string.IsNullOrEmpty(d.Number) ? null : d.Number,
            d.Cune, d.QrUrl, d.GenerationDate, d.AcceptedAt, d.DianStatusCode, d.DianStatusDescription, d.AttemptCount, d.NextAttemptAt,
            d.TotalAccrued, d.TotalDeductions, d.TotalNet, d.RoundingDifference, Read<PayrollDocumentContent>(d.ContentJson) is { } c ? ElectronicPayrollBreakdown.Of(c) : [],
            Read<List<ElectronicPayrollSourceRunDto>>(d.SourceRunsJson) ?? [], Read<List<ElectronicPayrollIssueDto>>(d.TranslatedErrorsJson) ?? [],
            Read<List<ElectronicPayrollIssueDto>>(d.WarningsJson) ?? [],
            d.SignedXmlAttachmentPublicId is not null, d.ApplicationResponseAttachmentPublicId is not null, d.GraphicPdfAttachmentPublicId is not null,
            d.Transmissions.OrderByDescending(t => t.Attempt)
                .Select(t => new ElectronicPayrollTransmissionDto(t.Attempt, t.Operation, t.RequestedAt, t.RequestedBy, t.Outcome, t.ServiceHttpStatus, t.StatusMessage ?? t.StatusDescription)).ToList()));
    }

    private static T? Read<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, ElectronicPayrollMonthLoader.ContractJson);
}
