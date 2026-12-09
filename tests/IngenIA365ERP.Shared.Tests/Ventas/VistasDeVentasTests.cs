using FluentAssertions;
using IngenIA365ERP.Shared.Services.Ventas;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Ventas;

/// <summary>T643: el centro de informes de Ventas muestra las once vistas de I3, incluida la de deterioro, y no las de inventario. (nuevo)</summary>
public class VistasDeVentasTests
{
    [Fact]
    public void Son_las_once_de_I3_con_el_deterioro()
    {
        VistasDeVentas.Claves.Should().HaveCount(13).And.OnlyHaveUniqueItems().And.Contain("impairment").And.Contain("cash-session")
            .And.Contain("sales-payments-detail");
        VistasDeVentas.Claves[0].Should().Be("daily-sales", "el informe diario de ventas va de primero (2026-12-09)");
        VistasDeVentas.EsDeVentas("kardex").Should().BeFalse();
    }
}
