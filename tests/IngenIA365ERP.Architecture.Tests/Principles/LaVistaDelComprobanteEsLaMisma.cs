using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Accounting;
using IngenIA365ERP.Domain.Entities.Admin;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-21: lo que ofrece la ventana del comprobante (columnas, detalle, tamaños) es lo que admite la preferencia, y cada tamaño tiene su estilo.
/// </summary>
public class LaVistaDelComprobanteEsLaMisma
{
    [Fact]
    public void La_pantalla_ofrece_lo_que_admite_la_preferencia_y_cada_tamano_tiene_su_estilo()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var fuente = File.ReadAllText(Path.Combine(shared, "Services", "Contabilidad", "VistaDeDigitacion.cs"));
        foreach (var clave in new[] { UserSettingKeys.ComprobanteColumnas, UserSettingKeys.ComprobanteDetalle, UserSettingKeys.ComprobanteAnchoDeCampos,
                     UserSettingKeys.ComprobanteTamanoDeLetra, UserSettingKeys.ComprobanteTamanoDeBotones })
            Assert.Contains($"\"{clave}\"", fuente);
        foreach (var codigo in VistaDeDigitacion.Columnas.Concat(VistaDeDigitacion.ModosDeDetalle).Concat(VistaDeDigitacion.Tamanos))
            Assert.Contains($"\"{codigo}\"", fuente);
        Assert.Equal(VistaDeDigitacion.Tamanos.Count, Regex.Matches(fuente.Split("Tamanos =")[1].Split("];")[0], @"\((?:""[a-z-]+""|Normal), ").Count);

        var css = File.ReadAllText(Path.Combine(shared, "wwwroot", "css", "componentes.css"));
        foreach (var tamano in VistaDeDigitacion.Tamanos.Where(t => t != "normal"))
            foreach (var que in new[] { "campos", "letra", "botones" }) Assert.Contains($".{que}-{tamano} ", css);
    }
}
