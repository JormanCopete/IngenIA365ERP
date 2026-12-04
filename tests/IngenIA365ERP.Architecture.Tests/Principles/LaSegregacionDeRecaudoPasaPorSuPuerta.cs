using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 031 (FR-003): toda comprobación de «otra persona» de Recaudo pasa por <c>SegregacionDeRecaudo</c>, que es donde rige
/// <c>RCD/Caja.UnaPersonaHaceTodo</c>. En <c>Application/Receipts</c> nadie compara personas con <c>PersonasDeLosUsuarios</c> por su cuenta, salvo la propia
/// puerta y la fuente del motor (<c>FuenteDeAprobacionDeRecaudo</c>, que también lee el parámetro). Así un cambio de la regla no se queda a mitad.
/// </summary>
public class LaSegregacionDeRecaudoPasaPorSuPuerta
{
    private static readonly string[] Permitidos = ["SegregacionDeRecaudo.cs", "FuenteDeAprobacionDeRecaudo.cs"];

    private static readonly Regex ComparacionDirecta = new(@"\bpersonas\.(MismaPersonaAsync|AlgunaEsLaMismaAsync)\b", RegexOptions.Compiled);

    [Fact]
    public void Recaudo_compara_personas_solo_por_SegregacionDeRecaudo()
    {
        var root = RepoPath.FindRepoRoot();
        var ruta = Path.Combine(root, "src", "Core", "IngenIA365ERP.Application", "Receipts");
        Assert.True(Directory.Exists(ruta), "No existe src/Core/IngenIA365ERP.Application/Receipts: si se movió, actualizá la regla.");

        var infractores = Directory.EnumerateFiles(ruta, "*.cs", SearchOption.AllDirectories)
            .Where(a => !Permitidos.Contains(Path.GetFileName(a)))
            .Where(a => ComparacionDirecta.IsMatch(FuenteSinComentarios.Leer(a)))
            .Select(a => Path.GetRelativePath(root, a))
            .ToList();

        Assert.True(infractores.Count == 0,
            "Recaudo compara personas fuera de SegregacionDeRecaudo (usá ImpideAsync/EvaluarAsync, o MismaPersonaAsync si la regla no admite una sola persona):\n"
            + string.Join("\n", infractores));
    }
}
