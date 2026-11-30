using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// 2026-11-30 (pedido del dueño): la solicitud dice por qué bloquea la capacidad de descuento. Sin ingreso, que falta y que no lo apaga
/// «Validar ingresos y gastos»; con ingreso, las cifras.
/// </summary>
public class NotaDeCapacidadDeDescuentoTests
{
    private static JsonElement Detalle(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Sin_ingreso_dice_que_falta_y_como_resolverlo()
    {
        var nota = TextosDeOriginacion.NotaDeValidacion(CodigosDeValidacion.DescuentoInsuficiente,
            Detalle("""{"income":0,"fraction":0.5,"allowed":0,"currentDeductions":0,"simulatedInstallment":361766.00,"available":-361766.00}"""));

        nota.Should().Contain("falta el ingreso mensual neto").And.Contain("50 %").And.Contain("«Caja»").And.Contain("Validar ingresos y gastos");
    }

    [Fact]
    public void Con_ingreso_dice_las_cifras()
    {
        var nota = TextosDeOriginacion.NotaDeValidacion(CodigosDeValidacion.DescuentoInsuficiente,
            Detalle("""{"income":1000000,"fraction":0.5,"allowed":500000,"currentDeductions":300000,"simulatedInstallment":361766}"""));

        nota.Should().Contain("50 %").And.Contain("500.000").And.Contain("300.000").And.Contain("361.766").And.NotContain("falta");
    }

    [Fact]
    public void Las_demas_validaciones_no_llevan_nota() =>
        TextosDeOriginacion.NotaDeValidacion("Lending.Otra", Detalle("""{"income":0}""")).Should().BeEmpty();
}
