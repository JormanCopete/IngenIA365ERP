using FluentAssertions;
using IngenIA365ERP.Shared.Services.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>2026-12-03 (pedido del dueño): F8 sobre una cuenta muestra por omisión los últimos 12 meses hasta el corte, sin pasar el tope del servidor.</summary>
public class MovimientosDeCuentaPorOmisionTests
{
    [Theory]
    [InlineData("2018-01-10", "2026-12-03", "2025-12-04")]
    [InlineData(null, "2026-12-03", "2025-12-04")]
    [InlineData("2026-06-15", "2026-12-03", "2026-06-15")]
    [InlineData("2027-01-01", "2026-12-03", "2026-12-03")]
    [InlineData(null, "2024-02-29", "2023-03-01")]
    public void Por_omision_los_ultimos_doce_meses_o_desde_la_apertura(string? apertura, string hasta, string esperado)
    {
        var h = DateOnly.Parse(hasta);
        var desde = MovimientosDeCuentaPorOmision.Desde(apertura is null ? null : DateOnly.Parse(apertura), h);

        desde.Should().Be(DateOnly.Parse(esperado));
        (h.DayNumber - desde.DayNumber).Should().BeLessThanOrEqualTo(MovimientosDeCuentaPorOmision.DiasMaximos);
    }
}
