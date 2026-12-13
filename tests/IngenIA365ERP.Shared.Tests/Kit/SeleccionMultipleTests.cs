using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T320): la selección múltiple pasó al kit tal cual estaba; su resumen dice lo elegido.
/// </summary>
public class SeleccionMultipleTests : PruebaDelKit
{
    [Fact]
    public void La_seleccion_multiple_resume_lo_elegido()
    {
        IReadOnlyList<(string, string)> medios = [("EF", "Efectivo"), ("TC", "Tarjeta"), ("TR", "Transferencia")];

        Render<SeleccionMultiple>(p => p.Add(c => c.Opciones, medios)).Find("summary").TextContent.Should().Be("Todos");
        Render<SeleccionMultiple>(p => p.Add(c => c.Opciones, medios).Add(c => c.Seleccionados, ["EF"])).Find("summary").TextContent.Should().Be("Efectivo");
        Render<SeleccionMultiple>(p => p.Add(c => c.Opciones, medios).Add(c => c.Seleccionados, ["EF", "TC", "TR"])).Find("summary").TextContent.Should().Be("3 elegidos");
    }
}
