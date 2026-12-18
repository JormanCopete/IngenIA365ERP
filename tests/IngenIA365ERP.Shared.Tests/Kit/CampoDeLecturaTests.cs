using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>Feature 036 (T451): el campo donde escribe el lector. Cada tecla llega a la pantalla, y Enter no pasa al campo siguiente: lee.</summary>
public class CampoDeLecturaTests : PruebaDelKit
{
    [Fact]
    public void Avisa_cada_tecla_y_el_valor_ya_esta_puesto()
    {
        string? valor = null;
        var avisado = new List<string?>();
        var cut = Render<CampoDeLectura>(p => p.Add(c => c.Etiqueta, "Lectura").Add(c => c.ValorChanged, v => { valor = v; }).Add(c => c.AlEscribir, () => avisado.Add(valor)));

        cut.Find("input").Input("7");
        cut.Find("input").Input("77");
        avisado.Should().Equal("7", "77");
    }

    [Fact]
    public void Enter_es_del_campo_y_su_rotulo_lo_nombra()
    {
        var teclas = new List<string>();
        var cut = Render<CampoDeLectura>(p => p.Add(c => c.Id, "lectura").Add(c => c.Etiqueta, "Lectura").Add(c => c.Ayuda, "Lea el código.")
            .AddUnmatched("data-enter", "propio")
            .AddUnmatched("onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, e => teclas.Add(e.Key))));

        var campo = cut.Find("input");
        campo.GetAttribute("data-enter").Should().Be("propio");
        cut.Find("label").GetAttribute("for").Should().Be("lectura");
        cut.Find(".kit-campo").GetAttribute("data-ayuda").Should().Be("Lea el código.");
        campo.KeyDown(new KeyboardEventArgs { Key = "Enter" });
        teclas.Should().Equal("Enter");
    }
}
