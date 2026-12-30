using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.Payroll;

namespace IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

/// <summary>
/// Traduce las corridas pagadas en un mes al contenido del documento soporte de nómina electrónica (feature 010, US6). Puro: sin base,
/// sin reloj y sin red.
///
/// <para>
/// Cada concepto dice su sitio en <c>DianElement</c> (la ruta del anexo DSPNE v1.0). Un devengo o una deducción con valor y sin ruta, o
/// con una ruta que el contrato no tiene, <b>bloquea</b> el documento: callarlo haría que el documento no cuadre con lo pagado. Los
/// aportes del empleador y las provisiones no van.
/// </para>
///
/// <para>
/// El ajuste de redondeo de la nómina no tiene campo en el contrato de Conecta (el XML sí: <c>Redondeo</c>). Se deja fuera del contenido
/// y se informa; si supera la tolerancia de ±2,00 del numeral 1.1.1.1 del anexo, bloquea.
/// </para>
/// </summary>
public static class ElectronicPayrollTranslator
{
    public const string Colombia = "CO";

    /// <summary>La única forma de pago de la tabla 5.3.3.1: contado.</summary>
    public const string CashPaymentForm = "1";

    /// <summary>Tolerancia de los valores monetarios (numeral 1.1.1.1 del anexo).</summary>
    public const decimal AnnexTolerance = 2m;

    public const string RoundingRoute = "Redondeo";

    /// <summary>El concepto de la semilla para la incapacidad por accidente o enfermedad laboral.</summary>
    public const string WorkDisabilityConcept = "INCAP_LABORAL";

    /// <summary>Tabla 5.5.6: enfermedad de origen común.</summary>
    private const string CommonDisability = "1";

    private static readonly HashSet<string> WorkerTypes =
        ["01", "02", "04", "12", "18", "19", "21", "22", "23", "30", "31", "47", "51", "54", "56", "58"];

    private static readonly HashSet<string> WorkerSubtypes = ["00", "01"];

    private static readonly HashSet<string> DocumentTypes = ["11", "12", "13", "21", "22", "31", "41", "42", "47", "50", "91"];

    public static PayrollMonthTranslation Translate(PayrollMonthInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var issues = new List<ElectronicPayrollIssue>();
        var worker = Worker(input.Worker, issues);
        var payment = Payment(input.Worker, issues);
        if (input.PaymentDates.Count == 0) Block(issues, "SinFechaDePago", "El mes no tiene ninguna fecha de pago.");
        var end = input.Worker.RetirementDate is { } retiro && retiro < input.SettlementEnd ? retiro : input.SettlementEnd;
        if (end < input.Worker.HireDate || end < input.SettlementStart)
            Block(issues, "PeriodoInvalido", $"El período liquidado ({input.SettlementStart:dd/MM/yyyy} a {end:dd/MM/yyyy}) no es posible con el ingreso del {input.Worker.HireDate:dd/MM/yyyy}: revise la fecha de ingreso y el retiro.");

        var acc = new Accumulator(input.WorkDisabilityTypeCode, issues);
        foreach (var line in input.Lines) acc.Add(line);
        if (Math.Abs(acc.Rounding) > AnnexTolerance)
            Block(issues, "RedondeoSinCampo", $"El ajuste de redondeo de la nómina ({Plata(acc.Rounding)}) supera la tolerancia de 2,00 de la DIAN y el servicio de emisión no tiene dónde informarlo (campo «Redondeo»): use el redondeo al peso en la nómina.");
        else if (acc.Rounding != 0m)
            Warn(issues, "RedondeoSinCampo", $"El ajuste de redondeo de la nómina ({Plata(acc.Rounding)}) no va en el documento: el total difiere del neto pagado en ese valor, dentro de la tolerancia de la DIAN.");

        var earnings = acc.Earnings();
        var deductions = acc.Deductions();
        var accrued = earnings.Total();
        var deducted = deductions.Total();
        if (deducted > accrued)
            Block(issues, "NetoNegativo", $"Las deducciones ({Plata(deducted)}) superan los devengos ({Plata(accrued)}): la DIAN no admite un total negativo.");

        // El cuadre: lo que sale es lo que se liquidó. Si algún día una ruta nueva se suma mal, no se genera.
        var sourceAccrued = input.Lines.Where(l => l.Nature == ConceptNature.Earning).Sum(l => l.Amount);
        var sourceDeducted = input.Lines.Where(l => l.Nature == ConceptNature.Deduction).Sum(l => l.Amount);
        if (!issues.Any(i => i.Severity == ElectronicPayrollIssueSeverity.Blocking) && (accrued + acc.Rounding != sourceAccrued || deducted != sourceDeducted))
            Block(issues, "NoCuadra", $"El documento no cuadra con la nómina: devengos {Plata(accrued + acc.Rounding)} contra {Plata(sourceAccrued)}, deducciones {Plata(deducted)} contra {Plata(sourceDeducted)}.");

        var blocked = issues.Any(i => i.Severity == ElectronicPayrollIssueSeverity.Blocking);
        var content = blocked || worker is null || payment is null ? null : new PayrollDocumentContent(
            new PayrollDocumentPeriod(input.Worker.HireDate, input.Worker.RetirementDate, input.SettlementStart, end),
            PeriodCode(input.Periodicities), worker, payment, input.PaymentDates.Distinct().Order().ToList(), earnings, deductions);
        return new PayrollMonthTranslation(content, accrued, deducted, acc.Rounding, issues);
    }

    /// <summary>Tabla 5.5.1: 1 semanal, 2 decenal, 4 quincenal, 5 mensual; con más de una periodicidad en el mes, 6 (otro).</summary>
    public static string PeriodCode(IReadOnlyList<PayrollPeriodicity> periodicities)
    {
        var distintas = periodicities.Distinct().ToList();
        return distintas.Count != 1 ? "6" : distintas[0] switch
        {
            PayrollPeriodicity.Weekly => "1",
            PayrollPeriodicity.TenDay => "2",
            PayrollPeriodicity.Biweekly => "4",
            PayrollPeriodicity.Monthly => "5",
            _ => "6",
        };
    }

    // ------------------------------------------------------------------------------------------------ trabajador --

    private static PayrollDocumentWorker? Worker(PayrollWorkerData w, List<ElectronicPayrollIssue> issues)
    {
        var antes = issues.Count;
        Exigir(w.FirstSurname, "primer apellido", issues);
        Exigir(w.FirstName, "primer nombre", issues);
        if (string.IsNullOrWhiteSpace(w.SecondSurname))
            Block(issues, "EmpleadoIncompleto", (w.FirstSurname?.Trim() ?? string.Empty).Contains(' ')
                ? "Falta el segundo apellido y el primero tiene más de una palabra: sepárelos en la ficha de la persona."
                : "Falta el segundo apellido, que el documento exige: complételo en la ficha de la persona.");
        if (string.IsNullOrWhiteSpace(w.DocumentTypeCode))
            Block(issues, "TipoDeDocumento", "El tipo de documento de la persona no tiene código DIAN: revíselo en su ficha.");
        else if (!DocumentTypes.Contains(w.DocumentTypeCode))
            Block(issues, "TipoDeDocumento", $"El tipo de documento {w.DocumentTypeCode} no está en la tabla 5.2.1 del anexo de nómina electrónica: la DIAN no lo admite en este documento.");
        if (string.IsNullOrWhiteSpace(w.DocumentNumber)) Exigir(null, "número de documento", issues);
        else if (!w.DocumentNumber.Trim().All(char.IsAsciiDigit))
            Block(issues, "DocumentoConLetras", "El número de documento tiene letras u otros signos y el esquema de la DIAN sólo admite números: consulte con la DIAN cómo reportar a este trabajador.");
        var tipo = w.WorkerType?.Trim();
        if (tipo is null || !WorkerTypes.Contains(tipo))
            Block(issues, "TipoDeTrabajador", $"El tipo de cotizante «{tipo}» no está en la tabla 5.5.3 (tipo de trabajador): corríjalo en la ficha del empleado.");
        var subtipo = w.WorkerSubtype?.Trim();
        if (subtipo is null || !WorkerSubtypes.Contains(subtipo))
            Block(issues, "SubtipoDeTrabajador", $"El subtipo de cotizante «{subtipo}» no está en la tabla 5.5.4 (00 no aplica, 01 pensionado activo): corríjalo en la ficha del empleado.");
        if (w.ContractType is null) Exigir(null, "tipo de contrato DIAN", issues);
        var dane = w.MunicipalityDaneCode?.Trim();
        if (dane is not { Length: 5 } || !dane.All(char.IsAsciiDigit))
            Block(issues, "LugarDeTrabajo", "Falta el municipio (código DANE de cinco dígitos) del lugar de trabajo: póngalo en la ficha del empleado o en la habilitación de nómina electrónica.");
        if (string.IsNullOrWhiteSpace(w.WorkAddress))
            Block(issues, "LugarDeTrabajo", "Falta la dirección del lugar de trabajo: póngala en la ficha del empleado o en la habilitación de nómina electrónica.");
        if (w.Salary < 0m) Block(issues, "EmpleadoIncompleto", "El salario de la ficha es negativo.");
        if (issues.Count > antes) return null;

        return new PayrollDocumentWorker(tipo!, subtipo!, w.HighRiskPension, w.DocumentTypeCode!, w.DocumentNumber!.Trim(),
            w.FirstSurname!.Trim(), w.SecondSurname!.Trim(), w.FirstName!.Trim(), string.IsNullOrWhiteSpace(w.OtherNames) ? null : w.OtherNames.Trim(),
            Colombia, dane![..2], dane, w.WorkAddress!.Trim(), w.IntegralSalary, ((int)w.ContractType!.Value).ToString(System.Globalization.CultureInfo.InvariantCulture), w.Salary);
    }

    private static PayrollDocumentPayment? Payment(PayrollWorkerData w, List<ElectronicPayrollIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(w.PaymentMethodCode))
        {
            Block(issues, "MedioDePago", "La forma de pago no tiene código DIAN: revise la política «DianMedioPagoMapa» o el medio de pago de la ficha.");
            return null;
        }
        return new PayrollDocumentPayment(CashPaymentForm, w.PaymentMethodCode.Trim(), Vacio(w.Bank), Vacio(w.AccountType), Vacio(w.AccountNumber));
    }

    private static void Exigir(string? valor, string nombre, List<ElectronicPayrollIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(valor)) Block(issues, "EmpleadoIncompleto", $"Falta el {nombre} del empleado: complételo en su ficha.");
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Block(List<ElectronicPayrollIssue> issues, string code, string message) =>
        issues.Add(new ElectronicPayrollIssue(ElectronicPayrollIssueSeverity.Blocking, code, message));

    private static void Warn(List<ElectronicPayrollIssue> issues, string code, string message) =>
        issues.Add(new ElectronicPayrollIssue(ElectronicPayrollIssueSeverity.Warning, code, message));

    private static string Plata(decimal v) => "$" + v.ToString("N2", FormatoDelProducto.Cultura);

    // ------------------------------------------------------------------------------------------------- conceptos --

    private sealed class Accumulator(string? workDisabilityType, List<ElectronicPayrollIssue> issues)
    {
        private decimal _basic, _basicDays, _transport, _bonus, _bonusDays, _severance, _interest, _health, _pension, _fsp;
        private bool _hasBonus, _hasSeverance;
        private readonly HashSet<decimal> _interestPercents = [], _healthPercents = [], _pensionPercents = [], _fspPercents = [];
        private readonly List<PayrollDocumentOvertime> _overtime = [];
        private readonly List<PayrollDocumentVacation> _vacations = [];
        private readonly List<PayrollDocumentDisability> _disabilities = [];
        private readonly List<PayrollDocumentLeave> _leaves = [];
        private readonly List<PayrollDocumentSplit> _bonuses = [], _aids = [];
        private readonly List<PayrollDocumentOtherConcept> _others = [];
        private readonly List<decimal> _commissions = [], _otherDeductions = [];
        private readonly List<PayrollDocumentLoan> _loans = [];
        private readonly Dictionary<string, decimal> _single = new(StringComparer.Ordinal);

        public decimal Rounding { get; private set; }

        public void Add(PayrollMonthLine line)
        {
            if (line.Nature is ConceptNature.EmployerContribution or ConceptNature.Provision) return;
            // Lo informativo no se pagó: si va al documento (licencia no remunerada) va con sus días y sin valor.
            if (line.Nature == ConceptNature.Informative) line = line with { Amount = 0m };
            var route = line.DianElement?.Trim().Trim('/');
            if (string.IsNullOrEmpty(route))
            {
                if (line.Nature != ConceptNature.Informative && line.Amount != 0m)
                    Block(issues, "ConceptoSinRuta", $"El concepto {line.ConceptCode} ({line.ConceptName}) tiene valor y no dice en qué elemento del documento DIAN va: complete «Elemento DIAN» en Conceptos de nómina.");
                return;
            }
            if (route == RoundingRoute)
            {
                Rounding += line.Nature == ConceptNature.Deduction ? -line.Amount : line.Amount;
                return;
            }
            if (line.Amount < 0m)
            {
                Block(issues, "ValorNegativo", $"El concepto {line.ConceptCode} ({line.ConceptName}) suma {Plata(line.Amount)}: la DIAN no admite valores negativos.");
                return;
            }
            var grupo = line.Nature == ConceptNature.Deduction ? "Deducciones/" : "Devengados/";
            if (!route.StartsWith(grupo, StringComparison.Ordinal))
            {
                Block(issues, "RutaNoAdmitida", $"El concepto {line.ConceptCode} ({line.ConceptName}) es {(line.Nature == ConceptNature.Deduction ? "una deducción" : "un devengo")} y su elemento DIAN es «{route}»: corríjalo en Conceptos de nómina.");
                return;
            }
            if (line.Nature == ConceptNature.Deduction) Deduction(line, route); else Earning(line, route);
        }

        private void Earning(PayrollMonthLine l, string route)
        {
            switch (route)
            {
                case "Devengados/Basico":
                    _basic += l.Amount;
                    _basicDays += l.Quantity ?? l.RunDaysWorked;
                    return;
                case "Devengados/Transporte/AuxilioTransporte": _transport += l.Amount; return;
                case "Devengados/HorasExtras/HEDs/HED": Overtime(l, "Hed"); return;
                case "Devengados/HorasExtras/HENs/HEN": Overtime(l, "Hen"); return;
                case "Devengados/HorasExtras/HRNs/HRN": Overtime(l, "Hrn"); return;
                case "Devengados/HorasExtras/HEDDFs/HEDDF": Overtime(l, "Heddf"); return;
                case "Devengados/HorasExtras/HRDDFs/HRDDF": Overtime(l, "Hrddf"); return;
                case "Devengados/HorasExtras/HENDFs/HENDF": Overtime(l, "Hendf"); return;
                case "Devengados/HorasExtras/HRNDFs/HRNDF": Overtime(l, "Hrndf"); return;
                case "Devengados/Comisiones/Comision": if (l.Amount != 0m) _commissions.Add(l.Amount); return;
                case "Devengados/Bonificaciones/BonificacionS": if (l.Amount != 0m) _bonuses.Add(new(Salary: l.Amount)); return;
                case "Devengados/Bonificaciones/BonificacionNS": if (l.Amount != 0m) _bonuses.Add(new(NonSalary: l.Amount)); return;
                case "Devengados/Auxilios/AuxilioS": if (l.Amount != 0m) _aids.Add(new(Salary: l.Amount)); return;
                case "Devengados/Auxilios/AuxilioNS": if (l.Amount != 0m) _aids.Add(new(NonSalary: l.Amount)); return;
                case "Devengados/OtrosConceptos/ConceptoS": if (l.Amount != 0m) _others.Add(new(l.ConceptName, Salary: l.Amount)); return;
                case "Devengados/OtrosConceptos/ConceptoNS": if (l.Amount != 0m) _others.Add(new(l.ConceptName, NonSalary: l.Amount)); return;
                case "Devengados/Incapacidades/Incapacidad": Disability(l); return;
                case "Devengados/Licencias/LicenciaMP": Leave(l, "MaternityOrPaternity"); return;
                case "Devengados/Licencias/LicenciaR": Leave(l, "Paid"); return;
                case "Devengados/Licencias/LicenciaNR": Leave(l, "Unpaid"); return;
                case "Devengados/Vacaciones/VacacionesComunes":
                    if (!Vacia(l)) _vacations.Add(new(WholeDays(l), l.Amount, l.Start, l.End));
                    return;
                case "Devengados/Vacaciones/VacacionesCompensadas":
                    if (!Vacia(l)) _vacations.Add(new(WholeDays(l), l.Amount, Compensated: true));
                    return;
                case "Devengados/Primas/Prima":
                    if (Vacia(l)) return;
                    _hasBonus = true;
                    _bonus += l.Amount;
                    _bonusDays += l.Quantity ?? 0m;
                    return;
                case "Devengados/Cesantias": _hasSeverance |= l.Amount != 0m; _severance += l.Amount; return;
                case "Devengados/Cesantias/@PagoIntereses":
                    if (l.Amount == 0m) return;
                    _hasSeverance = true;
                    _interest += l.Amount;
                    Percent(l, _interestPercents);
                    return;
                case "Devengados/BonifRetiro":
                case "Devengados/Indemnizacion": Single(l, route); return;
                default: NotSupported(l, route); return;
            }
        }

        private void Deduction(PayrollMonthLine l, string route)
        {
            switch (route)
            {
                case "Deducciones/Salud": _health += l.Amount; if (l.Amount != 0m) Percent(l, _healthPercents); return;
                case "Deducciones/FondoPension": _pension += l.Amount; if (l.Amount != 0m) Percent(l, _pensionPercents); return;
                case "Deducciones/FondoSP": _fsp += l.Amount; if (l is { Amount: not 0m, Factor: { } f }) _fspPercents.Add(f * 100m); return;
                case "Deducciones/Libranzas/Libranza": if (l.Amount != 0m) _loans.Add(new(l.ConceptName, l.Amount)); return;
                case "Deducciones/OtrasDeducciones/OtraDeduccion": if (l.Amount != 0m) _otherDeductions.Add(l.Amount); return;
                case "Deducciones/PensionVoluntaria":
                case "Deducciones/RetencionFuente":
                case "Deducciones/AFC":
                case "Deducciones/Cooperativa":
                case "Deducciones/EmbargoFiscal":
                case "Deducciones/PlanComplementarios":
                case "Deducciones/Educacion":
                case "Deducciones/Reintegro":
                case "Deducciones/Deuda": Single(l, route); return;
                default: NotSupported(l, route); return;
            }
        }

        public PayrollDocumentEarnings Earnings() => new(new PayrollDocumentBasic(Whole(_basicDays, "Salario básico", exact: true), _basic))
        {
            Transport = _transport == 0m ? [] : [new(Allowance: _transport)],
            Overtime = _overtime,
            Vacations = _vacations,
            Bonus = _hasBonus ? new(Whole(_bonusDays, "Prima de servicios", exact: false), _bonus) : null,
            Severance = _hasSeverance ? new(_severance, OnePercent(_interestPercents, "los intereses a las cesantías"), _interest) : null,
            Disabilities = _disabilities,
            Leaves = _leaves,
            Bonuses = _bonuses,
            Aids = _aids,
            OtherConcepts = _others,
            Commissions = _commissions,
            RetirementBonus = Of("Devengados/BonifRetiro"),
            Indemnity = Of("Devengados/Indemnizacion"),
        };

        public PayrollDocumentDeductions Deductions() => new(
            new PayrollDocumentContribution(OnePercent(_healthPercents, "la salud del empleado"), _health),
            new PayrollDocumentContribution(OnePercent(_pensionPercents, "la pensión del empleado"), _pension))
        {
            // El porcentaje es opcional en el esquema: con dos distintos en el mes (cambió de rango) se omite en vez de escoger uno.
            SolidarityFund = _fsp == 0m ? null : new(_fspPercents.Count == 1 ? _fspPercents.Single() : null, _fsp),
            Loans = _loans,
            Others = _otherDeductions,
            VoluntaryPension = Of("Deducciones/PensionVoluntaria"),
            WithholdingTax = Of("Deducciones/RetencionFuente"),
            Afc = Of("Deducciones/AFC"),
            Cooperative = Of("Deducciones/Cooperativa"),
            TaxGarnishment = Of("Deducciones/EmbargoFiscal"),
            SupplementaryPlans = Of("Deducciones/PlanComplementarios"),
            Education = Of("Deducciones/Educacion"),
            Refund = Of("Deducciones/Reintegro"),
            Debt = Of("Deducciones/Deuda"),
        };

        private void Overtime(PayrollMonthLine l, string kind)
        {
            if (Vacia(l)) return;
            if (l.Quantity is not { } horas || horas <= 0m)
            {
                Block(issues, "SinCantidad", $"El concepto {l.ConceptCode} ({l.ConceptName}) tiene valor y no dice cuántas horas son.");
                return;
            }
            _overtime.Add(new(kind, horas, l.Amount));
        }

        private void Disability(PayrollMonthLine l)
        {
            if (Vacia(l)) return;
            string? tipo = null;
            if (l.ConceptCode.Equals(Calculation.WellKnownConceptCodes.GeneralSickLeave, StringComparison.OrdinalIgnoreCase)) tipo = CommonDisability;
            else if (l.ConceptCode.Equals(WorkDisabilityConcept, StringComparison.OrdinalIgnoreCase)) tipo = workDisabilityType;
            else
            {
                Block(issues, "TipoDeIncapacidad", $"El concepto {l.ConceptCode} ({l.ConceptName}) es una incapacidad creada por la cooperativa y no se sabe a qué tipo de la tabla 5.5.6 corresponde: use los conceptos {Calculation.WellKnownConceptCodes.GeneralSickLeave} o {WorkDisabilityConcept}.");
                return;
            }
            if (tipo is null)
            {
                Block(issues, "TipoDeIncapacidad", $"El concepto {l.ConceptCode} ({l.ConceptName}) es una incapacidad de origen laboral y la nómina no distingue la enfermedad profesional (2) del accidente laboral (3): escoja el código en la habilitación de nómina electrónica.");
                return;
            }
            _disabilities.Add(new(WholeDays(l), tipo, l.Amount, l.Start, l.End));
        }

        private void Leave(PayrollMonthLine l, string kind)
        {
            if (!Vacia(l)) _leaves.Add(new(kind, WholeDays(l), l.Amount, l.Start, l.End));
        }

        private void Single(PayrollMonthLine l, string route)
        {
            if (l.Amount != 0m) _single[route] = _single.GetValueOrDefault(route) + l.Amount;
        }

        private decimal? Of(string route) => _single.TryGetValue(route, out var v) ? v : null;

        private static bool Vacia(PayrollMonthLine l) => l.Amount == 0m && l.Quantity is null or 0m;

        private void Percent(PayrollMonthLine l, HashSet<decimal> percents)
        {
            if (l.Factor is { } factor) percents.Add(factor * 100m);
            else Block(issues, "SinPorcentaje", $"El concepto {l.ConceptCode} ({l.ConceptName}) no guardó el porcentaje con que se liquidó y el documento lo exige.");
        }

        private decimal OnePercent(HashSet<decimal> percents, string que)
        {
            if (percents.Count > 1)
                Block(issues, "PorcentajesDistintos", $"En el mes hay más de un porcentaje para {que} ({string.Join(" y ", percents.Order().Select(p => p.ToString("0.##", FormatoDelProducto.Cultura)))}) y el documento sólo admite uno.");
            return percents.Count == 0 ? 0m : percents.First();
        }

        private int WholeDays(PayrollMonthLine l)
        {
            if (l.Quantity is { } dias) return Whole(dias, l.ConceptName, exact: false);
            Block(issues, "SinCantidad", $"El concepto {l.ConceptCode} ({l.ConceptName}) tiene valor y no dice cuántos días son.");
            return 0;
        }

        /// <summary>
        /// El esquema pide los días en enteros (<c>xsd:integer</c>). Los del salario tienen que serlo; los de prestaciones salen de una
        /// proporción (17,33 días de vacaciones) y se redondean con la regla del anexo, numeral 1.1.1 (al par más cercano), con aviso.
        /// </summary>
        private int Whole(decimal dias, string que, bool exact)
        {
            var entero = Math.Round(dias, 0, MidpointRounding.ToEven);
            if (entero == dias) return (int)entero;
            if (exact) Block(issues, "DiasFraccionarios", $"{que}: {dias.ToString("0.##", FormatoDelProducto.Cultura)} días; el documento sólo admite días enteros.");
            else Warn(issues, "DiasRedondeados", $"{que}: {dias.ToString("0.##", FormatoDelProducto.Cultura)} días se informan como {entero:0} (el documento sólo admite enteros); el valor no cambia.");
            return (int)entero;
        }

        private void NotSupported(PayrollMonthLine l, string route)
        {
            if (l.Amount != 0m)
                Block(issues, "RutaNoAdmitida", $"El concepto {l.ConceptCode} ({l.ConceptName}) va en «{route}», que la nómina electrónica del ERP no conoce: escoja otro elemento DIAN en Conceptos de nómina.");
        }
    }
}
