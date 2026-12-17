using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Lending.PersonStatement;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-11-13: las columnas del estado de cuenta viven en dos sitios —el catálogo cerrado del dominio, que valida la preferencia del usuario, y el
/// de la pantalla (Shared), que pinta cada valor—. Tienen que ser los mismos códigos: uno que sólo esté en la pantalla no se puede guardar, y uno
/// que sólo esté en el dominio no se ve.
/// </summary>
public class LasColumnasDelEstadoDeCuentaSonLasMismas
{
    private static readonly Regex Codigo = new(@"new\(""([a-zA-Z]+)"",", RegexOptions.Compiled);

    [Fact]
    public void La_pantalla_y_el_dominio_tienen_los_mismos_codigos_en_el_mismo_orden()
    {
        var root = RepoPath.FindRepoRoot();
        var archivo = Path.Combine(root, "src", "Presentation", "IngenIA365ERP.Shared", "Services", "Cartera", "EstadoDeCuentaDeLaPersonaClient.cs");
        var texto = File.ReadAllText(archivo);
        var catalogo = texto[texto.IndexOf("public static class ColumnasDelEstadoDeCuenta", StringComparison.Ordinal)..];
        var deLaPantalla = Codigo.Matches(catalogo).Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).ToList(), deLaPantalla);
    }

    /// <summary>2026-12-17: los anchos con que la pantalla dice qué cabe en la hoja son los del dominio, que es quien decide al generar el archivo.</summary>
    [Fact]
    public void La_pantalla_y_el_dominio_miden_igual_la_hoja()
    {
        Assert.Equal(ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).Order(), HojaDelEstadoDeCuenta.Anchos.Keys.Order());

        var texto = File.ReadAllText(Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared", "Services", "Cartera",
            "EstadoDeCuentaDeLaPersonaClient.cs"));
        var hoja = texto[texto.IndexOf("public static class HojaDelEstadoDeCuenta", StringComparison.Ordinal)..];
        var anchos = Regex.Matches(hoja, @"\[""([a-zA-Z]+)""\] = (\d+)").ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value));
        Assert.Equal(HojaDelEstadoDeCuenta.Anchos.OrderBy(a => a.Key), anchos.OrderBy(a => a.Key));
        Assert.Contains($"AnchoVertical = {HojaDelEstadoDeCuenta.AnchoVertical};", hoja);
        Assert.Contains($"AnchoHorizontal = {HojaDelEstadoDeCuenta.AnchoHorizontal};", hoja);
        Assert.Contains("[" + string.Join(", ", HojaDelEstadoDeCuenta.PorDefecto.Select(c => $"\"{c}\"")) + "]", hoja);
    }
}
