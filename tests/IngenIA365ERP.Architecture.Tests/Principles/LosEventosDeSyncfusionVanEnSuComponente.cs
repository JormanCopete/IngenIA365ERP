using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Los eventos de <c>SfGrid</c> y <c>SfTreeGrid</c> (RowSelected, OnActionBegin…) no son
/// parámetros del componente: van en <c>&lt;GridEvents&gt;</c> / <c>&lt;TreeGridEvents&gt;</c>.
/// Escritos como atributo del grid compilan igual —el componente captura los atributos que no
/// conoce y los pinta en el HTML— y el evento nunca se dispara. Así estuvo el plan de cuentas de
/// la feature 009: la fila no elegía nada y «Nueva auxiliar» nunca se habilitaba. Es una prueba
/// sobre el fuente porque ninguna de unidad ve un atributo HTML muerto.
/// <para>
/// Feature 036 (etapa 3, T325): reconoce el kit. <c>TablaDeDatos</c> y <c>ArbolDeDatos</c> no aceptan atributos que no conocen: un
/// evento de Syncfusion escrito en ellos no se calla, revienta al abrir la pantalla. Lo que va es su <c>AlElegir</c> o su
/// <c>AlAbrir</c>. Y el kit mismo tiene que llevar sus eventos dentro de <c>GridEvents</c>/<c>TreeGridEvents</c>, o sus
/// <c>AlElegir</c> no se dispararían en ninguna pantalla.
/// </para>
/// </summary>
public class LosEventosDeSyncfusionVanEnSuComponente
{
    private static readonly string[] Eventos =
    [
        "RowSelected", "RowSelecting", "RowDeselected", "RowDeselecting", "OnRecordClick", "OnRecordDoubleClick",
        "OnActionBegin", "OnActionComplete", "OnActionFailure", "RowDataBound", "QueryCellInfo", "DataBound",
        "OnToolbarClick", "OnLoad", "Created", "Destroyed", "OnCellSave", "OnBeginEdit", "CellSaved", "RowUpdated",
        "Expanded", "Expanding", "Collapsed", "Collapsing",
    ];

    /// <summary>La etiqueta de apertura completa del grid, con todos sus atributos (puede ocupar varias líneas).</summary>
    private static readonly Regex Etiqueta = new(@"<(?:Sf(?:Tree)?Grid|TablaDeDatos|ArbolDeDatos)\b[^>]*>", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Atributo = new(@"\s(" + string.Join("|", Eventos) + @")\s*=", RegexOptions.Compiled);

    [Fact]
    public void Ningun_grid_lleva_un_evento_como_atributo_directo()
    {
        var raiz = RepoPath.FindRepoRoot();
        var infractores = new List<string>();
        foreach (var archivo in Directory.EnumerateFiles(Path.Combine(raiz, "src"), "*.razor", SearchOption.AllDirectories))
        {
            var contenido = File.ReadAllText(archivo);
            foreach (Match etiqueta in Etiqueta.Matches(contenido))
            {
                var evento = Atributo.Match(etiqueta.Value);
                if (evento.Success)
                    infractores.Add($"{Path.GetRelativePath(raiz, archivo)}: {evento.Groups[1].Value} en {etiqueta.Value[..Math.Min(60, etiqueta.Value.Length)]}…");
            }
        }

        Assert.True(infractores.Count == 0,
            "Eventos de Syncfusion escritos como atributo del grid (no se disparan nunca): " +
            "van en <GridEvents TValue=…> o <TreeGridEvents TValue=…> dentro del grid; en TablaDeDatos y ArbolDeDatos, AlElegir o AlAbrir.\n  " +
            string.Join("\n  ", infractores));
    }

    [Theory]
    [InlineData("TablaDeDatos.razor", "<GridEvents", "RowSelected=", "OnRecordDoubleClick=")]
    [InlineData("ArbolDeDatos.razor", "<TreeGridEvents", "RowSelected=", "OnRecordDoubleClick=")]
    public void El_kit_lleva_sus_eventos_dentro_de_su_componente(string archivo, string contenedor, params string[] eventos)
    {
        var fuente = File.ReadAllText(Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Components", "Kit", archivo));
        var inicio = fuente.IndexOf(contenedor, StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"{archivo} no tiene {contenedor}: sus AlElegir y AlAbrir no se dispararían.");
        var bloque = fuente[inicio..fuente.IndexOf("/>", inicio, StringComparison.Ordinal)];
        foreach (var evento in eventos) Assert.Contains(evento, bloque, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<TablaDeDatos Filas=\"@_filas\" RowSelected=\"@Abrir\">", true)]
    [InlineData("<ArbolDeDatos Filas=\"@_cuentas\" Id=\"Id\" Padre=\"PadreId\" OnRecordDoubleClick=\"@Abrir\">", true)]
    [InlineData("<TablaDeDatos Filas=\"@_filas\" AlElegir=\"@Abrir\">", false)]
    public void Reconoce_las_tablas_del_kit(string etiqueta, bool infringe) =>
        Assert.Equal(infringe, Etiqueta.Matches(etiqueta).Any(m => Atributo.IsMatch(m.Value)));
}
