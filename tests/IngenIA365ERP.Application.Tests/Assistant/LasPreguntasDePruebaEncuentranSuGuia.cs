using System.Runtime.CompilerServices;
using FluentAssertions;
using IngenIA365ERP.Application.Assistant.Conocimiento;

namespace IngenIA365ERP.Application.Tests.Assistant;

/// <summary>
/// Feature 041 (FR-080): las preguntas de <c>tests/asistente/preguntas/guias.txt</c> contra la búsqueda del asistente, sin llamar al modelo. El modelo
/// puede buscar con otras palabras y ve el índice completo; esto mide el piso: lo que se encuentra con la pregunta tal como se escribió.
/// </summary>
public class LasPreguntasDePruebaEncuentranSuGuia
{
    private const double Piso = 0.85;

    private static List<(string Pregunta, string[] Guias)> Preguntas([CallerFilePath] string aqui = "")
    {
        var archivo = Path.Combine(Path.GetDirectoryName(aqui)!, "..", "..", "asistente", "preguntas", "guias.txt");
        return File.ReadAllLines(archivo).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|'))
            .Select(p => (p[0].Trim(), p[1].Split(',', StringSplitOptions.TrimEntries))).ToList();
    }

    [Fact]
    public void Las_guias_esperadas_existen()
    {
        var real = BaseDeConocimiento.DelEnsamblado();
        Preguntas().Should().HaveCountGreaterThan(100);
        Preguntas().SelectMany(p => p.Guias).Where(g => real.Abrir(g) is null).Should().BeEmpty("la guía cambió de nombre o se quitó: corrija tests/asistente/preguntas/guias.txt");
    }

    [Fact]
    public void La_busqueda_encuentra_casi_todas()
    {
        var real = BaseDeConocimiento.DelEnsamblado();
        var preguntas = Preguntas();
        var perdidas = preguntas.Where(p => !real.Buscar(p.Pregunta).Any(g => p.Guias.Contains(g.Id)))
            .Select(p => $"{p.Pregunta} -> {string.Join(", ", real.Buscar(p.Pregunta).Select(g => g.Id))}").ToList();
        (1.0 - (double)perdidas.Count / preguntas.Count).Should().BeGreaterThanOrEqualTo(Piso, "no se encontraron:\n" + string.Join("\n", perdidas));
    }
}
