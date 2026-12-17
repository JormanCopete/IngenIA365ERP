using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 022 (T055; FR-001, FR-003): el Enter que avanza de campo (teclado.js) no debe pisar a un campo que maneja sus propias
/// teclas —un buscador que elige con Enter, un lector de códigos, una búsqueda que corre con Enter en keyup—. Todo elemento con
/// <c>@onkeydown</c>, <c>@onkeyup</c> o <c>@onkeypress</c> lo dice con <c>data-enter="propio"</c> (usa Enter) o
/// <c>data-enter="avanza"</c> (tiene teclas propias pero deja avanzar). El JavaScript también mira si el elemento tiene un
/// manejador de Blazor, pero eso es una defensa: la marca es el contrato, y esta prueba impide olvidarla.
/// <para>
/// Feature 036 (etapa 3, T325): reconoce el kit. Sus campos no toman Enter, y lo que una pantalla les ponga de más
/// (<c>@onkeydown</c> con su <c>data-enter</c>) va al control mismo (<c>Otros</c>); las piezas del kit que sí manejan teclas —la
/// fila de <c>LineasDeDocumento</c> y la de <c>TablaDeDetalle</c>— llevan su marca, y esta prueba comprueba que las revisó.
/// </para>
/// </summary>
public class LosCamposConTeclasPropiasLoDicen
{
    private static readonly Regex Manejador = new(@"@onkey(down|up|press)=", RegexOptions.Compiled);
    private static readonly Regex InicioDeEtiqueta = new(@"<[A-Za-z]", RegexOptions.Compiled);

    private static string Shared => Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");

    [Fact]
    public void Todo_elemento_con_teclas_propias_declara_data_enter()
    {
        var shared = Shared;
        var revisados = new HashSet<string>(StringComparer.Ordinal);
        var faltan = new List<string>();
        foreach (var archivo in Directory.EnumerateFiles(shared, "*.razor", SearchOption.AllDirectories))
        {
            if (archivo.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || archivo.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var fuente = File.ReadAllText(archivo);
            foreach (Match m in Manejador.Matches(fuente))
            {
                revisados.Add(Path.GetFileName(archivo));
                // La etiqueta va del último «<letra» antes del manejador hasta el siguiente «<letra» (o 600 caracteres).
                var inicio = InicioDeEtiqueta.Matches(fuente[..m.Index]).LastOrDefault()?.Index ?? 0;
                var siguiente = InicioDeEtiqueta.Match(fuente, m.Index);
                var fin = Math.Min(siguiente.Success ? siguiente.Index : fuente.Length, m.Index + 600);
                if (!fuente[inicio..fin].Contains("data-enter=", StringComparison.Ordinal))
                {
                    var linea = fuente[..m.Index].Count(c => c == '\n') + 1;
                    faltan.Add($"{Path.GetRelativePath(shared, archivo)}:{linea}");
                }
            }
        }

        Assert.True(faltan.Count == 0,
            "Un elemento con @onkeydown/@onkeyup/@onkeypress tiene que decir data-enter=\"propio\" o \"avanza\" (teclado.js): " + string.Join(", ", faltan));
        Assert.True(revisados.IsSupersetOf(["FilaDeDocumento.razor", "TablaDeDetalle.razor"]),
            "La regla no revisó las piezas del kit que manejan teclas (FilaDeDocumento, que es la fila de LineasDeDocumento; TablaDeDetalle): ¿cambió Components/Kit?");
    }

    [Fact]
    public void Los_campos_del_kit_pasan_al_control_lo_que_la_pantalla_les_pone()
    {
        var campo = File.ReadAllText(Path.Combine(Shared, "Components", "Kit", "CampoDelKit.cs"));
        Assert.Contains("CaptureUnmatchedValues = true", campo, StringComparison.Ordinal);
        Assert.Contains("new Dictionary<string, object>(Otros)", campo, StringComparison.Ordinal);
        foreach (var nombre in LasPantallasDeCobroSonAgiles.CamposDelKit())
        {
            var fuente = File.ReadAllText(Path.Combine(Shared, "Components", "Kit", nombre + ".razor"));
            Assert.False(Manejador.IsMatch(fuente), $"{nombre} toma teclas: los campos del kit dejan Enter a teclado.js.");
            Assert.Contains("AtributosDelControl()", fuente, StringComparison.Ordinal);
        }
    }
}
