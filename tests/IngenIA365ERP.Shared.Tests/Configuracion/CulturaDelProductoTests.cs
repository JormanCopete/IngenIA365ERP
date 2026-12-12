using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using FluentAssertions;
using IngenIA365ERP.Shared.Configuration;
using Syncfusion.Blazor;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Configuracion;

/// <summary>
/// Feature 036 (etapa 3, T300): el formato colombiano y los textos de Syncfusion en español no dependen del navegador. Fija el formato
/// de la cultura, que cada texto traducido corresponda a una clave que Syncfusion de verdad pide (con sus mismos marcadores), y que
/// estén traducidas todas las claves de los componentes que usa la aplicación: si una versión nueva de Syncfusion trae una clave
/// nueva, esta prueba lo dice en vez de que aparezca un texto en inglés.
/// </summary>
public class CulturaDelProductoTests
{
    /// <summary>Los componentes de Syncfusion que usa la aplicación, por el prefijo de sus claves (el árbol usa las de la grilla).</summary>
    private static readonly string[] PrefijosEnUso =
    [
        "Grid_", "Pager_", "DatePicker_", "DateRangePicker_", "Calendar_", "DropDownList_", "ComboBox_", "MultiSelect_",
        "Dialog_", "Tab_", "Toast_", "NumericTextBox_", "Date_", "Time_",
    ];

    private static readonly Regex Marcador = new(@"\$\{\w+\}|\{\d+\}", RegexOptions.CultureInvariant);

    [Fact]
    public void La_cultura_es_la_de_Colombia()
    {
        var cultura = CulturaDelProducto.Cultura;

        cultura.Name.Should().Be("es-CO");
        cultura.IsReadOnly.Should().BeTrue();
        1234567.5m.ToString("N2", cultura).Should().Be("1.234.567,50");
        new DateTime(2026, 12, 31).ToString("d", cultura).Should().Be("31/12/2026");
    }

    [Fact]
    public void Cada_texto_traducido_es_una_clave_de_Syncfusion_con_sus_mismos_marcadores()
    {
        var propios = Textos(new ResourceManager(TextosDeSyncfusion.Recurso, typeof(TextosDeSyncfusion).Assembly));
        var deSyncfusion = TextosDeSyncfusionOriginales();

        propios.Should().HaveCountGreaterThan(150, "el archivo de traducciones tiene que haberse leído");
        foreach (var (clave, texto) in propios)
        {
            deSyncfusion.Should().ContainKey(clave, "una clave que Syncfusion no pide no sirve de nada");
            Marcadores(texto).Should().Equal(Marcadores(deSyncfusion[clave]), $"«{clave}» tiene que conservar sus marcadores");
        }
    }

    [Fact]
    public void Estan_traducidas_todas_las_claves_de_los_componentes_que_usa_la_aplicacion()
    {
        var faltan = TextosDeSyncfusionOriginales().Keys
            .Where(c => PrefijosEnUso.Any(p => c.StartsWith(p, StringComparison.Ordinal)))
            .Where(c => TextosDeSyncfusion.EnEspanol(c) is null)
            .Order(StringComparer.Ordinal)
            .ToList();

        faltan.Should().BeEmpty("cada clave sin traducir sale en inglés: agréguela a Configuration/TextosDeSyncfusion.resx");
    }

    [Fact]
    public void El_localizador_responde_en_espanol_y_cae_al_texto_de_Syncfusion_si_falta()
    {
        ISyncfusionStringLocalizer textos = new TextosDeSyncfusion();

        textos.GetText("Grid_EmptyRecord").Should().Be("No hay registros para mostrar");
        textos.GetText("Pager_CurrentPageInfo").Should().Be("{0} de {1} páginas");
        textos.GetText("Calendar_Today").Should().Be("Hoy");
        // Una clave de un componente que la aplicación no usa: sale en inglés, nunca vacía.
        textos.GetText("Spreadsheet_Cut").Should().Be(TextosDeSyncfusion.EnIngles("Spreadsheet_Cut")).And.NotBeNullOrEmpty();
    }

    private static Dictionary<string, string> TextosDeSyncfusionOriginales() =>
        Textos(new ResourceManager("Syncfusion.Blazor.Core.SfResources", typeof(SfBaseComponent).Assembly));

    private static Dictionary<string, string> Textos(ResourceManager recursos)
    {
        var conjunto = recursos.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        return conjunto.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => e.Value?.ToString() ?? "", StringComparer.Ordinal);
    }

    private static List<string> Marcadores(string texto) => Marcador.Matches(texto).Select(m => m.Value).Order(StringComparer.Ordinal).ToList();
}
