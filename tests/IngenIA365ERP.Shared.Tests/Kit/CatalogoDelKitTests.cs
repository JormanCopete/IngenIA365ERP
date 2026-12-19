using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Configuration;
using CatalogoDelKit = IngenIA365ERP.Shared.Pages.Dev.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T323): el catálogo del kit sólo existe fuera de producción. En producción, o si el host no dijo su ambiente,
/// dice lo mismo que una página que no existe; fuera de producción muestra una sección por componente.
/// </summary>
public class CatalogoDelKitEnProduccionTests : PruebaDelKit
{
    [Fact]
    public void Sin_ambiente_registrado_cuenta_como_produccion_y_no_existe()
    {
        var cut = Render<CatalogoDelKit>();

        cut.Markup.Should().Contain("el contenido que busca no existe");
        cut.FindAll("[data-catalogo]").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("production", true)]
    [InlineData("", true)]
    [InlineData("Staging", false)]
    [InlineData("QA", false)]
    [InlineData("Development", false)]
    public void Solo_produccion_o_un_ambiente_sin_nombre_es_produccion(string nombre, bool esProduccion) =>
        new AmbienteDelProducto(nombre).EsProduccion.Should().Be(esProduccion);
}

public class CatalogoDelKitFueraDeProduccionTests() : PruebaDelKit(s => s.AddAmbienteDelProducto("Staging"))
{
    [Fact]
    public void Muestra_una_seccion_por_componente()
    {
        var cut = Render<CatalogoDelKit>();

        cut.FindAll("[data-catalogo]").Select(s => s.GetAttribute("data-catalogo")).Should().Equal(
            "botones", "texto", "dinero", "fecha", "listas", "casillas", "seleccion", "tabla-detalle", "tabla-datos", "arbol", "informe", "lineas",
            "dialogo", "pestanas");
        cut.Find("[data-catalogo-listo]").GetAttribute("data-catalogo-listo").Should().Be("si");
    }
}
