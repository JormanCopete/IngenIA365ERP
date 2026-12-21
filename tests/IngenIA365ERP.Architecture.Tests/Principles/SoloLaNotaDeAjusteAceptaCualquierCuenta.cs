using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-20 (feature 035, pedido del dueño): con el parámetro de Cartera <c>Ajustes.CualquierCuentaDelPlan</c> la nota de ajuste contabiliza en cuentas
/// inactivas o no habilitadas para su módulo. El contrato contable lo admite por una bandera explícita, <c>PostingRequest.CualquierCuentaEnAjustes</c>, que
/// sólo perdona las líneas del módulo Ajustes (<c>ContextoDeReglas.PerdonaCuentaDeAjustes</c>).
///
/// <para>
/// «Habilitada para el módulo» y «activa» son las dos reglas con que la contadora decide quién mueve cada cuenta: si otro módulo se pusiera la bandera, esas
/// reglas dejarían de valer para él sin que ninguna prueba de unidad lo notara. Por eso es una regla sobre el fuente: la bandera la ponen sólo el comprobante
/// de la nota (<c>ComprobanteDeLaNota</c>) y su validación de línea (<c>ValidacionDeLineaDeAjuste</c>), y el contexto de las reglas sólo lo arma el poster,
/// que la copia de la solicitud.
/// </para>
/// </summary>
public class SoloLaNotaDeAjusteAceptaCualquierCuenta
{
    /// <summary>Quien pone la bandera en una solicitud, por nombre de archivo.</summary>
    private static readonly string[] Permitidos =
    [
        "ComprobanteDeLaNota.cs",        // el comprobante de la nota, con el parámetro leído a su fecha valor
        "ValidacionDeLineaDeAjuste.cs",  // el comprobante de prueba de la validación al salir del campo
    ];

    /// <summary>Donde se declara: la solicitud y el contexto de las reglas (su valor por defecto, <c>= false</c>).</summary>
    private static readonly string[] Declaran = ["PostingRequest.cs", "AccountLineRules.cs"];

    private static readonly Regex PoneLaBandera = new(@"\bCualquierCuentaEnAjustes\s*=(?!=)", RegexOptions.Compiled);
    private static readonly Regex ArmaElContexto = new(@"\bnew\s+ContextoDeReglas\s*\(", RegexOptions.Compiled);

    internal static bool PoneBandera(string fuente) => PoneLaBandera.IsMatch(FuenteSinComentarios.Quitar(fuente));

    [Fact]
    public void Solo_la_nota_de_ajuste_pone_la_bandera()
    {
        var raiz = RepoPath.FindRepoRoot();
        var infractores = RepoPath.ProductionCSharpFiles()
            .Where(f => !Permitidos.Contains(Path.GetFileName(f), StringComparer.Ordinal) && !Declaran.Contains(Path.GetFileName(f), StringComparer.Ordinal))
            .Where(f => PoneBandera(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(raiz, f))
            .ToList();

        Assert.True(infractores.Count == 0,
            "Archivos que piden al contrato contable aceptar cualquier cuenta («CualquierCuentaEnAjustes»), fuera de la nota de ajuste de cartera. La bandera "
            + "salta «cuenta activa» y «habilitada para el módulo»: sólo la pone la nota, con el parámetro «Ajustes.CualquierCuentaDelPlan». Si otro módulo lo "
            + "necesita, que tenga su propio parámetro y se especifique:\n  " + string.Join("\n  ", infractores));
    }

    [Fact]
    public void Los_permitidos_la_ponen_de_verdad()
    {
        // Si no, la prueba de arriba pasaría aunque el detector no viera nada.
        var ponen = RepoPath.ProductionCSharpFiles()
            .Where(f => Permitidos.Contains(Path.GetFileName(f), StringComparer.Ordinal))
            .Where(f => PoneBandera(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var archivo in Permitidos)
            Assert.True(ponen.Contains(archivo), $"{archivo} está en la lista pero el detector no lo ve poner la bandera: baje la lista.");
    }

    [Fact]
    public void Solo_el_poster_arma_el_contexto_de_las_reglas()
    {
        // El contexto también lleva la bandera (como parámetro posicional): armarlo fuera del poster sería otra forma de saltarse la lista.
        var raiz = RepoPath.FindRepoRoot();
        var arman = RepoPath.ProductionCSharpFiles()
            .Where(f => ArmaElContexto.IsMatch(FuenteSinComentarios.Leer(f)))
            .Select(f => Path.GetRelativePath(raiz, f))
            .ToList();

        Assert.True(arman.Count == 1 && Path.GetFileName(arman[0]) == "AccountingPoster.cs",
            "El contexto de las reglas de línea (ContextoDeReglas) lo arma sólo el contrato contable (AccountingPoster). Lo arman:\n  " + string.Join("\n  ", arman));
    }

    [Fact]
    public void El_detector_ve_un_modulo_nuevo_que_la_pone()
    {
        const string otroModulo = """
            var solicitud = new PostingRequest("CG", hoy, "x", origen, lineas) { CualquierCuentaEnAjustes = true };
            """;
        const string conWith = "var s = solicitud with { CualquierCuentaEnAjustes = encendido };";
        const string soloLee = "if (request.CualquierCuentaEnAjustes == true) { }";
        const string comentado = "// solicitud.CualquierCuentaEnAjustes = true";

        Assert.True(PoneBandera(otroModulo));
        Assert.True(PoneBandera(conWith));
        Assert.False(PoneBandera(soloLee), "comparar no es ponerla");
        Assert.False(PoneBandera(comentado), "un comentario no la pone");
    }
}
