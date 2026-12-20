using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using IngenIA365ERP.Domain.Accounting;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 037: los agrupamientos, los niveles de detalle y las columnas del «Auxiliar por usuario y módulo» viven en dos sitios: el catálogo
/// del dominio, que valida la consulta y las vistas guardadas, y la copia de la pantalla (Shared), que pinta las listas. Un código que sólo
/// esté en la pantalla haría fallar la consulta, y uno que sólo esté en el dominio no se podría elegir. Molde:
/// <see cref="LasColumnasDelLibroAuxiliarSonLasMismas"/>.
/// </summary>
public class LosCatalogosDelAuxiliarSonLosMismos
{
    private static readonly Regex Opcion = new(@"new\(""([a-zA-Z]+)"", ""([^""]+)""\)", RegexOptions.Compiled);

    [Fact]
    public void La_pantalla_y_el_dominio_tienen_las_mismas_opciones_en_el_mismo_orden()
    {
        var root = RepoPath.FindRepoRoot();
        var archivo = Path.Combine(root, "src", "Presentation", "IngenIA365ERP.Shared", "Services", "Contabilidad", "ConsultaDelAuxiliar.cs");
        var deLaPantalla = Opcion.Matches(File.ReadAllText(archivo)).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

        var delDominio = AuxiliarPorUsuario.Agrupamientos.Concat(AuxiliarPorUsuario.Detalles).Concat(AuxiliarPorUsuario.Columnas)
            .Select(o => (o.Codigo, o.Nombre)).ToList();
        Assert.True(deLaPantalla.Count > 0, "No se encontraron las opciones de la pantalla: ¿cambió el archivo?");
        Assert.Equal(delDominio, deLaPantalla);
    }
}
