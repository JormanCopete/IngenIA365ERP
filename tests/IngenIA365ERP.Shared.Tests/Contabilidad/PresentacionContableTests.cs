using FluentAssertions;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Security;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>2026-12-21: la presentación de los informes contables viaja a la API, se recuerda y no se cuela en el libro auxiliar.</summary>
public class PresentacionContableTests
{
    [Fact]
    public void Viaja_en_la_direccion_y_no_cuenta_como_filtro()
    {
        var f = new FiltrosDeInformeModelo { Unit = "thousands", Accumulated = true, Compare = "custom", CompareFrom = new(2025, 1, 1), CompareTo = new(2025, 6, 30), Executive = true };
        f.ToQuery().Should().Be("unit=thousands&accumulated=true&compare=custom&compareFrom=2025-01-01&compareTo=2025-06-30&executive=true");
        f.Cantidad.Should().Be(0);
        FiltrosDeInformeModelo.DesdeQuery(f.ToQuery()).Should().BeEquivalentTo(f);
        f.Copia().Should().BeEquivalentTo(f);
        f.Compare = "previous-year";
        f.ToQuery().Should().NotContain("compareTo", "esas fechas son sólo de «Otro período»");
    }

    [Fact]
    public void Se_recuerda_lo_elegido_y_la_direccion_manda()
    {
        var guardada = new PresentacionContableDto("millions", true, "previous-period", "none");
        var f = new FiltrosDeInformeModelo { Unit = "units" };
        PresentacionContable.Recordar(f, guardada, estados: false);
        (f.Unit, f.Accumulated, f.Compare).Should().Be(("units", true, "previous-period"));

        var nuevo = new FiltrosDeInformeModelo();
        PresentacionContable.Recordar(nuevo, null, estados: true);
        (nuevo.Unit, nuevo.Accumulated, nuevo.Compare).Should().Be(("units", false, "previous-year"));

        PresentacionContable.Preferencias(new() { Compare = "custom" }, estados: false).Should().HaveCount(2, "otro período no se recuerda");
    }

    [Fact]
    public void Al_libro_auxiliar_llega_el_mismo_rango_de_la_cifra_y_en_pesos()
    {
        var f = new FiltrosDeInformeModelo { From = new(2026, 12, 1), To = new(2026, 12, 20), Unit = "millions", Accumulated = true, Compare = "previous-year", Executive = true };
        PresentacionContable.ParaElLibro(f, desdeEnero: true).ToQuery().Should().Be("from=2026-01-01&to=2026-12-20");
        PresentacionContable.ParaElLibro(f, desdeEnero: false).From.Should().Be(new DateOnly(2026, 12, 1));
    }

    [Theory]
    [InlineData("financial-position", false, true)]
    [InlineData("income-statement", true, true)]
    [InlineData("trial-balance", true, true)]
    [InlineData("pending-documents", false, true)]
    [InlineData("assets", false, false)]
    public void Cada_informe_ofrece_solo_lo_que_admite(string vista, bool acumulado, bool comparacion)
    {
        FiltrosPorVista.MuestraAcumulado(vista).Should().Be(acumulado);
        FiltrosPorVista.MuestraComparacion(vista).Should().Be(comparacion);
    }
}
