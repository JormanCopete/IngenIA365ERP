using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Entities.Admin;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-21: los tamaños de letra del libro auxiliar viven en la pantalla (que los ofrece y les da su clase) y en el dominio (que admite la
/// preferencia). Uno que sólo esté en la pantalla no se puede guardar.
/// </summary>
public class LosTamanosDeLetraDelLibroAuxiliarSonLosMismos
{
    [Fact]
    public void La_pantalla_ofrece_los_que_admite_la_preferencia_y_cada_uno_tiene_su_estilo()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var fuente = File.ReadAllText(Path.Combine(shared, "Services", "Contabilidad", "LetraDelLibroAuxiliar.cs"));
        Assert.Contains($"\"{UserSettingKeys.LibroAuxiliarTamanoDeLetra}\"", fuente);
        var ofrecidos = Regex.Matches(fuente, @"\((?:""([a-z-]+)""|Normal), ""[^""]+""\)").Select(m => m.Groups[1].Success ? m.Groups[1].Value : "normal").ToHashSet();
        Assert.Equal(UserSettingKeys.ValoresAdmitidos[UserSettingKeys.LibroAuxiliarTamanoDeLetra].Order(), ofrecidos.Order());

        var css = File.ReadAllText(Path.Combine(shared, "wwwroot", "css", "componentes.css"));
        foreach (var tamano in ofrecidos.Where(t => t != "normal")) Assert.Contains($".letra-libro-{tamano} .data-grid", css);
    }
}
