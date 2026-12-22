using FluentAssertions;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Tests.Accounting.ServiceInvoices;

/// <summary>
/// Feature 039, D1: el asiento de la factura de servicios cuadra al centavo. Las dos facturas tipo (telefonía con diez líneas, IVA, consumo y redondeo;
/// software sin impuestos) con valores inventados y calculados a mano, y las reglas de cabecera, retenciones, notas y tolerancia.
/// </summary>
public class AsientoDeFacturaDeServiciosTests
{
    private const int Telefonia = 10, Software = 11, PorPagar = 20, Redondeo = 30, Iva = 40, ReteFuente = 50, Anticipos = 60, Descuentos = 70;

    private static readonly decimal[] Bases = [2.00m, 78.95m, 1_221.05m, 49_031.58m, 1_678.95m, 1_594.74m, 505.26m, 42.11m, 1_257.89m, 284.21m];
    private static readonly decimal[] Ivas = [0m, 15m, 232m, 9_316m, 319m, 303m, 96m, 8m, 239m, 54m];

    private static FacturaParaAsiento DeTelefonia(ServiceTaxTreatment iva, bool agrupar = false)
    {
        var consumo = AsientoDeFacturaDeServicios.AjustarAlTotal([48.84m, 1.68m], 50.53m, 1m);
        return new FacturaParaAsiento
        {
            Lineas = Bases.Select((b, i) => new LineaDeServicio(i + 1, i == 0 ? "Ajuste" : $"Servicio {i}", b, Telefonia, 7)).ToList(),
            Impuestos =
            [
                .. Ivas.Select((v, i) => (v, i)).Where(x => x.v != 0m).Select(x => new ImpuestoDeServicio(x.i + 1, "IVA 19 %", Bases[x.i], x.v, iva, null)),
                new ImpuestoDeServicio(3, "Impuesto al consumo 4 %", Bases[2], consumo[0], ServiceTaxTreatment.AddedToExpense, null),
                new ImpuestoDeServicio(8, "Impuesto al consumo 4 %", Bases[7], consumo[1], ServiceTaxTreatment.AddedToExpense, null),
            ],
            Total = 66_330.00m, Tolerancia = 1m, Agrupar = agrupar, CuentaPorPagarId = PorPagar, CuentaDeRedondeoId = Redondeo, CuentaDeIvaDescontableId = Iva,
        };
    }

    [Fact]
    public void La_factura_de_telefonia_con_el_iva_en_el_gasto_cuadra_y_lleva_la_diferencia_a_redondeo()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(DeTelefonia(ServiceTaxTreatment.AddedToExpense));

        a.Faltas.Should().BeEmpty();
        // Las diez líneas suman 55.696,74; con IVA 10.582,00 y consumo 50,53 dan 66.329,27 contra 66.330,00 de la factura.
        (a.Subtotal, a.TotalDeImpuestos, a.Total, a.Redondeo, a.PorPagar).Should().Be((55_696.74m, 10_632.53m, 66_330.00m, 0.73m, 66_330.00m));
        a.Cuadra.Should().BeTrue();
        a.Debitos.Should().Be(66_330.00m);
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.CuentaPorPagar).Credito.Should().Be(66_330.00m);
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Redondeo).Debito.Should().Be(0.73m);
        a.Lineas.Count(l => l.Papel == PapelEnElAsiento.Gasto).Should().Be(10);
        a.Lineas.Single(l => l.Detalle == "Servicio 2").Debito.Should().Be(1_501.90m, "1.221,05 + IVA 232 + consumo 48,85");
    }

    [Fact]
    public void Con_el_iva_descontable_va_una_sola_linea_a_su_cuenta_con_la_base_sumada_y_se_pueden_agrupar_los_gastos()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(DeTelefonia(ServiceTaxTreatment.Deductible, agrupar: true));

        a.Faltas.Should().BeEmpty();
        a.Cuadra.Should().BeTrue();
        a.Lineas.Should().HaveCount(4, "un gasto agrupado, el IVA, el redondeo y la cuenta por pagar");
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.ImpuestoDescontable).Should().Match<LineaDelAsiento>(l => l.CuentaId == Iva && l.Debito == 10_582.00m && l.Base == 55_694.74m);
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Gasto).Should().Match<LineaDelAsiento>(l => l.Debito == 55_747.27m && l.CentroId == 7 && l.Detalle == "Ajuste y 9 más");
    }

    [Fact]
    public void La_factura_de_software_sin_impuestos_son_dos_lineas()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = [new LineaDeServicio(1, "Licencia mensual", 1_933_750m, Software, null)], Total = 1_933_750m, Tolerancia = 1m, CuentaPorPagarId = PorPagar,
        });
        a.Faltas.Should().BeEmpty("sin diferencia no hace falta la cuenta de redondeo");
        a.Lineas.Should().HaveCount(2);
        (a.Debitos, a.Creditos, a.PorPagar).Should().Be((1_933_750m, 1_933_750m, 1_933_750m));
    }

    [Fact]
    public void El_descuento_el_anticipo_y_la_retencion_no_se_pierden()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = [new LineaDeServicio(1, "Honorarios", 1_000_000m, Software, 3), new LineaDeServicio(2, "Papelería", 50_000m, Telefonia, 3)],
            Descuento = 20_000m, Cargo = 5_000m, Anticipo = 100_000m, Tolerancia = 1m,
            Retenciones = [new RetencionDeServicio("Honorarios 11 %", 1_000_000m, 110_000m, ReteFuente)],
            CuentaPorPagarId = PorPagar, CuentaDeAnticipoId = Anticipos, CuentaDeDescuentoId = Descuentos,
        });
        a.Faltas.Should().BeEmpty();
        a.Cuadra.Should().BeTrue();
        (a.Total, a.PorPagar).Should().Be((1_035_000m, 825_000m));
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Descuento).Should().Match<LineaDelAsiento>(l => l.Credito == 20_000m && l.CuentaId == Descuentos);
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Cargo).Should().Match<LineaDelAsiento>(l => l.Debito == 5_000m && l.CuentaId == Software, "sin cuenta propia va a la línea de más valor");
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Anticipo).Credito.Should().Be(100_000m);
        a.Lineas.Single(l => l.Papel == PapelEnElAsiento.Retencion).Should().Match<LineaDelAsiento>(l => l.Credito == 110_000m && l.Base == 1_000_000m);
    }

    [Fact]
    public void Una_diferencia_mayor_que_la_tolerancia_no_deja_confirmar()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = [new LineaDeServicio(1, "Servicio", 100m, Software, null)], Total = 105m, Tolerancia = 1m, CuentaPorPagarId = PorPagar, CuentaDeRedondeoId = Redondeo,
        });
        a.Faltas.Should().ContainSingle(f => f.Codigo == AsientoDeFacturaDeServicios.RedondeoExcesivo);
        a.Cuadra.Should().BeTrue();
    }

    [Fact]
    public void Lo_que_falta_se_dice_todo_junto()
    {
        var a = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = [new LineaDeServicio(1, "Servicio", 100m, null, null)], Anticipo = 10m, Total = 100.5m, Tolerancia = 1m,
            Impuestos = [new ImpuestoDeServicio(1, "IVA 19 %", 0m, 0m, ServiceTaxTreatment.Deductible, null)],
            Retenciones = [new RetencionDeServicio("Servicios 4 %", 100m, 4m, null)],
        });
        a.Faltas.Select(f => f.Codigo).Should().BeEquivalentTo([AsientoDeFacturaDeServicios.SinCuenta, AsientoDeFacturaDeServicios.SinCuentaDeRedondeo,
            AsientoDeFacturaDeServicios.SinCuentaDeRetencion, AsientoDeFacturaDeServicios.SinCuentaDeAnticipo, AsientoDeFacturaDeServicios.SinCuentaPorPagar]);
        AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento { Lineas = [] }).Faltas.Should().ContainSingle(f => f.Codigo == AsientoDeFacturaDeServicios.SinLineas);
    }

    [Fact]
    public void La_nota_credito_es_el_mismo_asiento_al_reves_y_una_linea_negativa_va_al_otro_lado()
    {
        var factura = DeTelefonia(ServiceTaxTreatment.AddedToExpense);
        var a = AsientoDeFacturaDeServicios.Calcular(factura);
        var nota = AsientoDeFacturaDeServicios.Calcular(factura with { EsNota = true });
        nota.Lineas.Select(l => (l.CuentaId, l.Debito, l.Credito)).Should().Equal(a.Lineas.Select(l => (l.CuentaId, l.Credito, l.Debito)));

        var conRebaja = AsientoDeFacturaDeServicios.Calcular(new FacturaParaAsiento
        {
            Lineas = [new LineaDeServicio(1, "Plan", 100m, Telefonia, null), new LineaDeServicio(2, "Rebaja", -30m, Telefonia, null)], CuentaPorPagarId = PorPagar,
        });
        conRebaja.Lineas.Single(l => l.Detalle == "Rebaja").Credito.Should().Be(30m);
        (conRebaja.Cuadra, conRebaja.PorPagar).Should().Be((true, 70m));
    }

    [Theory]
    [InlineData(50.53, 48.85, 1.68)]
    [InlineData(50.52, 48.84, 1.68)]
    [InlineData(55.00, 48.84, 1.68)]
    public void El_centavo_del_impuesto_de_cabecera_va_a_la_linea_mayor_y_una_diferencia_grande_no_se_reparte(double total, double primera, double segunda) =>
        AsientoDeFacturaDeServicios.AjustarAlTotal([48.84m, 1.68m], (decimal)total, 1m).Should().Equal((decimal)primera, (decimal)segunda);
}
