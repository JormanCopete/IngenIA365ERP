using System.Text.RegularExpressions;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// <c>--acento-texto</c> es la letra que va <b>sobre</b> el acento (blanca), no la del color del acento. En una regla sin ese fondo la letra no se
/// ve: así estuvieron el número de la línea activa del comprobante, los botones ≡ y el encabezado por el que se ordena una lista (2026-12-22).
/// Para una letra que resalta sobre fondo claro está <c>--texto-enlace</c>.
/// </summary>
public class LaLetraDelAcentoVaSobreElAcento
{
    private static readonly Regex Regla = new(@"(?<selector>[^{}]+)\{(?<cuerpo>[^{}]*)\}", RegexOptions.Compiled);
    private static readonly Regex LetraDelAcento = new(@"(?<![\w-])color:\s*var\(--acento-texto\)", RegexOptions.Compiled);
    private static readonly Regex FondoDeAcento = new(@"(?<![\w-])background(-color)?:\s*var\(--acento\)", RegexOptions.Compiled);

    [Theory]
    [InlineData("app.css")]
    [InlineData("componentes.css")]
    public void Toda_regla_con_la_letra_del_acento_pone_el_fondo_de_acento(string archivo)
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(Raiz(), "src", "Presentation", "IngenIA365ERP.Shared", "wwwroot", "css", archivo)), @"/\*.*?\*/", "", RegexOptions.Singleline);
        var reglas = Regla.Matches(css).Where(m => LetraDelAcento.IsMatch(m.Groups["cuerpo"].Value)).ToList();

        Assert.True(reglas.Count > 0, "Ninguna regla usa --acento-texto: la prueba dejó de mirar lo que debe.");
        var sinFondo = reglas.Where(m => !FondoDeAcento.IsMatch(m.Groups["cuerpo"].Value)).Select(m => m.Groups["selector"].Value.Trim()).ToList();
        Assert.True(sinFondo.Count == 0, "Letra blanca sobre blanco (use --texto-enlace o --texto-primario): " + string.Join(" · ", sinFondo));
    }

    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "IngenIA365ERP.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }
}
