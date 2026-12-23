using FluentAssertions;
using IngenIA365ERP.Domain.Enums.Payroll;
using IngenIA365ERP.Domain.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Domain.Tests.Payroll.ElectronicPayroll;

/// <summary>Feature 010, US6: del mes liquidado al contenido del documento soporte de nómina electrónica.</summary>
public class ElectronicPayrollTranslatorTests
{
    private static readonly PayrollWorkerData Trabajador = new()
    {
        WorkerType = "01", WorkerSubtype = "00", DocumentTypeCode = "13", DocumentNumber = "1000000001",
        FirstSurname = "Prueba", SecondSurname = "Segundo", FirstName = "Ana", MunicipalityDaneCode = "76001", WorkAddress = "Calle 1 2-3",
        ContractType = DianContractType.Indefinite, Salary = 2_000_000m, HireDate = new DateOnly(2020, 1, 15), PaymentMethodCode = "47",
        Bank = "Banco de prueba", AccountType = "Ahorros", AccountNumber = "123",
    };

    private static PayrollMonthLine Devengo(string codigo, string? ruta, decimal valor, decimal? cantidad = null, decimal? factor = null) =>
        new(codigo, codigo, ConceptNature.Earning, ruta, valor, cantidad, factor);

    private static PayrollMonthLine Deduccion(string codigo, string? ruta, decimal valor, decimal? factor = null) =>
        new(codigo, codigo, ConceptNature.Deduction, ruta, valor, null, factor);

    private static readonly PayrollMonthLine Salario = Devengo("SALARIO", "Devengados/Basico", 2_000_000m, 30m);
    private static readonly PayrollMonthLine Salud = Deduccion("SALUD_EMP", "Deducciones/Salud", 80_000m, 0.04m);
    private static readonly PayrollMonthLine Pension = Deduccion("PENSION_EMP", "Deducciones/FondoPension", 80_000m, 0.04m);

    private static PayrollMonthInput Mes(params PayrollMonthLine[] lineas) =>
        new(Trabajador, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), [PayrollPeriodicity.Monthly], [new DateOnly(2026, 12, 30)], lineas);

    private static IEnumerable<string> Bloqueos(PayrollMonthTranslation t) =>
        t.Issues.Where(i => i.Severity == ElectronicPayrollIssueSeverity.Blocking).Select(i => i.Code);

    [Fact]
    public void Un_mes_corriente_cuadra_y_lleva_los_codigos_del_anexo()
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Devengo("AUX", "Devengados/Transporte/AuxilioTransporte", 200_000m), Salud, Pension,
            new PayrollMonthLine("ARL", "ARL", ConceptNature.EmployerContribution, null, 10_440m),
            new PayrollMonthLine("PROV_PRIMA", "Provisión", ConceptNature.Provision, null, 183_333m)));

        t.Issues.Should().BeEmpty();
        t.TotalAccrued.Should().Be(2_200_000m);
        t.TotalDeductions.Should().Be(160_000m);
        t.TotalNet.Should().Be(2_040_000m);
        var c = t.Content!;
        c.PayrollPeriodCode.Should().Be("5");
        c.Payment.Should().Be(new PayrollDocumentPayment("1", "47", "Banco de prueba", "Ahorros", "123"));
        c.Worker.ContractType.Should().Be("2");
        c.Worker.WorkplaceDepartmentCode.Should().Be("76");
        c.Worker.WorkplaceMunicipalityCode.Should().Be("76001");
        c.Earnings.Basic.Should().Be(new PayrollDocumentBasic(30, 2_000_000m));
        c.Deductions.Health.Should().Be(new PayrollDocumentContribution(4m, 80_000m));
    }

    /// <summary>Todas las rutas que la semilla de conceptos usa, a la vez: ninguna se pierde y el total es la suma.</summary>
    [Fact]
    public void Ninguna_ruta_de_la_semilla_se_pierde()
    {
        PayrollMonthLine[] lineas =
        [
            Salario, Salud, Pension,
            Devengo("AUX", "Devengados/Transporte/AuxilioTransporte", 1m),
            Devengo("HED", "Devengados/HorasExtras/HEDs/HED", 2m, 1.5m), Devengo("HEN", "Devengados/HorasExtras/HENs/HEN", 3m, 1m),
            Devengo("HEDDF", "Devengados/HorasExtras/HEDDFs/HEDDF", 4m, 1m), Devengo("HENDF", "Devengados/HorasExtras/HENDFs/HENDF", 5m, 1m),
            Devengo("HRN", "Devengados/HorasExtras/HRNs/HRN", 6m, 1m), Devengo("HRDDF", "Devengados/HorasExtras/HRDDFs/HRDDF", 7m, 1m),
            Devengo("COM", "Devengados/Comisiones/Comision", 8m), Devengo("BS", "Devengados/Bonificaciones/BonificacionS", 9m),
            Devengo("BNS", "Devengados/Bonificaciones/BonificacionNS", 10m), Devengo("ANS", "Devengados/Auxilios/AuxilioNS", 11m),
            Devengo("CS", "Devengados/OtrosConceptos/ConceptoS", 12m), Devengo("CNS", "Devengados/OtrosConceptos/ConceptoNS", 13m),
            Devengo("INCAP_GENERAL", "Devengados/Incapacidades/Incapacidad", 14m, 2m), Devengo("LMP", "Devengados/Licencias/LicenciaMP", 15m, 3m),
            Devengo("LR", "Devengados/Licencias/LicenciaR", 16m, 1m), Devengo("VAC", "Devengados/Vacaciones/VacacionesComunes", 17m, 5m),
            Devengo("VCO", "Devengados/Vacaciones/VacacionesCompensadas", 18m, 5m), Devengo("PRIMA", "Devengados/Primas/Prima", 19m, 180m),
            Devengo("CES", "Devengados/Cesantias", 20m, 360m), Devengo("INT", "Devengados/Cesantias/@PagoIntereses", 21m, 360m, 0.12m),
            Devengo("IND", "Devengados/Indemnizacion", 22m),
            Deduccion("FSP", "Deducciones/FondoSP", 1m, 0.01m), Deduccion("RET", "Deducciones/RetencionFuente", 2m),
            Deduccion("LIB", "Deducciones/Libranzas/Libranza", 3m), Deduccion("COOP", "Deducciones/Cooperativa", 4m),
            Deduccion("OTRA", "Deducciones/OtrasDeducciones/OtraDeduccion", 5m),
        ];

        var t = ElectronicPayrollTranslator.Translate(Mes(lineas));

        t.Issues.Should().BeEmpty();
        t.TotalAccrued.Should().Be(lineas.Where(l => l.Nature == ConceptNature.Earning).Sum(l => l.Amount)).And.Be(2_000_253m);
        t.TotalDeductions.Should().Be(160_015m);
        t.Content!.Earnings.Total().Should().Be(t.TotalAccrued);
        t.Content.Deductions.Total().Should().Be(t.TotalDeductions);
        t.Content.Earnings.Severance.Should().Be(new PayrollDocumentSeverance(20m, 12m, 21m));
        t.Content.Earnings.Overtime[0].Should().Be(new PayrollDocumentOvertime("Hed", 1.5m, 2m));
        t.Content.Deductions.SolidarityFund.Should().Be(new PayrollDocumentSolidarityFund(1m, 1m));
    }

    [Fact]
    public void La_prima_y_las_cesantias_de_varias_corridas_se_suman_en_un_solo_nodo()
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension,
            Devengo("PRIMA", "Devengados/Primas/Prima", 100m, 100m), Devengo("PRIMA", "Devengados/Primas/Prima", 50m, 80m)));
        t.Content!.Earnings.Bonus.Should().Be(new PayrollDocumentBonus(180, 150m));
    }

    [Fact]
    public void Un_concepto_con_valor_y_sin_ruta_bloquea_y_se_nombra()
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension, Devengo("EXTRANIO", null, 1_000m)));
        t.Content.Should().BeNull();
        Bloqueos(t).Should().Equal("ConceptoSinRuta");
        t.Issues[0].Message.Should().Contain("EXTRANIO");
    }

    [Fact]
    public void Una_ruta_que_no_existe_o_de_otra_naturaleza_bloquea()
    {
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Salario, Devengo("X", "Devengados/Inventado", 1m)))).Should().Equal("RutaNoAdmitida");
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Salario, Devengo("X", "Deducciones/Salud", 1m)))).Should().Equal("RutaNoAdmitida");
    }

    [Fact]
    public void Los_datos_del_trabajador_que_faltan_se_dicen_todos_de_una_vez()
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario) with
        {
            Worker = new PayrollWorkerData { WorkerType = "20", WorkerSubtype = "00", DocumentTypeCode = "48", DocumentNumber = "AB123", FirstSurname = "Prueba Segundo", FirstName = "Ana", HireDate = new DateOnly(2020, 1, 1) },
        });
        Bloqueos(t).Should().Equal("EmpleadoIncompleto", "TipoDeDocumento", "DocumentoConLetras", "TipoDeTrabajador", "EmpleadoIncompleto", "LugarDeTrabajo", "LugarDeTrabajo", "MedioDePago");
        t.Issues[0].Message.Should().Contain("más de una palabra");
    }

    [Fact]
    public void El_redondeo_pequeno_avisa_y_el_grande_bloquea()
    {
        var chico = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension, Devengo("AJUSTE", "Redondeo", -0.75m)));
        chico.Content.Should().NotBeNull();
        chico.RoundingDifference.Should().Be(-0.75m);
        chico.TotalAccrued.Should().Be(2_000_000m);
        chico.Issues.Should().ContainSingle(i => i.Code == "RedondeoSinCampo" && i.Severity == ElectronicPayrollIssueSeverity.Warning);

        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension, Devengo("AJUSTE", "Redondeo", 40m)))).Should().Equal("RedondeoSinCampo");
    }

    [Fact]
    public void Las_deducciones_no_pueden_superar_los_devengos()
    {
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Devengo("AUX", "Devengados/Auxilios/AuxilioNS", 10m), Deduccion("OTRA", "Deducciones/OtrasDeducciones/OtraDeduccion", 11m))))
            .Should().Equal("NetoNegativo");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("3", true)]
    public void La_incapacidad_laboral_exige_que_la_cooperativa_diga_el_tipo(string? tipo, bool genera)
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension, Devengo("INCAP_LABORAL", "Devengados/Incapacidades/Incapacidad", 14m, 2m)) with { WorkDisabilityTypeCode = tipo });
        (t.Content is not null).Should().Be(genera);
        if (genera) t.Content!.Earnings.Disabilities.Single().Type.Should().Be(tipo);
        else Bloqueos(t).Should().Equal("TipoDeIncapacidad");
    }

    [Fact]
    public void La_licencia_no_remunerada_va_con_dias_y_sin_valor()
    {
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension,
            new PayrollMonthLine("LNR", "Licencia", ConceptNature.Informative, "Devengados/Licencias/LicenciaNR", 500m, 3m)));
        t.Content!.Earnings.Leaves.Should().Equal(new PayrollDocumentLeave("Unpaid", 3, 0m));
        t.TotalAccrued.Should().Be(2_000_000m);
    }

    [Fact]
    public void Los_dias_de_salario_fraccionarios_bloquean_y_los_de_vacaciones_se_redondean_con_aviso()
    {
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Devengo("SALARIO", "Devengados/Basico", 100m, 14.5m)))).Should().Equal("DiasFraccionarios");
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension, Devengo("VCO", "Devengados/Vacaciones/VacacionesCompensadas", 18m, 17.33m)));
        t.Content!.Earnings.Vacations.Single().Days.Should().Be(17);
        t.Issues.Should().ContainSingle(i => i.Code == "DiasRedondeados");
    }

    [Fact]
    public void Sin_porcentaje_o_con_dos_porcentajes_de_salud_no_se_inventa_uno()
    {
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Salario, Deduccion("SALUD", "Deducciones/Salud", 1m)))).Should().Equal("SinPorcentaje");
        Bloqueos(ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Deduccion("SALUD", "Deducciones/Salud", 1m, 0.12m)))).Should().Equal("PorcentajesDistintos");
    }

    [Fact]
    public void El_retiro_dentro_del_mes_corta_el_periodo()
    {
        var retiro = new DateOnly(2026, 12, 10);
        var t = ElectronicPayrollTranslator.Translate(Mes(Salario, Salud, Pension) with { Worker = Trabajador with { RetirementDate = retiro } });
        t.Content!.Period.SettlementEnd.Should().Be(retiro);
        t.Content.Period.RetirementDate.Should().Be(retiro);
    }

    [Fact]
    public void El_codigo_del_periodo_sale_de_la_tabla_551()
    {
        ElectronicPayrollTranslator.PeriodCode([PayrollPeriodicity.Weekly, PayrollPeriodicity.Weekly]).Should().Be("1");
        ElectronicPayrollTranslator.PeriodCode([PayrollPeriodicity.TenDay]).Should().Be("2");
        ElectronicPayrollTranslator.PeriodCode([PayrollPeriodicity.Biweekly]).Should().Be("4");
        ElectronicPayrollTranslator.PeriodCode([PayrollPeriodicity.Biweekly, PayrollPeriodicity.Monthly]).Should().Be("6");
    }
}
