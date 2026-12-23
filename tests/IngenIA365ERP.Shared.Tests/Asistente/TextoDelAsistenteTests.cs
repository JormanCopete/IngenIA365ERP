using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Asistente;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Asistente;

/// <summary>Feature 041 (plan §3.6): la respuesta se pinta sin HTML y sólo con enlaces internos.</summary>
public class TextoDelAsistenteTests : BunitContext
{
    private IRenderedComponent<TextoDelAsistente> Pintar(string texto, bool sinEnlaces = false) =>
        Render<TextoDelAsistente>(p => p.Add(t => t.Texto, texto).Add(t => t.SinEnlaces, sinEnlaces));

    [Fact]
    public void Parrafos_listas_negrita_y_enlaces()
    {
        var c = Pintar("Para anular:\n\n1. Entre a [Recibos](/recaudo/recibos).\n2. Pulse **Anular**.\n\n- uno\n- dos");
        c.Find("p").TextContent.Should().Be("Para anular:");
        c.FindAll("ol > li").Should().HaveCount(2);
        c.FindAll("ul > li").Should().HaveCount(2);
        c.Find("a").GetAttribute("href").Should().Be("/recaudo/recibos");
        c.Find("strong").TextContent.Should().Be("Anular");
    }

    [Fact]
    public void Una_lista_cortada_sigue_con_su_numero() =>
        Pintar("1. uno\n\nnota\n\n2. dos").FindAll("ol")[1].GetAttribute("start").Should().Be("2");

    [Theory]
    [InlineData("<script>alert(1)</script> <img src=x onerror=alert(1)>")]
    [InlineData("[a](https://ejemplo.test/x) [b](//ejemplo.test) [c](javascript:alert(1)) [d](/\\ejemplo.test)")]
    public void Nada_de_html_ni_enlaces_externos(string texto)
    {
        var c = Pintar(texto);
        c.FindAll("script, img, a").Should().BeEmpty();
    }

    [Fact]
    public void Mientras_se_escribe_no_hay_enlaces() => Pintar("Vea [Recibos](/recaudo/recibos)", sinEnlaces: true).FindAll("a").Should().BeEmpty();
}
