using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-11-30: el correo de entrega de la factura electrónica le mostraba al comprador el comentario interno de la plantilla
/// («@* Feature 012, I4 (T720)… POR COTEJAR… *@»). Las plantillas de correo no se compilan con Razor: el renderizador sólo
/// reemplaza <c>{{Campo}}</c>, así que todo lo que hay en el archivo llega al buzón como texto. Un comentario HTML (<c>&lt;!-- --&gt;</c>) no se ve; uno Razor sí. (nuevo)
/// </summary>
public sealed class LasPlantillasDeCorreoNoLlevanComentariosRazor
{
    [Fact]
    public void Ninguna_plantilla_de_correo_tiene_comentarios_razor()
    {
        var raiz = Path.Combine(RepoPath.FindRepoRoot(), "src", "Infrastructure", "IngenIA365ERP.Storage");
        var conComentario = new[] { "EmailTemplates", "Templates" }
            .Select(c => Path.Combine(raiz, c))
            .Where(Directory.Exists)
            .SelectMany(c => Directory.EnumerateFiles(c, "*.*html", SearchOption.AllDirectories))
            .Where(f => File.ReadAllText(f) is var t && t.Contains("@*", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(conComentario.Count == 0, "Plantillas de correo con comentarios Razor (llegan al buzón): " + string.Join(", ", conComentario));
    }
}
