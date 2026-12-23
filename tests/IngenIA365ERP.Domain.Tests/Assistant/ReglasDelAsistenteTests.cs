using FluentAssertions;
using IngenIA365ERP.Domain.Assistant;
using Xunit;

namespace IngenIA365ERP.Domain.Tests.Assistant;

/// <summary>Feature 041: costo, topes, identidades y cifras del asistente (FR-034, FR-036, FR-060 a FR-064).</summary>
public class ReglasDelAsistenteTests
{
    private static readonly TarifaDelModelo Tarifa = new(0.10m, 0.125m, 0.01m, 0.50m, 100_000, 5m);

    private static readonly SituacionDeUso Normal = new(NivelDeLaCooperativa: 2, NivelDelProveedor: 2, PuedeLeerDatos: true, GastoDelMes: 1m, TopeDeLaCooperativa: 5m,
        TopeDelProveedor: null, DetenerAlTope: false, GastoDeLaPlataforma: 0m, TopeDeLaPlataforma: null, PreguntasDeHoy: 0, PreguntasPorDia: 30);

    [Fact]
    public void El_costo_suma_cada_clase_de_consumo() => Tarifa.Costo(new(1_000, 2_000, 10_000, 500)).Should().Be(0.0001m + 0.00025m + 0.0001m + 0.00025m);

    [Fact]
    public void Una_peticion_larga_cuesta_su_factor()
    {
        Tarifa.Costo(new(100_000, 0, 0, 0)).Should().Be(0.01m);
        Tarifa.Costo(new(1, 0, 100_000, 0)).Should().Be(decimal.Round((0.1m + 1000m) / 1_000_000m * 5m, 8));
    }

    [Fact]
    public void Se_responde_en_el_menor_de_los_niveles()
    {
        ReglasDeUsoDelAsistente.Decidir(Normal).Should().Be(new DecisionDeUso(2, LimiteDelAsistente.Ninguno));
        ReglasDeUsoDelAsistente.Decidir(Normal with { NivelDeLaCooperativa = 1 }).Nivel.Should().Be(1);
        ReglasDeUsoDelAsistente.Decidir(Normal with { NivelDelProveedor = 1 }).Nivel.Should().Be(1);
        ReglasDeUsoDelAsistente.Decidir(Normal with { PuedeLeerDatos = false }).Nivel.Should().Be(1);
        ReglasDeUsoDelAsistente.Decidir(Normal with { NivelDeLaCooperativa = 3, NivelDelProveedor = 3 }).Nivel.Should().Be(2, "el nivel 3 no existe en esta entrega");
    }

    [Fact]
    public void Al_tope_del_mes_sigue_guiando_o_se_detiene_segun_la_empresa()
    {
        ReglasDeUsoDelAsistente.Decidir(Normal with { GastoDelMes = 5m }).Should().Be(new DecisionDeUso(1, LimiteDelAsistente.TopeDelMes));
        ReglasDeUsoDelAsistente.Decidir(Normal with { GastoDelMes = 5m, DetenerAlTope = true }).Responde.Should().BeFalse();
    }

    [Fact]
    public void Los_demas_topes_detienen()
    {
        ReglasDeUsoDelAsistente.Decidir(Normal with { PreguntasDeHoy = 30 }).Should().Be(new DecisionDeUso(0, LimiteDelAsistente.PreguntasDelDia));
        ReglasDeUsoDelAsistente.Decidir(Normal with { TopeDelProveedor = 1m }).Should().Be(new DecisionDeUso(0, LimiteDelAsistente.TopeDelProveedor));
        ReglasDeUsoDelAsistente.Decidir(Normal with { TopeDeLaPlataforma = 10m, GastoDeLaPlataforma = 10m }).Should().Be(new DecisionDeUso(0, LimiteDelAsistente.TopeDeLaPlataforma));
    }

    [Theory]
    [InlineData(3.99, false)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void Avisa_entre_el_80_y_el_100(decimal gasto, bool avisa) => ReglasDeUsoDelAsistente.CercaDelTope(gasto, 5m).Should().Be(avisa);

    [Fact]
    public void La_misma_persona_es_siempre_la_misma_marca_y_vuelve_con_su_nombre()
    {
        var e = new EnmascaradorDeIdentidades();
        var marca = e.Marcar(TipoDeIdentidad.Persona, "PÉREZ LÓPEZ ANA");
        e.Marcar(TipoDeIdentidad.Persona, " pérez  lópez ana ").Should().Be(marca);
        e.Marcar(TipoDeIdentidad.Persona, "OTRA PERSONA").Should().NotBe(marca);
        e.EnTexto("¿Cuánto debe Pérez López Ana?").Should().Be($"¿Cuánto debe {marca}?");
        EnmascaradorDeIdentidades.Desde(e.AJson()).Reponer($"{marca} está al día").Should().Be("PÉREZ LÓPEZ ANA está al día");
    }

    [Theory]
    [InlineData("escríbale a ana.perez@correo.test hoy", "ana.perez@correo.test")]
    [InlineData("la cédula 31234567 no aparece", "31234567")]
    [InlineData("el NIT: 900123456-7 no aparece", "900123456-7")]
    [InlineData("llame al 310 555 0101", "310 555 0101")]
    [InlineData("la persona 1144000111 no aparece", "1144000111")]
    public void En_texto_libre_oculta_lo_que_tiene_forma(string texto, string dato)
    {
        var e = new EnmascaradorDeIdentidades();
        var oculto = e.EnTexto(texto);
        oculto.Should().NotContain(dato);
        e.Reponer(oculto).Should().Be(texto);
    }

    [Theory]
    [InlineData("El saldo es 3,105,550,101.25 y la cuenta 110505.")]
    [InlineData("Del 2026-12-01 al 2026-12-22, comprobante 4521.")]
    public void No_toca_cifras_cuentas_ni_fechas(string texto) => new EnmascaradorDeIdentidades().EnTexto(texto).Should().Be(texto);

    [Fact]
    public void En_el_flujo_nunca_se_ve_media_marca()
    {
        var e = new EnmascaradorDeIdentidades();
        e.Marcar(TipoDeIdentidad.Persona, "ANA PÉREZ");
        var r = new ReponedorEnFlujo(e);
        string[] pedazos = ["Debe «Per", "sona ", "1» y ", "listo «"];
        var visto = pedazos.Select(r.Agregar).ToList();
        visto.Should().Equal("Debe ", "", "ANA PÉREZ y ", "listo ");
        r.Terminar().Should().Be("«");
    }

    private const string Lectura = "Cuenta | Saldo\n110505 | 1,234,567.89\nMora | 12.50 %\nCorte 2026-12-22";

    [Theory]
    [InlineData("El saldo es 1,234,567.89 y la mora 12.50 %.")]
    [InlineData("Son cerca de 1.2 millones.")]
    [InlineData("Redondeado, 1,234,568.")]
    [InlineData("1. Abra el menú. 2. Elija 2026. Vence el 31/12/2026.")]
    public void Una_cifra_leida_o_redondeada_tiene_respaldo(string respuesta) => VerificadorDeCifras.SinRespaldo(respuesta, [Lectura]).Should().BeEmpty();

    [Theory]
    [InlineData("El saldo es 1,234,657.89.", "1,234,657.89")]
    [InlineData("La mora es 14 %.", "14 %")]
    [InlineData("Son 3 millones.", "3 millones")]
    public void Una_cifra_inventada_se_senala(string respuesta, string cifra) => VerificadorDeCifras.SinRespaldo(respuesta, [Lectura]).Should().Equal(cifra);
}
