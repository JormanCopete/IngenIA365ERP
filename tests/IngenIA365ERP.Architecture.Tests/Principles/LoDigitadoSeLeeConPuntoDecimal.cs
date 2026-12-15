using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal en lo que se digita. La cultura de la aplicación es es-CO,
/// donde el punto separa los miles: un <c>decimal.TryParse(texto, out …)</c> sin cultura lee «1500.50» como 150050. Lo digitado se lee con
/// <c>LecturaDeValor</c> o, si viene de un campo del navegador, diciendo <c>CultureInfo.InvariantCulture</c>.
/// </summary>
public class LoDigitadoSeLeeConPuntoDecimal
{
    private static readonly Regex Lectura = new(@"\bdecimal\.(?:Try)?Parse\((?<args>[^;{}]*)", RegexOptions.Compiled);

    [Fact]
    public void Ningun_decimal_se_lee_con_la_cultura_de_la_aplicacion()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var archivos = Directory.EnumerateFiles(shared, "*.*", SearchOption.AllDirectories)
            .Where(a => a.EndsWith(".razor", StringComparison.Ordinal) || a.EndsWith(".cs", StringComparison.Ordinal))
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        var lecturas = archivos.SelectMany(a => Lectura.Matches(File.ReadAllText(a)).Select(m => (Archivo: Path.GetRelativePath(shared, a), Texto: m.Value))).ToList();

        Assert.True(lecturas.Count > 5, "No se encontraron lecturas de decimales: la prueba no estaría mirando nada.");
        // Se admite la segunda lectura del presupuesto, que sólo corre si la primera, con punto decimal, no entendió.
        var sinCultura = lecturas.Where(l => !l.Texto.Contains("InvariantCulture") && !l.Texto.Contains(", Cultura,")).Select(l => $"{l.Archivo}: {l.Texto}").ToList();
        Assert.True(sinCultura.Count == 0, "Diga CultureInfo.InvariantCulture (o use LecturaDeValor): sin cultura, «1500.50» se lee como 150050. " + string.Join(" | ", sinCultura));
    }
}
