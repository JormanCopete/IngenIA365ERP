using FluentAssertions;
using IngenIA365ERP.Application.Payroll.Services;

namespace IngenIA365ERP.Application.Tests.Payroll.Services;

/// <summary>
/// La prima de diciembre se paga a más tardar el 20 con corte el 31: se aprueba antes del corte y el
/// comprobante va con fecha de hoy, dentro del mes en curso; con el corte cumplido rige D-04 (corte..hoy).
/// </summary>
public class FechaDelComprobanteAntesDelCorteTests
{
    [Fact]
    public void Antes_del_corte_propone_hoy_dentro_del_mes()
    {
        var (desde, hasta, defecto) = SettlementAccountingPoster.RangoDeFecha(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 15));

        desde.Should().Be(new DateOnly(2026, 12, 1));
        hasta.Should().Be(new DateOnly(2026, 12, 15));
        defecto.Should().Be(new DateOnly(2026, 12, 15));
    }

    [Fact]
    public void Con_el_corte_cumplido_propone_el_corte()
    {
        var (desde, hasta, defecto) = SettlementAccountingPoster.RangoDeFecha(new DateOnly(2026, 6, 30), new DateOnly(2026, 7, 10));

        desde.Should().Be(new DateOnly(2026, 6, 30));
        hasta.Should().Be(new DateOnly(2026, 7, 10));
        defecto.Should().Be(new DateOnly(2026, 6, 30));
    }

    [Fact]
    public void El_dia_del_corte_es_el_corte()
    {
        var (desde, hasta, defecto) = SettlementAccountingPoster.RangoDeFecha(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31));

        (desde, hasta, defecto).Should().Be((new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31)));
    }
}
