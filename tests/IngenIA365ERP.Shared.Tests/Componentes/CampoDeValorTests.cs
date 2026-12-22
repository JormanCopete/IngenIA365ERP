using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Comunes;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Componentes;

/// <summary>
/// Feature 036 (etapa 1, T120): el campo de valor probado como componente, sin navegador. Fija lo que hace hoy para que su versión
/// dentro del kit (etapa 3) se mida con la misma vara: el punto es decimal y los miles no se separan (decisión del dueño, 2026-12-15),
/// deja escrito y marcado lo que no entiende, y pasa al campo los atributos de la capa de teclado.
/// </summary>
public class CampoDeValorTests : BunitContext
{
    [Theory]
    [InlineData("50000")]
    [InlineData("50 000")]
    public void Cincuenta_mil_se_lee_y_se_muestra_sin_puntos_de_miles_para_poder_corregirlo(string escrito)
    {
        decimal? recibido = null;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.ValorChanged, v => recibido = v));

        cut.Find("input").Change(escrito);

        recibido.Should().Be(50000m);
        cut.Find("input").GetAttribute("value").Should().Be("50000");
        cut.Find("input").ClassList.Should().NotContain("campo-invalido");
    }

    [Fact]
    public void Cincuenta_mil_con_punto_no_se_acepta_y_dice_que_escribir()
    {
        string? motivo = null;
        var avisos = 0;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 7m).Add(c => c.ValorChanged, _ => avisos++).Add(c => c.MotivoChanged, m => motivo = m));

        cut.Find("input").Change("50.000");

        avisos.Should().Be(0, "no es cincuenta ni cincuenta mil");
        motivo.Should().Be("El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.");
        cut.Find("input").GetAttribute("title").Should().Be(motivo);
    }

    [Fact]
    public void Lo_que_no_se_entiende_queda_escrito_y_marcado_y_no_cambia_el_valor()
    {
        var avisos = 0;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 1000m).Add(c => c.ValorChanged, _ => avisos++));

        cut.Find("input").Change("12.5");

        avisos.Should().Be(0, "en pesos «12.5» no es un valor: no se adivina");
        var campo = cut.Find("input");
        campo.GetAttribute("value").Should().Be("12.5", "lo escrito se conserva para corregirlo");
        campo.ClassList.Should().Contain("campo-invalido");
        campo.GetAttribute("aria-invalid").Should().Be("true");
        campo.GetAttribute("title").Should().NotBeNullOrWhiteSpace("el motivo se dice");
    }

    [Fact]
    public void Lo_que_no_se_entiende_se_dice_a_la_vista_y_deja_la_marca_que_detiene_la_pantalla()
    {
        // valores.js mira data-sin-entender antes de cada tecla y cada clic (2026-12-15). Una pantalla no puede quitar la marca.
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 1000m).AddUnmatched("data-sin-entender", ""));
        cut.FindAll(".campo-motivo").Should().BeEmpty();
        cut.Find("input").HasAttribute("data-sin-entender").Should().BeFalse();

        cut.Find("input").Change("50.000");

        var motivo = cut.Find(".campo-motivo");
        motivo.TextContent.Should().Be("El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.");
        motivo.GetAttribute("role").Should().Be("alert");
        cut.Find("input").GetAttribute("data-sin-entender").Should().Be(motivo.TextContent);

        cut.Find("input").Change("");

        cut.FindAll(".campo-motivo").Should().BeEmpty("vacío se entiende: siempre se puede salir");
        cut.Find("input").HasAttribute("data-sin-entender").Should().BeFalse();
    }

    [Fact]
    public void Leer_dos_veces_lo_mismo_avisa_una_sola_vez_y_cuenta_las_dos_lecturas()
    {
        // valores.js hace leer el campo antes de un atajo y, al salir, el navegador avisa otra vez lo mismo.
        var avisos = 0;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.ValorChanged, _ => avisos++));

        cut.Find("input").Change("50000");
        cut.Find("input").Change("50000");

        avisos.Should().Be(1);
        cut.Find("input").GetAttribute("data-lecturas").Should().Be("2");
    }

    [Fact]
    public void Corregir_lo_mal_escrito_quita_la_marca()
    {
        decimal? recibido = null;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.ValorChanged, v => recibido = v));
        cut.Find("input").Change("abc");
        cut.Find("input").ClassList.Should().Contain("campo-invalido");

        cut.Find("input").Change("2500");

        recibido.Should().Be(2500m);
        cut.Find("input").ClassList.Should().NotContain("campo-invalido");
        cut.Find("input").HasAttribute("aria-invalid").Should().BeFalse();
    }

    [Theory]
    [InlineData("12,5", 12.5, "12.50")]
    [InlineData("12.5", 12.5, "12.50")]
    [InlineData("1.234,56", 1234.56, "1234.56")]
    [InlineData("46782", 46782, "46782.00")]
    public void Con_decimales_el_punto_y_la_coma_son_el_decimal(string escrito, double esperado, string mostrado)
    {
        decimal? recibido = null;
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Decimales, 2).Add(c => c.ValorChanged, v => recibido = v));

        cut.Find("input").Change(escrito);

        recibido.Should().Be((decimal)esperado);
        cut.Find("input").GetAttribute("value").Should().Be(mostrado);
    }

    [Theory]
    [InlineData(50000, "50000")]
    [InlineData(46782.35, "46782.35")]
    public void Un_monto_muestra_los_decimales_solo_si_los_tiene(double valor, string mostrado)
    {
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, (decimal)valor).Add(c => c.Decimales, 2).Add(c => c.DecimalesSoloSiHay, true));

        cut.Find("input").GetAttribute("value").Should().Be(mostrado);
    }

    [Fact]
    public void El_valor_que_cambia_desde_afuera_reescribe_el_campo()
    {
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 1000m));
        cut.Find("input").GetAttribute("value").Should().Be("1000");

        cut.Render(p => p.Add(c => c.Valor, 2500m));

        cut.Find("input").GetAttribute("value").Should().Be("2500");
    }

    [Fact]
    public void Lo_mal_escrito_sobrevive_a_un_redibujo_con_el_mismo_valor()
    {
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 1000m));
        cut.Find("input").Change("1.00.0x");

        cut.Render(p => p.Add(c => c.Valor, 1000m));

        cut.Find("input").GetAttribute("value").Should().Be("1.00.0x", "la pantalla se redibuja por otras razones y no debe borrar lo que la persona corrige");
        cut.Find("input").ClassList.Should().Contain("campo-invalido");
    }

    [Fact]
    public void Un_negativo_solo_entra_donde_se_admite()
    {
        decimal? recibido = null;
        var sin = Render<CampoDeValor>(p => p.Add(c => c.ValorChanged, v => recibido = v));
        sin.Find("input").Change("-5000");
        recibido.Should().BeNull();
        sin.Find("input").ClassList.Should().Contain("campo-invalido");

        var con = Render<CampoDeValor>(p => p.Add(c => c.PermiteNegativos, true).Add(c => c.ValorChanged, v => recibido = v));
        con.Find("input").Change("-5000");
        recibido.Should().Be(-5000m);
    }

    [Fact]
    public void Los_atributos_de_la_capa_de_teclado_llegan_al_campo()
    {
        var cut = Render<CampoDeValor>(p => p
            .Add(c => c.Id, "compra-linea-0-cantidad")
            .Add(c => c.Ayuda, "Cantidad en la unidad de la línea")
            .AddUnmatched("data-lector", "#compra-producto"));

        var campo = cut.Find("input");
        campo.Id.Should().Be("compra-linea-0-cantidad");
        campo.GetAttribute("data-lector").Should().Be("#compra-producto", "la ráfaga del lector que cae aquí se manda a ese campo");
        campo.GetAttribute("data-ayuda").Should().Be("Cantidad en la unidad de la línea");
        campo.HasAttribute("data-valor").Should().BeTrue();
        campo.GetAttribute("type").Should().Be("text", "type=number pierde la coma según el equipo: «1,5» queda en 15");
        campo.GetAttribute("inputmode").Should().Be("decimal");
        campo.ClassList.Should().Contain(["e-input", "campo-valor"]);
    }

    [Fact]
    public void Deshabilitado_y_de_solo_lectura_se_reflejan_en_el_campo()
    {
        var cut = Render<CampoDeValor>(p => p.Add(c => c.Valor, 10000m).Add(c => c.Deshabilitado, true).Add(c => c.SoloLectura, true));

        cut.Find("input").HasAttribute("disabled").Should().BeTrue();
        cut.Find("input").HasAttribute("readonly").Should().BeTrue();
        cut.Find("input").GetAttribute("value").Should().Be("10,000", "lo que no se edita sí separa los miles");
    }
}
