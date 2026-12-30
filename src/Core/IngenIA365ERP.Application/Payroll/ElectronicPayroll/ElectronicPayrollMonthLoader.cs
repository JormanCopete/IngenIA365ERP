using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Payroll.Settlements.Common;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Dian;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.Calculation;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Payroll.Pila;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>Una corrida fuente del documento, como queda en <c>SourceRunsJson</c>.</summary>
public sealed record ElectronicPayrollSourceRunDto(
    Guid RunPublicId, string Kind, int Version, string Label, DateOnly PaidOn, decimal Earnings, decimal Deductions, decimal NetPay);

/// <summary>Un empleado del mes con su contenido ya traducido.</summary>
/// <param name="Fingerprint">SHA-256 de las líneas y fechas de pago normalizadas: cambia si cambia lo pagado.</param>
/// <param name="ContentJson">El contenido serializado; nulo si algo bloquea.</param>
public sealed record ElectronicPayrollEmployeeMonth(
    int EmployeeId,
    Guid EmployeePublicId,
    string EmployeeName,
    string Document,
    PayrollMonthTranslation Translation,
    IReadOnlyList<ElectronicPayrollSourceRunDto> Sources,
    IReadOnlyList<DateOnly> PaymentDates,
    int WorkedDays,
    string Fingerprint,
    string? ContentJson);

/// <summary>Alguien con una corrida aprobada del mes y sin la marca de pago: no va en el documento hasta que se pague.</summary>
public sealed record ElectronicPayrollUnpaid(int EmployeeId, Guid EmployeePublicId, string EmployeeName, string Label);

public sealed record ElectronicPayrollMonthLoad(
    short Year,
    byte Month,
    DianEnvironment Environment,
    ElectronicPayrollSettings? Settings,
    IReadOnlyList<ElectronicPayrollEmployeeMonth> Employees,
    IReadOnlyList<ElectronicPayrollUnpaid> Unpaid);

/// <summary>
/// Reúne lo pagado a cada empleado en un mes (feature 010, US6): <b>todas</b> las corridas aprobadas —ordinarias, prima, vacaciones,
/// cesantías y definitivas— cuya marca de pago vigente cae en el mes. Manda la fecha de pago, no el período liquidado: el documento
/// soporta el pago. Consulta por conjuntos y no escribe.
/// </summary>
public sealed class ElectronicPayrollMonthLoader(IApplicationDbContext db, PayrollPolicyReader policies)
{
    /// <summary>El JSON del contrato de Conecta: camelCase, fechas ISO, sin nulos.</summary>
    public static readonly JsonSerializerOptions ContractJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<ElectronicPayrollMonthLoad> LoadAsync(short year, byte month, IReadOnlyCollection<int>? onlyEmployees, CancellationToken ct)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var settings = await db.ElectronicPayrollSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct);
        var environment = settings?.Environment ?? DianEnvironment.Testing;

        // Un día de holgura a cada lado: la hora guardada es UTC y el mes es el de Colombia.
        var desde = DateTime.SpecifyKind(first.AddDays(-1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var hasta = DateTime.SpecifyKind(last.AddDays(2).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var candidatos = await (
            from pay in db.PayrollPayments.AsNoTracking()
            join re in db.PayrollRunEmployees.AsNoTracking() on pay.PayrollRunEmployeeId equals re.Id
            join r in db.PayrollRuns.AsNoTracking() on re.PayrollRunId equals r.Id
            where !pay.IsReverted && r.Status == PayrollRunStatus.Approved && pay.PaidAt >= desde && pay.PaidAt < hasta
                  && (onlyEmployees == null || onlyEmployees.Contains(re.EmployeeId))
            select new { Payment = pay, RunEmployee = re, Run = r }).ToListAsync(ct);
        var pagados = candidatos
            .Select(x => (x.Payment, x.RunEmployee, x.Run, PaidOn: PaidOn(x.Payment.PaidAt)))
            .Where(x => x.PaidOn >= first && x.PaidOn <= last)
            .ToList();
        var ids = pagados.Select(x => x.RunEmployee.EmployeeId).Distinct().ToList();
        var unpaid = await UnpaidAsync(year, month, first, last, onlyEmployees, ct);
        if (ids.Count == 0) return new ElectronicPayrollMonthLoad(year, month, environment, settings, [], unpaid);

        var politicas = await policies.ReadAsync(last, ct);
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);

        var reIds = pagados.Select(x => x.RunEmployee.Id).ToList();
        var lineas = (await (
            from l in db.PayrollRunLines.AsNoTracking()
            join c in db.PayrollConceptDefinitions.AsNoTracking().IgnoreQueryFilters() on l.ConceptDefinitionId equals c.Id
            where reIds.Contains(l.PayrollRunEmployeeId)
            select new { Line = l, c.DianElement }).ToListAsync(ct)).ToLookup(x => x.Line.PayrollRunEmployeeId);

        var periodoIds = pagados.Where(x => x.Run.PayPeriodId != null).Select(x => x.Run.PayPeriodId!.Value).Distinct().ToList();
        var periodos = await db.PayPeriods.AsNoTracking().Where(p => periodoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var novedadIds = lineas.SelectMany(g => g).Where(x => x.Line.NoveltyId != null).Select(x => x.Line.NoveltyId!.Value).Distinct().ToList();
        var novedades = await db.PayrollNovelties.AsNoTracking().Where(n => novedadIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);
        var movimientoIds = pagados.Where(x => x.Run.VacationMovementId != null).Select(x => x.Run.VacationMovementId!.Value).Distinct().ToList();
        var movimientos = await db.VacationMovements.AsNoTracking().Where(m => movimientoIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);

        var empleados = await (
            from e in db.Employees.AsNoTracking()
            join p in db.People.AsNoTracking() on e.PersonId equals p.Id
            where ids.Contains(e.Id)
            select new { Employee = e, Person = p }).ToListAsync(ct);
        var planes = await db.PayrollPlans.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Periodicity, ct);
        var bancoIds = empleados.Where(x => x.Employee.DisbursementBankId != null).Select(x => x.Employee.DisbursementBankId!.Value).Distinct().ToList();
        var bancos = await db.Banks.AsNoTracking().Where(b => bancoIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var retiros = (await db.EmploymentTerminations.AsNoTracking()
            .Where(t => ids.Contains(t.EmployeeId) && t.Status == TerminationStatus.Settled)
            .Select(t => new { t.EmployeeId, t.TerminationDate }).ToListAsync(ct)).ToLookup(t => t.EmployeeId, t => t.TerminationDate);
        var limiteDeSalario = pagados.Where(x => x.Run.PayPeriodId != null).Select(x => periodos[x.Run.PayPeriodId!.Value].EndDate)
            .Append(last.ToDateTime(TimeOnly.MinValue)).Max();
        var cambios = (await db.SalaryChanges.AsNoTracking().Where(s => ids.Contains(s.EmployeeId) && s.EffectiveDate <= limiteDeSalario)
            .OrderBy(s => s.EffectiveDate).ToListAsync(ct)).ToLookup(s => s.EmployeeId);

        var porEmpleado = pagados.ToLookup(x => x.RunEmployee.EmployeeId);
        var salida = new List<ElectronicPayrollEmployeeMonth>();
        foreach (var x in empleados)
        {
            var e = x.Employee;
            var p = x.Person;
            var corridas = porEmpleado[e.Id].OrderBy(c => c.PaidOn).ThenBy(c => c.Run.Id).ToList();
            var (inicio, fin) = Settlement(corridas.Select(c => c.Run), periodos, first, last);

            var entradas = new List<PayrollMonthLine>();
            foreach (var c in corridas)
            {
                var periodo = c.Run.PayPeriodId is { } pid ? periodos[pid] : null;
                var movimiento = c.Run.VacationMovementId is { } mid ? movimientos.GetValueOrDefault(mid) : null;
                foreach (var l in lineas[c.RunEmployee.Id].OrderBy(l => l.Line.Order))
                    entradas.Add(Line(l.Line, l.DianElement, c.RunEmployee.DaysWorked, periodo, movimiento,
                        l.Line.NoveltyId is { } nid ? novedades.GetValueOrDefault(nid) : null));
            }

            var periodicidades = corridas.Where(c => c.Run.PayPeriodId != null)
                .Select(c => periodos[c.Run.PayPeriodId!.Value])
                .Select(pp => pp.Periodicity is { } per ? (PayrollPeriodicity)per : pp.PayrollPlanId is { } plan ? planes.GetValueOrDefault(plan, PayrollPeriodicity.Monthly) : PayrollPeriodicity.Monthly)
                .Distinct().ToList();
            if (periodicidades.Count == 0 && e.PayrollPlanId is { } suPlan && planes.TryGetValue(suPlan, out var delPlan)) periodicidades.Add(delPlan);

            var tieneDefinitiva = corridas.Any(c => c.Run.Kind == PayrollRunKind.Settlement);
            var retiro = Retirement(e, retiros[e.Id].ToList(), tieneDefinitiva, inicio, fin);
            if (retiro is { } r0 && r0 > fin) fin = r0;
            var ultimaForma = corridas[^1].Payment.PaymentMethod;
            var metodo = Blank(e.DianPaymentMethodCode) ?? politicas.CodigoDianDeMedioDePago(ultimaForma.ToString());
            var transferencia = ultimaForma == PayrollPaymentMethod.Transfer;
            var (tipo, subtipo) = PilaBuilder.TipoDeCotizante(new PilaContributor
            {
                EmployeeId = e.Id, EmployeePublicId = e.PublicId, DocumentType = p.IdType, Document = p.TaxId, FirstLastName = p.LastName, FirstName = p.FirstName,
                HireDate = e.JoinDate, BasicSalary = e.Salary, Class = e.EmployeeClass, ApprenticeStage = e.ApprenticeStage,
                ContributorTypeOverride = Blank(e.PilaContributorType), ContributorSubTypeOverride = Blank(e.PilaContributorSubType),
            });
            var trabajador = new PayrollWorkerData
            {
                WorkerType = tipo, WorkerSubtype = subtipo, HighRiskPension = e.HighRiskPension,
                DocumentTypeCode = CatalogoDian.Embebido.TipoDeIdentificacionDe(p.IdType, last), DocumentNumber = p.TaxId,
                FirstSurname = p.LastName, SecondSurname = p.SecondLastName, FirstName = p.FirstName, OtherNames = p.OtherNames,
                MunicipalityDaneCode = Blank(e.WorkMunicipalityDaneCode) ?? Blank(settings?.EmployerMunicipalityDaneCode),
                WorkAddress = Blank(e.WorkAddress) ?? Blank(settings?.EmployerAddress) ?? Blank(empresa?.Address),
                IntegralSalary = e.EmployeeClass == EmployeeClass.IntegralSalary, ContractType = e.DianContractType,
                Salary = cambios[e.Id].LastOrDefault(s => DateOnly.FromDateTime(s.EffectiveDate) <= fin)?.NewSalary ?? e.Salary,
                HireDate = DateOnly.FromDateTime(e.JoinDate), RetirementDate = retiro,
                PaymentMethodCode = metodo,
                Bank = transferencia && e.DisbursementBankId is { } banco ? bancos.GetValueOrDefault(banco) : null,
                AccountType = transferencia ? e.PayrollBankAccountType switch { 1 => "Ahorros", 2 => "Corriente", _ => null } : null,
                AccountNumber = transferencia ? e.PayrollBankAccountNumber : null,
            };

            var fechas = corridas.Select(c => c.PaidOn).Distinct().Order().ToList();
            var arranque = inicio < trabajador.HireDate && trabajador.HireDate <= fin ? trabajador.HireDate : inicio;
            var traduccion = ElectronicPayrollTranslator.Translate(
                new PayrollMonthInput(trabajador, arranque, fin, periodicidades, fechas, entradas, Blank(settings?.WorkDisabilityTypeCode)));
            if (corridas.Any(c => c.Run.Kind == PayrollRunKind.Severance))
                traduccion = traduccion with
                {
                    Issues = [.. traduccion.Issues, new ElectronicPayrollIssue(ElectronicPayrollIssueSeverity.Warning, "CesantiasAlFondo",
                        "Lleva las cesantías anuales consignadas al fondo junto con sus intereses, en el mes en que se pagaron los intereses: confírmelo con la contadora.")],
                };

            salida.Add(new ElectronicPayrollEmployeeMonth(
                e.Id, e.PublicId, FullName(p), p.TaxId.Trim(), traduccion,
                corridas.Select(c => new ElectronicPayrollSourceRunDto(c.Run.PublicId, c.Run.Kind.ToString(), c.Run.Version,
                    c.Run.PayPeriodId is { } pp ? Label(periodos[pp]) : SettlementLabels.Etiqueta(c.Run), c.PaidOn,
                    c.RunEmployee.TotalEarnings, c.RunEmployee.TotalDeductions, c.RunEmployee.NetPay)).ToList(),
                fechas, traduccion.Content?.Earnings.Basic.DaysWorked ?? 0, Fingerprint(entradas, fechas),
                traduccion.Content is { } contenido ? JsonSerializer.Serialize(contenido, ContractJson) : null));
        }

        return new ElectronicPayrollMonthLoad(year, month, environment, settings,
            salida.OrderBy(s => s.EmployeeName, StringComparer.CurrentCultureIgnoreCase).ToList(), unpaid);
    }

    /// <summary>
    /// El día en que se pagó. Un archivo de dispersión guarda la fecha sola (medianoche exacta): es un día de calendario, no un instante, y
    /// convertirlo lo correría al día anterior. Lo demás es un instante UTC y se lee en hora de Colombia.
    /// </summary>
    public static DateOnly PaidOn(DateTime paidAt)
    {
        if (paidAt.TimeOfDay == TimeSpan.Zero) return DateOnly.FromDateTime(paidAt);
        var utc = paidAt.Kind == DateTimeKind.Local ? paidAt.ToUniversalTime() : DateTime.SpecifyKind(paidAt, DateTimeKind.Utc);
        return DateOnly.FromDateTime(utc + IDateTimeService.DesfaseColombia);
    }

    /// <summary>El período liquidado: el de las ordinarias pagadas y, con definitiva, su mes hasta el corte. Sin ninguna, el mes del pago.</summary>
    private static (DateOnly Start, DateOnly End) Settlement(IEnumerable<PayrollRun> runs, Dictionary<int, PayPeriod> periodos, DateOnly first, DateOnly last)
    {
        var tramos = new List<(DateOnly Desde, DateOnly Hasta)>();
        foreach (var r in runs)
        {
            if (r.PayPeriodId is { } id) tramos.Add((DateOnly.FromDateTime(periodos[id].StartDate), DateOnly.FromDateTime(periodos[id].EndDate)));
            else if (r is { Kind: PayrollRunKind.Settlement, CutoffDate: { } corte }) tramos.Add((new DateOnly(corte.Year, corte.Month, 1), corte));
        }
        return tramos.Count == 0 ? (first, last) : (tramos.Min(t => t.Desde), tramos.Max(t => t.Hasta));
    }

    private static DateOnly? Retirement(Employee e, IReadOnlyList<DateOnly> liquidados, bool tieneDefinitiva, DateOnly inicio, DateOnly fin)
    {
        DateOnly? fecha = liquidados.Count > 0 ? liquidados.Max()
            : e.TerminationDate.Year > 1900 && e.TerminationDate.Date < DateTime.MaxValue.Date ? DateOnly.FromDateTime(e.TerminationDate) : null;
        // La fecha de retiro va en el documento del mes del retiro, o en el que paga la definitiva.
        return fecha is { } f && (tieneDefinitiva || (f >= inicio && f <= fin)) ? f : null;
    }

    private static PayrollMonthLine Line(PayrollRunLine l, string? route, int dias, PayPeriod? periodo, VacationMovement? movimiento, PayrollNovelty? novedad)
    {
        DateOnly? start = null, end = null;
        var cantidad = l.Quantity;
        if (novedad is { StartDate: { } ns, EndDate: { } ne })
        {
            // La novedad puede seguir en otro período: aquí van los días que esta corrida liquidó.
            start = DateOnly.FromDateTime(periodo is not null && ns < periodo.StartDate ? periodo.StartDate : ns);
            end = DateOnly.FromDateTime(periodo is not null && ne > periodo.EndDate ? periodo.EndDate : ne);
            cantidad ??= novedad.DaysInPeriod > 0 ? novedad.DaysInPeriod : novedad.Quantity;
        }
        else if (movimiento is not null && l.ConceptCode.Equals(WellKnownConceptCodes.VacationPayout, StringComparison.OrdinalIgnoreCase))
        {
            start = movimiento.StartDate;
            end = movimiento.EndDate;
        }
        return new PayrollMonthLine(l.ConceptCode, l.ConceptName, l.Nature, route, l.Amount, cantidad, l.Factor, start, end, dias);
    }

    private async Task<List<ElectronicPayrollUnpaid>> UnpaidAsync(short year, byte month, DateOnly first, DateOnly last, IReadOnlyCollection<int>? only, CancellationToken ct)
    {
        var filas = await (
            from re in db.PayrollRunEmployees.AsNoTracking()
            join r in db.PayrollRuns.AsNoTracking() on re.PayrollRunId equals r.Id
            join e in db.Employees.AsNoTracking() on re.EmployeeId equals e.Id
            join p in db.People.AsNoTracking() on e.PersonId equals p.Id
            join pp in db.PayPeriods.AsNoTracking() on r.PayPeriodId equals (int?)pp.Id into periodos
            from pp in periodos.DefaultIfEmpty()
            where r.Status == PayrollRunStatus.Approved && re.NetPay > 0m
                  && (only == null || only.Contains(re.EmployeeId))
                  && ((pp != null && pp.ImputationYear == year && pp.ImputationMonth == month)
                      || (r.PayPeriodId == null && r.CutoffDate != null && r.CutoffDate >= first && r.CutoffDate <= last))
                  && !db.PayrollPayments.Any(pay => pay.PayrollRunEmployeeId == re.Id && !pay.IsReverted)
            select new { Run = r, Period = pp, EmployeeId = e.Id, e.PublicId, Person = p }).ToListAsync(ct);
        return filas.Select(f => new ElectronicPayrollUnpaid(f.EmployeeId, f.PublicId, FullName(f.Person),
                f.Period is not null ? Label(f.Period) : SettlementLabels.Etiqueta(f.Run)))
            .OrderBy(f => f.EmployeeName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string Label(PayPeriod p) =>
        $"Nómina {p.StartDate:yyyy-MM} {(p.Periodicity is { } per ? PeriodCalendar.Etiqueta((PayrollPeriodicity)per, p.SubPeriodNumber) : p.Description)}".Trim();

    private static string Fingerprint(IEnumerable<PayrollMonthLine> lineas, IEnumerable<DateOnly> fechas)
    {
        static string N(decimal? v) => v?.ToString("0.######", CultureInfo.InvariantCulture) ?? "-";
        var textos = lineas
            .Where(l => l.Nature is ConceptNature.Earning or ConceptNature.Deduction or ConceptNature.Informative)
            .Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.ConceptCode}|{(int)l.Nature}|{N(l.Amount)}|{N(l.Quantity)}|{N(l.Factor)}|{l.Start:yyyy-MM-dd}|{l.End:yyyy-MM-dd}"))
            .Order(StringComparer.Ordinal)
            .Concat(fechas.Select(f => f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', textos))));
    }

    internal static string FullName(Domain.Entities.Core.Person p) =>
        string.Join(' ', new[] { p.FirstName, p.OtherNames, p.LastName, p.SecondLastName }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
