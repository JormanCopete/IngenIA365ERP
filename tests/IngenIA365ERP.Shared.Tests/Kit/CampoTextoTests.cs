using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T316 y T322): lo que todo campo del kit cumple sin que la pantalla lo arme —el rótulo unido al control, la ayuda de F1 en el
/// envoltorio (teclado.js la busca con closest), el error dicho debajo y marcado para el lector de pantalla, las marcas de teclado de la
/// pantalla en el control mismo—, probado sobre el campo de texto y la nota.
/// </summary>
public class CampoTextoTests : PruebaDelKit
{
    [Fact]
    public void El_rotulo_queda_unido_al_campo_y_la_ayuda_va_en_el_envoltorio()
    {
        var cut = Render<CampoTexto>(p => p.Add(c => c.Etiqueta, "Nombre").Add(c => c.Ayuda, "Como aparece en el documento"));

        var input = cut.Find("input");
        cut.Find("label").GetAttribute("for").Should().Be(input.Id).And.NotBeNullOrEmpty();
        cut.Find("label").TextContent.Should().Be("Nombre");
        cut.Find(".kit-campo").GetAttribute("data-ayuda").Should().Be("Como aparece en el documento");
    }

    [Fact]
    public void Sin_ayuda_no_hay_atributo_y_sin_rotulo_no_hay_label()
    {
        var cut = Render<CampoTexto>();

        cut.Find(".kit-campo").HasAttribute("data-ayuda").Should().BeFalse();
        cut.FindAll("label").Should().BeEmpty();
    }

    [Fact]
    public void El_error_se_dice_debajo_y_queda_marcado_para_el_lector_de_pantalla()
    {
        var cut = Render<CampoTexto>(p => p.Add(c => c.Etiqueta, "Correo").Add(c => c.Nota, "Para enviarle la factura").Add(c => c.Error, "El correo no es válido"));

        var error = cut.Find(".kit-campo-error");
        error.TextContent.Should().Be("El correo no es válido");
        error.GetAttribute("role").Should().Be("alert");
        cut.Find(".kit-campo").ClassList.Should().Contain("kit-con-error");
        cut.Find(".e-input-group").ClassList.Should().Contain("e-error");
        var input = cut.Find("input");
        input.GetAttribute("aria-invalid").Should().Be("true");
        input.GetAttribute("aria-describedby").Should().Be(error.Id);
        cut.FindAll(".kit-campo-nota").Should().BeEmpty("mientras hay error se ve el error, no la nota");
    }

    [Fact]
    public void Sin_error_se_ve_la_nota_y_nada_queda_marcado()
    {
        var cut = Render<CampoTexto>(p => p.Add(c => c.Nota, "Para enviarle la factura"));

        cut.Find(".kit-campo-nota").TextContent.Should().Be("Para enviarle la factura");
        cut.Find("input").HasAttribute("aria-invalid").Should().BeFalse();
        cut.FindAll(".kit-campo-error").Should().BeEmpty();
    }

    [Fact]
    public void Obligatorio_pone_el_asterisco_y_aria_required()
    {
        var cut = Render<CampoTexto>(p => p.Add(c => c.Etiqueta, "Nombre").Add(c => c.Obligatorio, true));

        cut.Find("label .obligatorio").TextContent.Should().Be("*");
        cut.Find("input").GetAttribute("aria-required").Should().Be("true");
    }

    [Fact]
    public void Las_marcas_de_teclado_de_la_pantalla_van_al_control()
    {
        var cut = Render<CampoTexto>(p => p.AddUnmatched("data-lector", "#producto").AddUnmatched("data-sin-seleccion", true).Add(c => c.Maximo, 20));

        var input = cut.Find("input");
        input.GetAttribute("data-lector").Should().Be("#producto");
        input.HasAttribute("data-sin-seleccion").Should().BeTrue();
        input.GetAttribute("maxlength").Should().Be("20");
        input.HasAttribute("data-enter").Should().BeFalse("el kit no toma Enter: lo mueve la capa de teclado");
    }

    [Fact]
    public void El_texto_llega_al_cambiar_y_la_tecla_avisa_mientras_se_escribe()
    {
        string? valor = null, escrito = null;
        var cut = Render<CampoTexto>(p => p.Add(c => c.ValorChanged, v => valor = v).Add(c => c.AlEscribir, v => escrito = v));

        cut.Find("input").Input("Ana");
        escrito.Should().Be("Ana");

        cut.Find("input").Change("Ana María");
        valor.Should().Be("Ana María");
    }

    [Fact]
    public void Un_id_dado_por_la_pantalla_se_respeta()
    {
        var cut = Render<CampoTexto>(p => p.Add(c => c.Id, "nombre-del-tercero").Add(c => c.Etiqueta, "Nombre"));

        cut.Find("input").Id.Should().Be("nombre-del-tercero");
        cut.Find("label").GetAttribute("for").Should().Be("nombre-del-tercero");
    }

    [Fact]
    public void Ancho_ocupa_la_fila_y_la_nota_la_ocupa_sin_decirlo()
    {
        Render<CampoTexto>().Find(".kit-campo").ClassList.Should().NotContain("campo-ancho");
        Render<CampoTexto>(p => p.Add(c => c.Ancho, true)).Find(".kit-campo").ClassList.Should().Contain("campo-ancho");
        Render<CampoNota>().Find(".kit-campo").ClassList.Should().Contain("campo-ancho");
        Render<CampoNota>(p => p.Add(c => c.Ancho, false)).Find(".kit-campo").ClassList.Should().NotContain("campo-ancho");
    }

    [Fact]
    public void La_nota_es_un_area_de_texto_con_sus_renglones()
    {
        string? valor = null;
        var cut = Render<CampoNota>(p => p.Add(c => c.Renglones, 4).Add(c => c.Maximo, 500).Add(c => c.ValorChanged, v => valor = v));

        var area = cut.Find("textarea");
        area.GetAttribute("rows").Should().Be("4");
        area.GetAttribute("maxlength").Should().Be("500");
        area.Change("Primera línea\nSegunda línea");
        valor.Should().Be("Primera línea\nSegunda línea");
    }

    [Fact]
    public void La_nota_avisa_con_cada_tecla_y_guarda_al_salir()
    {
        string? escrito = null, guardado = null;
        var cut = Render<CampoNota>(p => p.Add(c => c.AlEscribir, v => escrito = v).Add(c => c.ValorChanged, v => guardado = v));

        cut.Find("textarea").Input("Conté mal");

        escrito.Should().Be("Conté mal", "un botón que espera la nota se enciende al escribir (T426)");
        guardado.Should().BeNull("el valor llega al salir del campo");
    }
}
