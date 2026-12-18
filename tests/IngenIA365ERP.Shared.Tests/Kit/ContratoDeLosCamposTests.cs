using AngleSharp.Dom;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T322): el contrato que cumple todo campo del kit, probado sobre cada uno y no sólo sobre el de texto. La
/// ayuda de F1 va en el envoltorio (teclado.js la busca con closest), el error se dice debajo y queda marcado en el control para el
/// lector de pantalla, lo obligatorio también, lo que la pantalla le pone de más llega al control (así sirven <c>data-lector</c> o
/// <c>data-siguiente</c>) y deshabilitado no se puede tocar. Enter, Tab y la selección al entrar los pone teclado.js en toda zona:
/// los campos del kit no toman teclas (lo vigila <c>LosCamposConTeclasPropiasLoDicen</c>) y el catálogo vivo lo recorre en el navegador.
/// </summary>
public class ContratoDeLosCamposTests : PruebaDelKit
{
    private const string Rotulo = "Rótulo del campo";
    private const string Ayuda = "Cómo se usa este campo";
    private const string Error = "Este campo está mal";

    private static readonly string[] NombresDeLosCampos =
    [
        "CampoTexto", "CampoNota", "CampoDinero", "CampoCantidad", "CampoFecha", "RangoDeFechas", "CampoLista", "CampoListaDeLinea", "SelectorDeCatalogo",
        "CampoCasilla", "CampoInterruptor", "CampoDeLectura",
    ];

    public static TheoryData<string> Campos => new(NombresDeLosCampos);

    /// <summary>
    /// El selector de fecha y el de rango escriben su propio <c>aria-invalid</c> según su validación (la fecha mal escrita) y pisan
    /// el del kit. Ahí el error del kit se anuncia igual —<c>role="alert"</c> y <c>aria-describedby</c>— y el campo queda en rojo.
    /// </summary>
    private static readonly HashSet<string> ElMotorDecideAriaInvalid = ["CampoFecha", "RangoDeFechas"];

    [Fact]
    public void La_prueba_cubre_todos_los_campos_del_kit()
    {
        var campos = typeof(CampoDelKitBase).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, Namespace: "IngenIA365ERP.Shared.Components.Kit" } && typeof(CampoDelKitBase).IsAssignableFrom(t))
            .Select(t => t.Name.Split('`')[0]);

        campos.Should().BeEquivalentTo(NombresDeLosCampos, "un campo nuevo del kit entra a esta prueba en el mismo cambio");
    }

    [Theory]
    [MemberData(nameof(Campos))]
    public void La_ayuda_el_error_y_lo_obligatorio_quedan_dichos_y_marcados(string campo)
    {
        var raiz = Pintar(campo, deshabilitado: false);

        raiz.GetAttribute("data-ayuda").Should().Be(Ayuda, "F1 busca la ayuda en el envoltorio");
        raiz.TextContent.Should().Contain(Rotulo);

        var error = raiz.QuerySelector(".kit-campo-error");
        error.Should().NotBeNull("el error se dice debajo del campo");
        error!.TextContent.Should().Be(Error);
        error.GetAttribute("role").Should().Be("alert");
        raiz.ClassList.Should().Contain("kit-con-error");

        if (ElMotorDecideAriaInvalid.Contains(campo))
            raiz.QuerySelectorAll(".e-error").Should().NotBeEmpty("el selector de fecha queda en rojo");
        else
            raiz.QuerySelectorAll("[aria-invalid='true']").Should().NotBeEmpty("el control queda marcado para el lector de pantalla");
        raiz.QuerySelectorAll($"[aria-describedby~='{error.Id}']").Should().NotBeEmpty("el control dice dónde está su error");
        raiz.QuerySelectorAll("[aria-required='true']").Should().NotBeEmpty("lo obligatorio también se marca en el control");
    }

    [Theory]
    [MemberData(nameof(Campos))]
    public void Lo_que_la_pantalla_le_pone_de_mas_llega_al_control(string campo)
    {
        var raiz = Pintar(campo, deshabilitado: false);

        raiz.HasAttribute("data-siguiente").Should().BeFalse("el envoltorio no es el control");
        raiz.QuerySelectorAll("[data-siguiente='#otro-campo']")
            .Should().NotBeEmpty("data-siguiente, data-lector y parientes van al control, no al envoltorio");
    }

    /// <summary>
    /// 036 (hallazgo de la etapa 3): el control se llama como su rótulo. Syncfusion le pone aria-label «datepicker» o «textbox», que
    /// tapaba el rótulo en español; aria-labelledby manda sobre él. La casilla y el interruptor llevan el rótulo al lado, de su motor.
    /// </summary>
    [Theory]
    [MemberData(nameof(Campos))]
    public void El_control_se_llama_como_su_rotulo(string campo)
    {
        var raiz = Pintar(campo, deshabilitado: false);
        if (campo is "CampoCasilla" or "CampoInterruptor")
        {
            raiz.QuerySelectorAll("[aria-labelledby]").Should().BeEmpty("el rótulo al lado no es un rótulo del marco");
            return;
        }

        var rotulo = raiz.QuerySelector("label");
        rotulo.Should().NotBeNull();
        rotulo!.Id.Should().NotBeNullOrEmpty();
        raiz.QuerySelectorAll($"[aria-labelledby='{rotulo.Id}']").Should().ContainSingle("el control lo nombra su rótulo");
    }

    [Theory]
    [MemberData(nameof(Campos))]
    public void Deshabilitado_no_se_puede_tocar(string campo)
    {
        var raiz = Pintar(campo, deshabilitado: true);

        raiz.QuerySelectorAll("[disabled], [aria-disabled='true'], .e-disabled").Should().NotBeEmpty();
    }

    private IElement Pintar(string campo, bool deshabilitado) => campo switch
    {
        "CampoTexto" => Raiz(Render<CampoTexto>(p => Contrato(p, deshabilitado))),
        "CampoNota" => Raiz(Render<CampoNota>(p => Contrato(p, deshabilitado))),
        "CampoDinero" => Raiz(Render<CampoDinero>(p => Contrato(p, deshabilitado))),
        "CampoCantidad" => Raiz(Render<CampoCantidad>(p => Contrato(p, deshabilitado))),
        "CampoFecha" => Raiz(Render<CampoFecha<DateTime?>>(p => Contrato(p, deshabilitado))),
        "RangoDeFechas" => Raiz(Render<RangoDeFechas>(p => Contrato(p, deshabilitado))),
        "CampoLista" => Raiz(Render<CampoLista<OpcionDeLista<int>, int?>>(p => Contrato(p, deshabilitado)
            .Add(c => c.Opciones, new OpcionDeLista<int>[] { new(1, "Uno"), new(2, "Dos") }))),
        "CampoListaDeLinea" => Raiz(Render<CampoListaDeLinea<int?>>(p => Contrato(p, deshabilitado)
            .Add(c => c.Opciones, [new(1, "Uno"), new(2, "Dos")]))),
        "SelectorDeCatalogo" => Raiz(Render<SelectorDeCatalogo<OpcionDeLista<string>, string?>>(p => Contrato(p, deshabilitado)
            .Add(c => c.Buscar, (_, _) => Task.FromResult(Enumerable.Empty<OpcionDeLista<string>>())))),
        "CampoCasilla" => Raiz(Render<CampoCasilla>(p => Contrato(p, deshabilitado))),
        "CampoInterruptor" => Raiz(Render<CampoInterruptor>(p => Contrato(p, deshabilitado))),
        "CampoDeLectura" => Raiz(Render<CampoDeLectura>(p => Contrato(p, deshabilitado))),
        _ => throw new ArgumentOutOfRangeException(nameof(campo), campo, "Campo sin caso en la prueba"),
    };

    private static ComponentParameterCollectionBuilder<T> Contrato<T>(ComponentParameterCollectionBuilder<T> p, bool deshabilitado)
        where T : CampoDelKitBase =>
        p.Add(c => c.Etiqueta, Rotulo)
            .Add(c => c.Ayuda, Ayuda)
            .Add(c => c.Error, Error)
            .Add(c => c.Obligatorio, true)
            .Add(c => c.Deshabilitado, deshabilitado)
            .Add(c => c.Id, "campo-de-prueba")
            .AddUnmatched("data-siguiente", "#otro-campo");

    /// <summary>El envoltorio del campo (<c>.kit-campo</c>); QuerySelector busca sólo adentro de él.</summary>
    private static IElement Raiz<T>(IRenderedComponent<T> cut) where T : IComponent => cut.Find(".kit-campo");
}
