using IngenIA365ERP.Application.Attachments.UploadAttachment;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Application.Tests.Payroll.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Entities.Payroll.Transactions;
using IngenIA365ERP.Domain.Enums.Dian;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.Policies;
using MediatR;
using NSubstitute;
using static IngenIA365ERP.Application.Tests.Payroll.Common.NominaTestData;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>El escenario de la nómina electrónica: Ana y Beto con diciembre de 2026 aprobado y sin pagar; cada prueba paga lo que necesita.</summary>
public sealed class NominaElectronicaDePrueba
{
    public NominaTestData D { get; } = new();
    public Employee Ana { get; }
    public Employee Beto { get; }
    public PayrollRun Diciembre { get; }
    public ISender Sender { get; } = Substitute.For<ISender>();
    public List<UploadAttachmentCommand> Subidas { get; } = [];

    public NominaElectronicaDePrueba()
    {
        D.HoyEs(new DateTime(2027, 1, 4, 15, 0, 0));
        D.Db.Companies.Add(new Company { Name = "Cooperativa de prueba", TaxId = "900123456", TaxIdCheckDigit = "7", Address = "Carrera 1 2-3", CreatedBy = "test" });
        D.Politica(CompanyPolicyKeys.DianMedioPagoMapa, """{"Transfer":"47","Check":"20","Cash":"10"}""", new DateOnly(2026, 1, 1));
        Ana = Completo("Ana", 2_000_000m);
        Beto = Completo("Beto", 3_000_000m);
        Diciembre = Ordinaria(12, Ana, 2_000_000m);
        Ordinaria(12, Beto, 3_000_000m);
        Sender.Send(Arg.Any<UploadAttachmentCommand>(), Arg.Any<CancellationToken>())
            .Returns(ci => { Subidas.Add(ci.Arg<UploadAttachmentCommand>()); return Result.Success(Guid.NewGuid()); });
    }

    private Employee Completo(string nombre, decimal salario)
    {
        var e = D.Empleado(nombre, salario, new DateTime(2020, 1, 15));
        D.Db.People.Single(x => x.Id == e.PersonId).SecondLastName = "Segundo";
        e.WorkMunicipalityDaneCode = "76001";
        e.DianContractType = DianContractType.Indefinite;
        D.Db.SaveChanges();
        return e;
    }

    public PayrollRun Ordinaria(int mes, Employee e, decimal salario)
    {
        var run = D.CorridaAprobada(2026, mes, e,
            new("SALARIO", ConceptNature.Earning, salario, 30m), new("SALUD_EMP", ConceptNature.Deduction, salario / 25m), new("PENSION_EMP", ConceptNature.Deduction, salario / 25m),
            new("PENSION_EMPLEADOR", ConceptNature.EmployerContribution, salario / 10m), new("PROV_PRIMA", ConceptNature.Provision, salario / 12m));
        ConPorcentaje(Fila(run, e));
        return run;
    }

    /// <summary>La semilla de pruebas no guarda el factor; el motor sí.</summary>
    private void ConPorcentaje(PayrollRunEmployee fila)
    {
        foreach (var l in fila.Lines.Where(l => l.ConceptCode is "SALUD_EMP" or "PENSION_EMP")) l.Factor = 0.04m;
        D.Db.SaveChanges();
    }

    public PayrollRunEmployee Fila(PayrollRun run, Employee e) => D.Db.PayrollRunEmployees.Single(x => x.PayrollRunId == run.Id && x.EmployeeId == e.Id);

    /// <summary>Una corrida especial aprobada de un solo empleado.</summary>
    public PayrollRun Especial(PayrollRunKind kind, DateOnly corte, Employee e, params Linea[] lineas)
    {
        var defs = D.Db.PayrollConceptDefinitions.ToDictionary(c => c.Code);
        var run = new PayrollRun
        {
            Kind = kind, CutoffDate = corte, Year = (short)corte.Year, Semester = 2, Version = 1, Status = PayrollRunStatus.Approved,
            CalculatedAt = NominaTestData.Ahora, CalculatedBy = "ana@demo", InputsHash = new string('c', 64), CreatedBy = "test",
        };
        var fila = new PayrollRunEmployee { EmployeeId = e.Id, PayrollPlanId = D.Plan.Id, CreatedBy = "test" };
        var orden = 0;
        foreach (var l in lineas)
            fila.Lines.Add(new PayrollRunLine
            {
                ConceptDefinitionId = defs[l.Code].Id, ConceptCode = l.Code, ConceptName = defs[l.Code].Name, Nature = l.Nature, Amount = l.Amount, Quantity = l.Quantity,
                Factor = l.Code == "INT_CESANTIAS" ? 0.12m : null, Order = ++orden, ExplanationJson = "{}", CreatedBy = "test",
            });
        fila.TotalEarnings = lineas.Where(l => l.Nature == ConceptNature.Earning).Sum(l => l.Amount);
        fila.TotalDeductions = lineas.Where(l => l.Nature == ConceptNature.Deduction).Sum(l => l.Amount);
        fila.NetPay = fila.TotalEarnings - fila.TotalDeductions;
        run.Employees.Add(fila);
        D.Db.PayrollRuns.Add(run);
        D.Db.SaveChanges();
        return run;
    }

    public PayrollPayment Pagar(PayrollRun run, Employee e, DateTime cuando, PayrollPaymentMethod como = PayrollPaymentMethod.Transfer)
    {
        var p = new PayrollPayment { PayrollRunEmployeeId = Fila(run, e).Id, PaidAt = DateTime.SpecifyKind(cuando, DateTimeKind.Utc), PaymentMethod = como, PaidBy = "test", CreatedBy = "test" };
        D.Db.PayrollPayments.Add(p);
        D.Db.SaveChanges();
        return p;
    }

    public ElectronicPayrollSettings Habilitar(bool encendida = true)
    {
        var s = new ElectronicPayrollSettings
        {
            Environment = DianEnvironment.Testing, ConectaTenantId = Guid.Parse("11111111-2222-3333-4444-555555555555"), ServiceEndpointKey = "QA",
            PayrollPrefix = "NOM", AdjustmentPrefix = "NAJ", IsEnabled = encendida, CreatedBy = "test",
        };
        D.Db.ElectronicPayrollSettings.Add(s);
        D.Db.SaveChanges();
        return s;
    }

    public ElectronicPayrollMonthLoader Loader => new(D.Db, D.Policies);
    public GenerateElectronicPayrollCommandHandler Generador => new(D.Db, Loader, D.Clock, D.User, D.AuditEmitter);
    public GetElectronicPayrollMonthQueryHandler Consulta => new(D.Db, Loader, D.Policies, D.Clock);

    public async Task<ElectronicPayrollGeneratedDto> GenerarAsync(byte mes = 12) =>
        (await Generador.Handle(new GenerateElectronicPayrollCommand(2026, mes), CancellationToken.None)).Value;

    public async Task<ElectronicPayrollRowDto> FilaDelMesAsync(Employee e) =>
        (await Consulta.Handle(new GetElectronicPayrollMonthQuery(2026, 12), CancellationToken.None)).Value.Rows.Single(r => r.EmployeePublicId == e.PublicId);

    public ElectronicPayrollDocument Documento(Employee e) => D.Db.ElectronicPayrollDocuments.Where(d => d.EmployeeId == e.Id).OrderByDescending(d => d.Id).First();
}
