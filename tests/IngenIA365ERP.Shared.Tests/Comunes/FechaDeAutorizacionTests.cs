using FluentAssertions;
using IngenIA365ERP.Shared.Services;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Comunes;

/// <summary>2026-12-16: una autorización registrada el 16/12 se mostraba con fecha 15/12 en «Autorizaciones del titular».</summary>
public sealed class FechaDeAutorizacionTests
{
    private static readonly DateOnly Dia = new(2026, 12, 16);

    [Fact]
    public void El_dia_elegido_se_guarda_como_la_medianoche_de_Colombia()
    {
        var instante = FechaDeAutorizacion.Instante(Dia);
        instante.Should().Be(new DateTime(2026, 12, 16, 5, 0, 0));
        instante.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Lo_que_se_guarda_se_muestra_con_el_mismo_dia()
    {
        FechaDeAutorizacion.Dia(FechaDeAutorizacion.Instante(Dia)).Should().Be(Dia);
        FechaDeAutorizacion.ConHora(FechaDeAutorizacion.Instante(Dia)).Should().Be("2026-12-16");
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Lo_ya_guardado_como_medianoche_UTC_conserva_el_dia_que_se_eligio(DateTimeKind clase)
    {
        var guardado = new DateTime(2026, 12, 16, 0, 0, 0, clase);
        FechaDeAutorizacion.Dia(guardado).Should().Be(Dia);
        FechaDeAutorizacion.ConHora(guardado).Should().Be("2026-12-16");
    }

    [Fact]
    public void Una_decision_tomada_en_la_noche_de_Colombia_es_de_ese_dia()
    {
        var instante = new DateTime(2026, 12, 17, 1, 30, 0, DateTimeKind.Utc); // 16/12 20:30 en Colombia
        FechaDeAutorizacion.Dia(instante).Should().Be(Dia);
        FechaDeAutorizacion.Dia(instante.ToLocalTime()).Should().Be(Dia);
        FechaDeAutorizacion.ConHora(instante).Should().Be("2026-12-16 20:30");
    }
}
