using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Decisión del dueño del 2026-12-20: las columnas de «quién» (creado por, registró, anuló, el cajero…) guardan la <b>clave</b> del usuario —su
/// correo; sin correo, su usuario del documento—, nunca su nombre: con el nombre, el auxiliar por usuario partía a una persona en dos. La clave la
/// da <c>Actor.Clave</c>; el nombre (<c>Actor.Name</c>) es sólo para mostrar y para los registros del servidor. Cómo se muestra lo decide la
/// cooperativa (<c>UsuarioEnImpresos</c>) y los filtros eligen por nombre y buscan por la clave (<c>ClavesDeUsuario</c>).
/// </summary>
public class QuienHizoSeGuardaConLaClave
{
    /// <summary>Una asignación de un nombre de actor: <c>X = actor.Name</c>, <c>X: actor.Name</c> o un argumento <c>actor.Name</c>.</summary>
    private static readonly Regex NombreDeActor = new(@"\bactor\w*\??\.Name\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Los que pueden leer el nombre: el actor mismo y quien lo arma desde la petición.</summary>
    private static readonly string[] Autorizados = ["Actor.cs", "ActorDeLaPeticion.cs"];

    [Fact]
    public void Nadie_guarda_el_nombre_del_actor()
    {
        var archivos = RepoPath.ProductionCSharpFiles().ToList();
        var actor = archivos.SingleOrDefault(a => Path.GetFileName(a) == "Actor.cs");
        Assert.True(actor is not null && File.ReadAllText(actor).Contains("public string Clave", StringComparison.Ordinal),
            "No se encontró Actor.Clave: la regla no tiene qué vigilar. Si se movió, actualice esta prueba.");
        var infractores = new List<string>();
        foreach (var archivo in archivos)
        {
            if (Autorizados.Contains(Path.GetFileName(archivo))) continue;
            var lineas = File.ReadAllLines(archivo);
            for (var i = 0; i < lineas.Length; i++)
            {
                var l = lineas[i].Trim();
                if (l.StartsWith("//", StringComparison.Ordinal) || l.StartsWith("///", StringComparison.Ordinal) || l.StartsWith('*')) continue;
                if (!NombreDeActor.IsMatch(l)) continue;
                // Los registros del servidor y los textos para leer pueden llevar el nombre.
                if (l.Contains("Log", StringComparison.Ordinal) || l.Contains("logger", StringComparison.OrdinalIgnoreCase) || l.Contains("$\"", StringComparison.Ordinal)) continue;
                infractores.Add($"{Path.GetFileName(archivo)}:{i + 1}: {l}");
            }
        }
        Assert.True(infractores.Count == 0,
            "Estas líneas usan el nombre del actor; las columnas de «quién» guardan su clave: cambie actor.Name por actor.Clave "
            + "(decisión del 2026-12-20, ver Actor.Clave).\n" + string.Join("\n", infractores));
    }
}
