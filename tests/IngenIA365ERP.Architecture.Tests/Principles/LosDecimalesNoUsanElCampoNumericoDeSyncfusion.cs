using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 036 (decisión del dueño, 2026-12-15: «todas deberían leer el punto como decimal»): un valor con decimales no se digita en
/// <c>SfNumericTextBox</c>, que en español se salta el punto: «1.5» queda en 15, sin aviso. Va en <c>CampoDinero</c> o <c>CampoCantidad</c>.
/// Los enteros (días, meses, dígito de verificación) pueden
/// seguir en el campo de Syncfusion: no tienen decimales que perder.
/// <para>
/// Lo que queda está en <see cref="Pendientes"/>, por archivo y con su cuenta exacta: pasan en el PR que sigue. La lista sólo encoge.
/// </para>
/// <para>
/// Un campo del kit conserva el valor anterior cuando no entiende lo escrito. <c>valores.js</c> detiene las teclas y los clics; como segunda
/// barrera va dentro de <c>ValoresDelFormulario</c>, y la pantalla
/// le pregunta <c>FaltaCorregirAsync</c>. La prueba ve que el campo esté adentro y que la pregunta exista; que se haga antes de guardar lo
/// comprueban los recorridos. Los que van sueltos están en <see cref="Sueltos"/>, con su razón.
/// </para>
/// </summary>
public class LosDecimalesNoUsanElCampoNumericoDeSyncfusion
{
    private static readonly Regex Campo = new(@"<SfNumericTextBox\b(?:[^>""]|""[^""]*"")*>", RegexOptions.Compiled);
    private static readonly Regex Tipo = new(@"\bTValue\s*=\s*""([^""]+)""", RegexOptions.Compiled);
    private static readonly HashSet<string> Enteros = ["int", "int?", "short", "short?", "long", "long?", "byte", "byte?"];

    private const string ElResto = "pasa con el PR del resto de los módulos";

    private static readonly (string Archivo, int Cuantos, string PorQue)[] Pendientes =
    [
        ("Components/Contabilidad/ReglasDeCuenta.razor", 1, ElResto),
        ("Pages/Asociados/RegistroAsociado.razor", 5, ElResto),
        ("Pages/Canal/Conceptos.razor", 1, ElResto),
        ("Pages/Cartera/Captaciones/CuentasDeAhorro.razor", 1, ElResto),
        ("Pages/Contabilidad/Activos.razor", 3, ElResto),
        ("Pages/Contabilidad/ConfiguracionInicial.razor", 1, ElResto),
        ("Pages/Contabilidad/Exogena.razor", 1, ElResto),
        ("Pages/Debito/ParametrosDiarios.razor", 2, ElResto),
        ("Pages/Maestros/Bancos.razor", 1, ElResto),
        ("Pages/Maestros/Convenios.razor", 2, ElResto),
    ];

    private const string EsMuestra = "es el catálogo del kit: no guarda nada";
    private const string SinGuarda = "con un valor sin entender la detiene valores.js; le falta la pregunta propia antes de guardar";

    /// <summary>Archivos con campos del kit fuera de <c>ValoresDelFormulario</c>, y por qué.</summary>
    private static readonly (string Archivo, string PorQue)[] Sueltos =
    [
        ("Components/CatalogoDelKit/CatalogoDeCampos.razor", EsMuestra),
        ("Components/CatalogoDelKit/CatalogoDeDialogos.razor", EsMuestra),
        ("Components/Nomina/TablaDeRangos.razor", "la envuelve quien la usa, ParametrosLegales"),
        ("Components/Cartera/SimuladorDeCredito.razor", SinGuarda),
        ("Components/Inventario/ProductosConElKit/PestanaDeComponentes.razor", SinGuarda),
        ("Components/Inventario/ProductosConElKit/PestanaDeDatos.razor", SinGuarda),
        ("Components/Inventario/ProductosConElKit/PestanaDeUnidades.razor", SinGuarda),
    ];

    private static readonly Regex DelKit = new(@"<(?:CampoDinero|CampoCantidad)\b", RegexOptions.Compiled);
    private static readonly Regex Formulario = new(@"<(/?)ValoresDelFormulario\b([^>]*)>", RegexOptions.Compiled);
    private static readonly Regex Referencia = new(@"@ref\s*=\s*""(\w+)""", RegexOptions.Compiled);

    [Fact]
    public void Un_campo_del_kit_va_en_un_formulario_que_pregunta_si_falta_corregir()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var adentro = 0;
        var fallas = new List<string>();
        var conSueltos = new HashSet<string>();
        foreach (var archivo in Directory.EnumerateFiles(shared, "*.razor", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(shared, archivo).Replace('\\', '/');
            if (relativo.StartsWith("bin/", StringComparison.Ordinal) || relativo.StartsWith("obj/", StringComparison.Ordinal)) continue;
            var texto = File.ReadAllText(archivo);
            var campos = DelKit.Matches(texto);
            if (campos.Count == 0) continue;
            var formularios = Formulario.Matches(texto);
            var sueltos = campos.Count(c => formularios.Where(f => f.Index < c.Index).Sum(f => f.Groups[1].Length == 0 ? 1 : -1) <= 0);
            adentro += campos.Count - sueltos;
            if (sueltos > 0) conSueltos.Add(relativo);
            if (sueltos > 0 && !Sueltos.Any(s => s.Archivo == relativo))
                fallas.Add($"{relativo}: {sueltos} campo(s) del kit fuera de ValoresDelFormulario. Envuélvalos y pregunte FaltaCorregirAsync antes de guardar.");
            foreach (var abre in formularios.Where(f => f.Groups[1].Length == 0))
            {
                var nombre = Referencia.Match(abre.Groups[2].Value).Groups[1].Value;
                if (nombre.Length == 0 || !Regex.IsMatch(texto, $@"\b{nombre}\b[^;]*\.FaltaCorregirAsync\("))
                    fallas.Add($"{relativo}: un ValoresDelFormulario ({(nombre.Length == 0 ? "sin @ref" : nombre)}) al que nadie le pregunta FaltaCorregirAsync.");
            }
        }

        Assert.True(adentro > 0, "No se encontró ningún campo del kit en un formulario: la prueba no estaría mirando nada.");
        fallas.AddRange(Sueltos.Where(s => !conSueltos.Contains(s.Archivo)).Select(s => $"{s.Archivo} ya no tiene campos sueltos: quítelo de Sueltos."));
        Assert.True(fallas.Count == 0, string.Join(Environment.NewLine, fallas));
    }

    [Fact]
    public void Un_valor_con_decimales_va_en_el_campo_del_kit()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var vistos = 0;
        var fallas = new List<string>();
        foreach (var archivo in Directory.EnumerateFiles(shared, "*.razor", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(shared, archivo).Replace('\\', '/');
            if (relativo.StartsWith("bin/", StringComparison.Ordinal) || relativo.StartsWith("obj/", StringComparison.Ordinal)) continue;
            var campos = Campo.Matches(File.ReadAllText(archivo));
            vistos += campos.Count;
            var conDecimales = campos.Count(m => !Enteros.Contains(Tipo.Match(m.Value).Groups[1].Value));
            var admitidos = Pendientes.FirstOrDefault(p => p.Archivo == relativo).Cuantos;
            if (conDecimales > admitidos) fallas.Add($"{relativo}: {conDecimales} campos con decimales (o sin TValue) en SfNumericTextBox y se admiten {admitidos}. Use CampoDinero o CampoCantidad.");
            if (conDecimales < admitidos) fallas.Add($"{relativo}: quedan {conDecimales}; baje su cuenta en Pendientes (decía {admitidos}).");
        }

        Assert.True(vistos > 0, "No se encontró ningún SfNumericTextBox: la prueba no estaría mirando nada.");
        var perdidos = Pendientes.Where(p => !File.Exists(Path.Combine(shared, p.Archivo))).Select(p => $"{p.Archivo} ya no existe: quítelo de Pendientes.");
        fallas.AddRange(perdidos);
        Assert.True(fallas.Count == 0, string.Join(Environment.NewLine, fallas));
    }
}
