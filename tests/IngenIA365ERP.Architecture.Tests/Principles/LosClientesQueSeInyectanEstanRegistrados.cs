using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Todo cliente tipado que una pantalla o un componente pide con <c>@inject</c> está registrado para los dos hosts web: en el
/// <c>Program.cs</c> de cada uno o en un registro común de <c>Shared</c>. Un cliente sin registrar compila y ninguna prueba de unidad
/// lo nota: la pantalla simplemente no abre. Así salieron las seis de <c>/canal</c> (feature 021), sin <c>CanalAdminClient</c>. <c>HttpClient</c> no cuenta: cada host lo arma a su manera.
/// </summary>
public class LosClientesQueSeInyectanEstanRegistrados
{
    private static readonly Regex Inyeccion = new(@"^\s*@inject\s+(?:[\w.]+\.)?((?!HttpClient\b)\w+Client)\s+\w+", RegexOptions.Multiline);
    private static readonly Regex Registro = new(@"\bAdd(?:Scoped|Singleton|Transient|HttpClient)<(?:[^<>]*[.,\s])?(\w+Client)>");

    [Theory]
    [InlineData("IngenIA365ERP.Web")]
    [InlineData("IngenIA365ERP.Web.Client")]
    public void Cada_cliente_inyectado_tiene_registro(string host)
    {
        var presentacion = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation");
        var compartido = Path.Combine(presentacion, "IngenIA365ERP.Shared") + Path.DirectorySeparatorChar;

        var registrados = RepoPath.ProductionCSharpFiles()
            .Where(f => f.StartsWith(compartido, StringComparison.OrdinalIgnoreCase))
            .Append(Path.Combine(presentacion, host, "Program.cs"))
            .SelectMany(f => Registro.Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var inyectados = RepoPath.ProductionRazorFiles()
            .Where(f => f.StartsWith(compartido, StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => Inyeccion.Matches(File.ReadAllText(f)).Select(m => (Cliente: m.Groups[1].Value, Archivo: Path.GetFileName(f))))
            .ToList();

        Assert.NotEmpty(inyectados);
        var faltan = inyectados.Where(i => !registrados.Contains(i.Cliente))
            .GroupBy(i => i.Cliente)
            .Select(g => $"{g.Key} (lo pide {string.Join(", ", g.Select(i => i.Archivo).Distinct())})")
            .ToList();

        Assert.True(faltan.Count == 0,
            $"Clientes sin registrar en {host}: la pantalla que los pide no abre. Regístralos en un registro común de Shared "
            + $"(como RegistroDeClientesDeTransporte) o en el Program.cs de los dos hosts:\n{string.Join("\n", faltan)}");
    }
}
