using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-21 (decisión del dueño): todo valor se escribe «1,234,567.89», en las pantallas, los mensajes, los PDF, el Word y los correos. El formato
/// sale de un solo sitio en el servidor (<c>FormatoDelProducto</c>) y uno en la pantalla (<c>CulturaDelProducto</c>); que sean iguales lo prueba
/// <c>FormatoDelProductoTests</c>. Quien arme «es-CO» por su cuenta vuelve a escribir «1.234.567,89».
/// </summary>
public class ElFormatoDeLosValoresEsUno
{
    private static readonly Regex OtraCultura = new(@"(GetCultureInfo\(|CultureInfo\(|CultureInfo\s+\w+\s*=\s*new\()\s*""es", RegexOptions.Compiled);

    /// <summary>Los que lo definen, y el que lee archivos de novedades en los dos formatos.</summary>
    private static readonly string[] Permitidos = ["FormatoDelProducto.cs", "CulturaDelProducto.Formato.cs", "CsvNoveltyFileParser.cs"];

    [Fact]
    public void Nadie_arma_su_propia_cultura()
    {
        var raiz = RepoPath.FindRepoRoot();
        var separador = Path.DirectorySeparatorChar;
        var fuentes = Directory.EnumerateFiles(Path.Combine(raiz, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{separador}obj{separador}") && !f.Contains($"{separador}bin{separador}"))
            .ToList();
        Assert.True(fuentes.Count > 1000, "No se encontraron las fuentes: la prueba no estaría mirando nada.");

        var culpables = fuentes.Where(f => !Permitidos.Contains(Path.GetFileName(f)) && OtraCultura.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(raiz, f)).ToList();
        Assert.True(culpables.Count == 0,
            "Use FormatoDelProducto.Cultura (servidor) o CulturaDelProducto.Cultura (pantalla): " + string.Join(", ", culpables));
    }
}
