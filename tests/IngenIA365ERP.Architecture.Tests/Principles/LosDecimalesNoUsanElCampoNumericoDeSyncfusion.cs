using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 036 (decisión del dueño, 2026-12-15: «todas deberían leer el punto como decimal»): un valor con decimales no se digita en
/// <c>SfNumericTextBox</c>, que en español se salta el punto: «1.5» queda en 15, sin aviso. Va en <c>CampoDinero</c> o <c>CampoCantidad</c>
/// y, si está en un formulario que se guarda, dentro de <c>ValoresDelFormulario</c>. Los enteros (días, meses, dígito de verificación) pueden
/// seguir en el campo de Syncfusion: no tienen decimales que perder.
/// <para>
/// Lo que queda está en <see cref="Pendientes"/>, por archivo y con su cuenta exacta: pasan en los dos PR que siguen. La lista sólo encoge.
/// </para>
/// </summary>
public class LosDecimalesNoUsanElCampoNumericoDeSyncfusion
{
    private static readonly Regex Campo = new(@"<SfNumericTextBox\b(?:[^>""]|""[^""]*"")*>", RegexOptions.Compiled);
    private static readonly Regex Tipo = new(@"\bTValue\s*=\s*""([^""]+)""", RegexOptions.Compiled);
    private static readonly HashSet<string> Enteros = ["int", "int?", "short", "short?", "long", "long?", "byte", "byte?"];

    private const string RecaudoYTesoreria = "pasa con el PR de Recaudo y Tesorería";
    private const string ElResto = "pasa con el PR del resto de los módulos";

    private static readonly (string Archivo, int Cuantos, string PorQue)[] Pendientes =
    [
        ("Pages/Recaudo/ArchivosDeConvenio.razor", 6, RecaudoYTesoreria),
        ("Pages/Recaudo/Configuracion/Cajas.razor", 3, RecaudoYTesoreria),
        ("Pages/Recaudo/Configuracion/Conceptos.razor", 5, RecaudoYTesoreria),
        ("Pages/Recaudo/ConsignacionesReportadas.razor", 1, RecaudoYTesoreria),
        ("Pages/Recaudo/Convenios.razor", 2, RecaudoYTesoreria),
        ("Pages/Recaudo/Egresos.razor", 2, RecaudoYTesoreria),
        ("Pages/Recaudo/SaldosAFavor.razor", 2, RecaudoYTesoreria),
        ("Pages/Tesoreria/FlujoDeCaja.razor", 1, RecaudoYTesoreria),
        ("Pages/Tesoreria/NotasBancarias.razor", 2, RecaudoYTesoreria),
        ("Pages/Tesoreria/Remesas.razor", 1, RecaudoYTesoreria),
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
