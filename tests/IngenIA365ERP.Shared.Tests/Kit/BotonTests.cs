using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T321 y T322): el botón y la barra de acciones del kit. Cuatro variantes en dos tamaños y nada más; un botón
/// no envía un formulario si no lo pide; mientras su acción corre queda ocupado y no admite el doble clic.
/// </summary>
public class BotonTests : PruebaDelKit
{
    [Theory]
    [InlineData(VarianteDeBoton.Principal, "e-primary")]
    [InlineData(VarianteDeBoton.Secundario, "e-outline")]
    [InlineData(VarianteDeBoton.Peligro, "e-danger")]
    [InlineData(VarianteDeBoton.Plano, "e-flat")]
    public void Cada_variante_lleva_su_clase_y_ninguna_otra(VarianteDeBoton variante, string clase)
    {
        var cut = Render<Boton>(p => p.Add(b => b.Variante, variante).Add(b => b.Texto, "Guardar"));

        var boton = cut.Find("button");
        boton.ClassList.Should().Contain(clase);
        boton.ClassList.Should().NotContain("e-small");
        boton.TextContent.Trim().Should().Be("Guardar");
        var otras = new[] { "e-primary", "e-outline", "e-danger", "e-flat" }.Where(c => c != clase);
        boton.ClassList.Should().NotContain(otras);
    }

    [Fact]
    public void El_pequeno_agrega_e_small()
    {
        var cut = Render<Boton>(p => p.Add(b => b.Pequeno, true).Add(b => b.Texto, "Quitar"));

        cut.Find("button").ClassList.Should().Contain("e-small").And.Contain("e-outline");
    }

    [Fact]
    public void Por_defecto_no_envia_el_formulario_y_si_lo_pide_lo_envia()
    {
        Render<Boton>(p => p.Add(b => b.Texto, "Ver")).Find("button").GetAttribute("type").Should().Be("button");
        Render<Boton>(p => p.Add(b => b.Texto, "Guardar").Add(b => b.Enviar, true)).Find("button").GetAttribute("type").Should().Be("submit");
    }

    [Fact]
    public void Mientras_su_accion_corre_queda_ocupado_y_no_admite_otro_clic()
    {
        var accion = new TaskCompletionSource();
        var clics = 0;
        var cut = Render<Boton>(p => p
            .Add(b => b.Texto, "Guardar")
            .Add(b => b.TextoOcupado, "Guardando…")
            .Add(b => b.AlPulsar, (MouseEventArgs _) => { clics++; return accion.Task; }));

        cut.Find("button").Click();

        var boton = cut.Find("button");
        boton.HasAttribute("disabled").Should().BeTrue();
        boton.GetAttribute("aria-busy").Should().Be("true");
        boton.TextContent.Trim().Should().Be("Guardando…");
        cut.FindAll(".kit-boton-espera").Should().HaveCount(1);

        accion.SetResult();
        cut.WaitForAssertion(() => cut.Find("button").HasAttribute("disabled").Should().BeFalse());
        cut.Find("button").TextContent.Trim().Should().Be("Guardar");
        cut.Find("button").HasAttribute("aria-busy").Should().BeFalse();
        clics.Should().Be(1);
    }

    [Fact]
    public void Deshabilitado_no_ejecuta_nada()
    {
        var clics = 0;
        var cut = Render<Boton>(p => p.Add(b => b.Texto, "Anular").Add(b => b.Deshabilitado, true).Add(b => b.AlPulsar, () => clics++));

        cut.Find("button").HasAttribute("disabled").Should().BeTrue();
        clics.Should().Be(0);
    }

    [Fact]
    public void Lo_que_no_es_suyo_va_al_boton()
    {
        var cut = Render<Boton>(p => p.Add(b => b.Texto, "Imprimir").AddUnmatched("title", "Imprimir el recibo").AddUnmatched("data-principal", true));

        cut.Find("button").GetAttribute("title").Should().Be("Imprimir el recibo");
        cut.Find("button").HasAttribute("data-principal").Should().BeTrue();
    }

    [Fact]
    public async Task La_barra_pone_cada_accion_como_boton_y_deshabilitada_las_apaga_todas()
    {
        var clics = 0;
        var cut = Render<BarraDeAcciones>(p => p
            .Add(b => b.Titulo, "Acciones del recibo")
            .AddChildContent<Accion>(a => a.Add(x => x.Texto, "Guardar").Add(x => x.Variante, VarianteDeBoton.Principal).Add(x => x.AlPulsar, () => clics++))
            .AddChildContent<Accion>(a => a.Add(x => x.Texto, "Imprimir").Add(x => x.Derecha, true)));

        cut.Find(".e-toolbar").ClassList.Should().Contain("kit-barra");
        cut.Find(".e-toolbar").GetAttribute("aria-label").Should().Be("Acciones del recibo");
        var botones = cut.FindAll("button.e-btn");
        botones.Select(b => b.TextContent.Trim()).Should().Contain(["Guardar", "Imprimir"]);
        cut.FindAll("button.e-primary").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Guardar");

        // SfToolbar se vuelve a pintar solo, desde otro hilo, justo después de la primera pintada. Si el clic llega mientras pinta,
        // queda en cola y Click() vuelve sin esperarlo: ClickAsync espera a que la acción corra.
        await cut.FindAll("button.e-primary").Single().ClickAsync(new MouseEventArgs());
        clics.Should().Be(1);

        cut.Render(p => p.Add(b => b.Deshabilitada, true));
        cut.WaitForAssertion(() => cut.FindAll("button.e-btn").Should().OnlyContain(b => b.HasAttribute("disabled")));
    }
}
