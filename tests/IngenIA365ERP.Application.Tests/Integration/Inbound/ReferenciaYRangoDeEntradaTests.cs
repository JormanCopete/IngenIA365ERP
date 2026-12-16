using FluentAssertions;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Domain.Sales.Payments;

namespace IngenIA365ERP.Application.Tests.Integration.Inbound;

/// <summary>Feature 033: la referencia con forma de tarjeta no deja el pago en revisión, y el rango de la consulta se lee en hora de Colombia.</summary>
public class ReferenciaYRangoDeEntradaTests
{
    [Theory]
    [InlineData("PSE-ABC123", "T-1", "PSE-ABC123")]
    [InlineData("PSE-1797379198448", "T-1", "T-1")]
    [InlineData(null, "T-1", "T-1")]
    [InlineData("  ", "T-1", "T-1")]
    [InlineData("1797379198448", "1797379198449", "INT-77")]
    [InlineData(null, "1797379198449", "INT-77")]
    public void La_referencia_nunca_tiene_forma_de_tarjeta(string? delIntegrador, string transactionId, string esperada)
    {
        var r = ReferenciaDelPago.Para(delIntegrador, transactionId, 77, 80);
        r.Should().Be(esperada);
        ValidadorDePagos.PareceNumeroDeTarjeta(r).Should().BeFalse();
    }

    [Fact]
    public void La_referencia_larga_se_recorta() => ReferenciaDelPago.Para(new string('A', 100), "T-1", 77, 60).Should().HaveLength(60);

    [Fact]
    public void Una_fecha_sola_es_el_dia_completo_de_Colombia()
    {
        var dia = new DateTime(2026, 12, 15);
        RangoDeConsulta.Desde(dia).Should().Be(new DateTime(2026, 12, 15, 5, 0, 0, DateTimeKind.Utc));
        RangoDeConsulta.HastaExcluido(dia).Should().Be(new DateTime(2026, 12, 16, 5, 0, 0, DateTimeKind.Utc));
        RangoDeConsulta.Desde(dia)!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Una_hora_sin_zona_es_de_Colombia_y_un_instante_se_respeta()
    {
        RangoDeConsulta.HastaExcluido(new DateTime(2026, 12, 15, 19, 30, 0)).Should().Be(new DateTime(2026, 12, 16, 0, 30, 0, DateTimeKind.Utc));
        var medianocheUtc = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
        RangoDeConsulta.HastaExcluido(medianocheUtc).Should().Be(medianocheUtc);
        RangoDeConsulta.Desde(null).Should().BeNull();
        RangoDeConsulta.HastaExcluido(null).Should().BeNull();
    }
}
