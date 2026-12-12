using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (etapa 2, T223): una pantalla no elige anchos, altos, tamaños de página ni estilos: los pone el estándar. Al medir
/// había 30 anchos de diálogo distintos, 19 combinaciones de estilo de botón y 38 tamaños de página escritos pantalla por pantalla,
/// y por eso dos ventanas del mismo tipo no se veían iguales.
///
/// <para>
/// Qué cuenta, según <c>tools/scripts/estandar-de-interfaz.json</c>: <c>Width=</c>, <c>Height=</c>, <c>PageSize=</c>,
/// <c>style=</c> y <c>CssClass=</c> escritos en la pantalla. <b>No cuentan las medidas del propio estándar</b>, que las pantallas
/// de antes del kit escriben a mano sobre el componente de Syncfusion: los cinco anchos de diálogo (<c>560px</c>, <c>720px</c>,
/// <c>900px</c>, <c>1100px</c>, <c>100%</c>) y las variantes de botón (<c>e-primary</c>, <c>e-outline</c>, <c>e-danger</c>,
/// <c>e-flat</c>, con <c>e-small</c>). Con el kit (etapa 3) esas medidas las ponen <c>Dialogo</c> (<c>Tamano</c>) y <c>Boton</c>
/// (<c>Variante</c>), y quien escriba <c>SfDialog</c> o <c>SfButton</c> directo cae en <c>LasPantallasUsanElKit</c>. La clase <c>class="…"</c> de un elemento de maquetación
/// (<c>.pagina</c>, <c>.toolbar</c>…) no es una medida: sale de <c>componentes.css</c>.
/// </para>
///
/// <para>
/// La lista de pendientes (<c>Pendientes/LasMedidasLasPoneElKit.txt</c>) sólo se encoge: ver
/// <see cref="EstandarDeInterfaz.Comprobar"/>.
/// </para>
/// </summary>
public class LasMedidasLasPoneElKit
{
    private const string Regla = nameof(LasMedidasLasPoneElKit);

    [Fact]
    public void Ninguna_pantalla_suma_anchos_tamanos_de_pagina_ni_estilos_propios()
    {
        var hallazgos = EstandarDeInterfaz.Pantallas
            .Select(p => (p.Ruta, Hallazgos: EstandarDeInterfaz.DeMedidas(p)))
            .Where(x => x.Hallazgos.Count > 0)
            .ToDictionary(x => x.Ruta, x => x.Hallazgos, StringComparer.Ordinal);

        var problemas = EstandarDeInterfaz.Comprobar(
            Regla,
            "pantallas que escriben anchos, altos, tamaños de página o estilos fuera de los del estándar.",
            "medida(s) propia(s)",
            hallazgos.ToDictionary(x => x.Key, x => x.Value.Count, StringComparer.Ordinal),
            ruta => EstandarDeInterfaz.Muestra(hallazgos[ruta]));

        Assert.True(problemas.Count == 0, EstandarDeInterfaz.Mensaje(Regla, problemas));
    }

    [Theory]
    [InlineData("<SfDialog Width=\"520px\" IsModal=\"true\">", 1)]
    [InlineData("<GridColumn Field=\"Nombre\" Width=\"120\" />", 1)]
    [InlineData("<SfGrid Height=\"400\" AllowPaging=\"true\"><GridPageSettings PageSize=\"25\" /></SfGrid>", 2)]
    [InlineData("<div style=\"margin-top: 8px\">", 1)]
    [InlineData("<SfButton CssClass=\"e-success\">Aprobar</SfButton>", 1)]
    [InlineData("<SfButton CssClass=\"@(_pestana == 1 ? \"e-primary\" : \"e-flat\")\">Uno</SfButton>", 1)]
    // Lo que no cuenta: las medidas del estándar, las clases de maquetación y lo que sólo se parece.
    [InlineData("<SfDialog Width=\"560px\"> <SfDialog Width=\"720px\"> <SfDialog Width=\"900px\"> <SfDialog Width=\"1100px\"> <SfGrid Width=\"100%\">", 0)]
    [InlineData("<SfButton CssClass=\"e-primary\"> <SfButton CssClass=\"e-flat e-small\"> <SfButton CssClass=\"e-outline e-danger\">", 0)]
    [InlineData("<div class=\"toolbar\"> <label class=\"campo-check\"> <span data-style=\"x\"> <X MaxWidth=\"3\" MinHeight=\"2\" />", 0)]
    [InlineData("@* Width=\"520px\" *@ <!-- style=\"x\" -->", 0)]
    public void El_contador_distingue_las_medidas_propias_de_las_del_estandar(string fuente, int esperadas)
    {
        var pantalla = new EstandarDeInterfaz.Pantalla("src/Presentation/IngenIA365ERP.Shared/Pages/Prueba/Ejemplo.razor", EstandarDeInterfaz.Lineas(fuente));
        Assert.Equal(esperadas, EstandarDeInterfaz.DeMedidas(pantalla).Count);
    }
}
