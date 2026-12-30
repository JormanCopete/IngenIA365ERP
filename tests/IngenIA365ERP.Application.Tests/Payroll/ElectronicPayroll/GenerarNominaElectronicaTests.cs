using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Payroll.ElectronicPayroll;

/// <summary>Feature 010, US6: el documento mensual por empleado cuadra con lo pagado y se puede generar cuantas veces haga falta.</summary>
public class GenerarNominaElectronicaTests
{
    private static readonly DateTime FinDeMes = new(2026, 12, 30, 15, 0, 0);

    [Fact]
    public async Task Suma_todas_las_corridas_pagadas_en_el_mes_y_cuadra_con_ellas()
    {
        var p = new NominaElectronicaDePrueba();
        var prima = p.Especial(PayrollRunKind.ServiceBonus, new DateOnly(2026, 12, 20), p.Ana, new("PRIMA", ConceptNature.Earning, 1_000_000m, 180m), new("RETEFTE_PRIMA", ConceptNature.Deduction, 20_000m));
        var vacaciones = p.Especial(PayrollRunKind.Vacation, new DateOnly(2026, 12, 10), p.Ana, new Common.NominaTestData.Linea("VACACIONES_COMP", ConceptNature.Earning, 500_000m, 7m));
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        p.Pagar(prima, p.Ana, new DateTime(2026, 12, 18, 15, 0, 0));
        p.Pagar(vacaciones, p.Ana, new DateTime(2026, 12, 10, 15, 0, 0));

        var r = await p.GenerarAsync();

        r.Should().BeEquivalentTo(new { Created = 1, Refreshed = 0, Unchanged = 0, InProcess = 0, NeedAdjustment = 0, Discarded = 0 });
        r.Blocked.Should().BeEmpty();
        var d = p.Documento(p.Ana);
        var filas = new[] { p.Diciembre, prima, vacaciones }.Select(c => p.Fila(c, p.Ana)).ToList();
        d.TotalAccrued.Should().Be(filas.Sum(f => f.TotalEarnings)).And.Be(3_500_000m);
        d.TotalDeductions.Should().Be(filas.Sum(f => f.TotalDeductions)).And.Be(180_000m);
        d.TotalNet.Should().Be(filas.Sum(f => f.NetPay));
        var contenido = JsonSerializer.Deserialize<PayrollDocumentContent>(d.ContentJson!, ElectronicPayrollMonthLoader.ContractJson)!;
        contenido.Earnings.Total().Should().Be(d.TotalAccrued);
        contenido.Deductions.Total().Should().Be(d.TotalDeductions);
        contenido.PaymentDates.Should().Equal(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 30));
        contenido.Period.SettlementStart.Should().Be(new DateOnly(2026, 12, 1));
        contenido.Payment.Method.Should().Be("47");
        JsonSerializer.Deserialize<List<ElectronicPayrollSourceRunDto>>(d.SourceRunsJson, ElectronicPayrollMonthLoader.ContractJson)!
            .Select(s => s.RunPublicId).Should().BeEquivalentTo([p.Diciembre.PublicId, prima.PublicId, vacaciones.PublicId]);
        d.SourceFingerprint.Should().HaveLength(64);
        d.Status.Should().Be(ElectronicPayrollDocumentStatus.Generated);
        d.TransmitRequestedAt.Should().BeNull("transmitir es siempre una acción de la responsable (FR-029)");
        d.Number.Should().BeEmpty("el número lo pone Conecta");
    }

    [Fact]
    public async Task La_definitiva_lleva_la_fecha_de_retiro_y_termina_el_periodo_en_ella()
    {
        var p = new NominaElectronicaDePrueba();
        var corte = new DateOnly(2026, 12, 12);
        p.D.Db.EmploymentTerminations.Add(new() { EmployeeId = p.Beto.Id, TerminationDate = corte, Status = TerminationStatus.Settled, CreatedBy = "test" });
        var definitiva = p.Especial(PayrollRunKind.Settlement, corte, p.Beto,
            new("SALARIO_PENDIENTE", ConceptNature.Earning, 1_200_000m, 12m), new("CESANTIAS", ConceptNature.Earning, 900_000m, 342m),
            new("INT_CESANTIAS", ConceptNature.Earning, 100_000m, 342m), new("INDEMNIZACION", ConceptNature.Earning, 300_000m, 30m));
        p.Pagar(definitiva, p.Beto, new DateTime(2026, 12, 15, 15, 0, 0), PayrollPaymentMethod.Check);

        await p.GenerarAsync();

        var c = JsonSerializer.Deserialize<PayrollDocumentContent>(p.Documento(p.Beto).ContentJson!, ElectronicPayrollMonthLoader.ContractJson)!;
        c.Period.Should().Be(new PayrollDocumentPeriod(new DateOnly(2020, 1, 15), corte, new DateOnly(2026, 12, 1), corte));
        c.Earnings.Basic.Should().Be(new PayrollDocumentBasic(12, 1_200_000m));
        c.Earnings.Severance.Should().Be(new PayrollDocumentSeverance(900_000m, 12m, 100_000m));
        c.Earnings.Indemnity.Should().Be(300_000m);
        c.Payment.Method.Should().Be("20");
        c.Earnings.Total().Should().Be(2_500_000m);
    }

    [Theory]
    [InlineData("2026-12-31T23:30:00", false)] // instante UTC: 6:30 p. m. del 31 en Colombia
    [InlineData("2027-01-01T03:00:00", false)] // 10:00 p. m. del 31 en Colombia
    [InlineData("2027-01-01T05:00:00", true)]  // medianoche del 1 en Colombia
    [InlineData("2027-01-01T00:00:00", true)]  // fecha sola de la dispersión: es el 1
    public async Task El_mes_lo_da_la_fecha_de_pago_en_hora_de_Colombia(string pagado, bool enEnero)
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, DateTime.Parse(pagado, System.Globalization.CultureInfo.InvariantCulture));
        (await p.Loader.LoadAsync(2026, 12, null, default)).Employees.Should().HaveCount(enEnero ? 0 : 1);
        (await p.Loader.LoadAsync(2027, 1, null, default)).Employees.Should().HaveCount(enEnero ? 1 : 0);
    }

    [Fact]
    public async Task Lo_que_no_se_ha_pagado_no_genera_y_se_avisa()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        (await p.GenerarAsync()).Created.Should().Be(1);
        var mes = (await p.Consulta.Handle(new GetElectronicPayrollMonthQuery(2026, 12), default)).Value;
        mes.Rows.Should().ContainSingle().Which.State.Should().Be(ElectronicPayrollRowState.Generated);
        mes.Unpaid.Should().ContainSingle().Which.EmployeePublicId.Should().Be(p.Beto.PublicId);
    }

    [Fact]
    public async Task Un_pago_retirado_no_cuenta_y_sin_pagos_no_hay_nada_que_generar()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes).IsReverted = true;
        p.D.Db.SaveChanges();
        var r = await p.Generador.Handle(new GenerateElectronicPayrollCommand(2026, 12), default);
        r.Error.Should().Be(ElectronicPayrollErrors.NothingPaid);
    }

    [Fact]
    public async Task Un_dato_que_falta_bloquea_a_ese_empleado_y_no_a_los_demas()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        p.Pagar(p.Diciembre, p.Beto, FinDeMes);
        p.Beto.DianContractType = null;
        p.D.Db.People.Single(x => x.Id == p.Beto.PersonId).TaxId = "AB12345";
        p.D.Db.SaveChanges();

        var r = await p.GenerarAsync();

        r.Created.Should().Be(1);
        r.Blocked.Should().ContainSingle().Which.Issues.Select(i => i.Code).Should().BeEquivalentTo("DocumentoConLetras", "EmpleadoIncompleto");
        p.D.Db.ElectronicPayrollDocuments.Should().ContainSingle(d => d.EmployeeId == p.Ana.Id);
        (await p.FilaDelMesAsync(p.Beto)).State.Should().Be(ElectronicPayrollRowState.Blocked);
    }

    [Fact]
    public async Task Volver_a_generar_no_duplica_y_si_cambio_rehace_con_otra_version()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        await p.GenerarAsync();
        (await p.GenerarAsync()).Should().BeEquivalentTo(new { Created = 0, Refreshed = 0, Unchanged = 1 });
        var antes = p.Documento(p.Ana).SourceFingerprint;

        var prima = p.Especial(PayrollRunKind.ServiceBonus, new DateOnly(2026, 12, 20), p.Ana, new Common.NominaTestData.Linea("PRIMA", ConceptNature.Earning, 1_000_000m, 180m));
        p.Pagar(prima, p.Ana, new DateTime(2026, 12, 18, 15, 0, 0));
        (await p.FilaDelMesAsync(p.Ana)).State.Should().Be(ElectronicPayrollRowState.Outdated);
        (await p.GenerarAsync()).Should().BeEquivalentTo(new { Created = 0, Refreshed = 1 });

        var d = p.D.Db.ElectronicPayrollDocuments.Single();
        d.Version.Should().Be(2);
        d.SourceFingerprint.Should().NotBe(antes);
        d.TotalAccrued.Should().Be(3_000_000m);
    }

    [Fact]
    public async Task Lo_que_esta_en_la_cola_no_se_toca_y_lo_aceptado_que_cambio_pide_nota()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        await p.GenerarAsync();
        var d = p.Documento(p.Ana);
        var prima = p.Especial(PayrollRunKind.ServiceBonus, new DateOnly(2026, 12, 20), p.Ana, new Common.NominaTestData.Linea("PRIMA", ConceptNature.Earning, 1_000_000m, 180m));
        p.Pagar(prima, p.Ana, new DateTime(2026, 12, 18, 15, 0, 0));

        d.TransmitRequestedAt = NominaElectronicaDePruebaAhora;
        p.D.Db.SaveChanges();
        (await p.GenerarAsync()).InProcess.Should().Be(1);
        p.Documento(p.Ana).TotalAccrued.Should().Be(2_000_000m);

        d.Status = ElectronicPayrollDocumentStatus.Accepted;
        p.D.Db.SaveChanges();
        (await p.GenerarAsync()).NeedAdjustment.Should().Be(1);
        (await p.FilaDelMesAsync(p.Ana)).State.Should().Be(ElectronicPayrollRowState.NeedsAdjustment);
        p.D.Db.ElectronicPayrollDocuments.Should().HaveCount(1);
    }

    [Fact]
    public async Task Un_rechazado_se_conserva_y_se_genera_otro()
    {
        var p = new NominaElectronicaDePrueba();
        p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        await p.GenerarAsync();
        p.Documento(p.Ana).Status = ElectronicPayrollDocumentStatus.Rejected;
        p.D.Db.SaveChanges();
        (await p.FilaDelMesAsync(p.Ana)).State.Should().Be(ElectronicPayrollRowState.Rejected);
        (await p.GenerarAsync()).Created.Should().Be(1);
        p.D.Db.ElectronicPayrollDocuments.Select(d => d.Status).Should().BeEquivalentTo([ElectronicPayrollDocumentStatus.Rejected, ElectronicPayrollDocumentStatus.Generated]);
    }

    [Fact]
    public async Task Si_se_retira_el_pago_el_borrador_se_descarta()
    {
        var p = new NominaElectronicaDePrueba();
        var pago = p.Pagar(p.Diciembre, p.Ana, FinDeMes);
        p.Pagar(p.Diciembre, p.Beto, FinDeMes);
        await p.GenerarAsync();
        pago.IsReverted = true;
        p.D.Db.SaveChanges();
        (await p.GenerarAsync()).Should().BeEquivalentTo(new { Discarded = 1, Unchanged = 1 });
        p.D.Db.ElectronicPayrollDocuments.Where(d => !d.IsDeleted).Should().ContainSingle(d => d.EmployeeId == p.Beto.Id);
    }

    private static readonly DateTime NominaElectronicaDePruebaAhora = new(2027, 1, 4, 15, 0, 0, DateTimeKind.Utc);
}
