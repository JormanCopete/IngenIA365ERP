using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Platform;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (T400): las ventanas del interruptor viven en dos sitios —el catálogo cerrado del dominio, que valida la preferencia del
/// usuario y el parámetro de la cooperativa, y el de la pantalla (Shared), por el que cada ventana pregunta y que pinta las casillas de
/// Preferencias—. Tienen que ser los mismos códigos: uno que sólo esté en la pantalla no se puede encender, y uno que sólo esté en el
/// dominio no lo pregunta nadie. Molde: <see cref="LasColumnasDeComprobantesSonLasMismas"/>.
/// </summary>
public class LasVentanasNuevasSonLasMismas
{
    private static readonly Regex Codigo = new(@"new\(""([a-z-]+)"",", RegexOptions.Compiled);

    [Fact]
    public void La_pantalla_y_el_dominio_tienen_los_mismos_codigos_en_el_mismo_orden()
    {
        var root = RepoPath.FindRepoRoot();
        var archivo = Path.Combine(root, "src", "Presentation", "IngenIA365ERP.Shared", "Services", "Interfaz", "VentanasNuevas.cs");
        var deLaPantalla = Codigo.Matches(File.ReadAllText(archivo)).Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(deLaPantalla);
        Assert.Equal(VentanasNuevas.Todas.Select(v => v.Codigo).ToList(), deLaPantalla);
    }
}
