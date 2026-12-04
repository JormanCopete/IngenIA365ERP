using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 035 (T040; plan, «Guardas de arquitectura»): el orquestador de las notas de ajuste de cartera (<c>Application/AjustesDeCartera</c>) vive fuera de los
/// módulos y sólo escribe sus tres tablas (<c>AJU_AdjustmentNotes</c>, <c>…NoteLines</c>, <c>…Reasons</c>). Lo de Cartera, Captaciones y Recaudo lo hace por
/// sus contratos y puertos (<c>IAjustesEnRecaudo</c>, el contrato de obligaciones y el de cuentas), y el comprobante por <c>AccountingPoster</c>: si el
/// orquestador agregara o cambiara una fila de un módulo, se saltaría sus reglas, su libro y su auditoría.
/// </summary>
public class LasNotasDeAjusteNoEscribenTablasDeLosModulos
{
    private static readonly string[] Carpetas = ["Core/IngenIA365ERP.Application/AjustesDeCartera"];

    private static readonly HashSet<string> Propias = ["AdjustmentNotes", "AdjustmentNoteLines", "AdjustmentReasons"];

    private static readonly Regex EscribeUnConjunto =
        new(@"\b(?:db|_db|contexto)\s*\.\s*(?<conjunto>\w+)\s*\.\s*(?:Add|AddRange|Update|UpdateRange|Attach|AttachRange|Remove|RemoveRange)\s*\(", RegexOptions.Compiled);

    private static readonly (Regex Patron, string Que)[] Prohibidos =
    [
        (new Regex(@"\bSet<[^>]+>\s*\(\s*\)\s*\.\s*(Add|AddRange|Update|UpdateRange|Attach|Remove|RemoveRange)\s*\(", RegexOptions.Compiled), "escribe por Set<>"),
        (new Regex(@"\.\s*(ExecuteUpdate|ExecuteDelete)(Async)?\s*\(", RegexOptions.Compiled), "actualiza o borra en bloque"),
        (new Regex(@"\bnew\s+(AccountingDocument|JournalEntry)\s*[({]", RegexOptions.Compiled), "arma un comprobante fuera de AccountingPoster"),
    ];

    [Fact]
    public void El_orquestador_solo_agrega_o_cambia_sus_propias_tablas()
    {
        var root = RepoPath.FindRepoRoot();
        var archivos = ReglaSobreFuente.ArchivosEn(Carpetas).ToList();
        Assert.Contains(archivos, a => a.Replace('\\', '/').EndsWith("AjustesDeCartera/AplicacionDeNotaDeAjuste.cs", StringComparison.Ordinal));

        var ajenas = archivos
            .SelectMany(a => EscribeUnConjunto.Matches(FuenteSinComentarios.Leer(a)).Select(m => (Archivo: a, Conjunto: m.Groups["conjunto"].Value)))
            .Where(x => !Propias.Contains(x.Conjunto))
            .Select(x => $"{ReglaSobreFuente.Relativo(root, x.Archivo)}: escribe {x.Conjunto}")
            .ToList();
        ReglaSobreFuente.SinInfracciones(ajenas, "La nota de ajuste escribe una tabla de un módulo (use su contrato o su puerto)");

        var infracciones = ReglaSobreFuente.Infracciones(archivos, Prohibidos, _ => false).ToList();
        ReglaSobreFuente.SinInfracciones(infracciones, "La nota de ajuste escribe por un costado");
    }
}
