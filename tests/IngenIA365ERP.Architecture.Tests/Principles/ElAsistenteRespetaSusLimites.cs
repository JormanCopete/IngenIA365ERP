using System.Text.RegularExpressions;
using IngenIA365ERP.Application.Assistant.Conocimiento;
using IngenIA365ERP.Application.Assistant.Lecturas;
using IngenIA365ERP.Application.Assistant.Orquestacion;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 041 (plan §9): el proveedor del modelo vive detrás del puerto <c>IModeloDeLenguaje</c>; el asistente sólo lee, por una lista cerrada y
/// con la sesión de quien pregunta; y lo fijo de cada petición es igual para todas las cooperativas.
/// </summary>
public class ElAsistenteRespetaSusLimites
{
    private const string Adaptador = "IngenIA365ERP.LanguageModels";

    private static IEnumerable<(string Relativo, string Fuente)> Fuentes()
    {
        var root = RepoPath.FindRepoRoot();
        return RepoPath.ProductionCSharpFiles().Select(a => (Path.GetRelativePath(root, a).Replace('\\', '/'), FuenteSinComentarios.Leer(a)));
    }

    [Fact]
    public void Solo_el_adaptador_conoce_al_proveedor_del_modelo()
    {
        Assert.Equal(Adaptador, typeof(LanguageModels.ModeloClaude).Assembly.GetName().Name);
        var usa = new Regex(@"\busing Anthropic\b|\bAnthropic(Client)?\.", RegexOptions.Compiled);
        var conoce = new Regex($@"(?<!\.){Regex.Escape(Adaptador)}\b", RegexOptions.Compiled);
        var infractores = Fuentes()
            .Where(f => !f.Relativo.Contains($"/{Adaptador}/", StringComparison.Ordinal))
            .Where(f => usa.IsMatch(f.Fuente) || (conoce.IsMatch(f.Fuente) && !f.Relativo.EndsWith("/IngenIA365ERP.API/Program.cs", StringComparison.Ordinal)))
            .Select(f => f.Relativo).ToList();
        Assert.True(infractores.Count == 0, "Sólo el adaptador usa la biblioteca del proveedor, y sólo Program.cs conoce al adaptador:\n  " + string.Join("\n  ", infractores));

        var root = RepoPath.FindRepoRoot();
        var proyectos = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(p => File.ReadAllText(p).Contains("Include=\"Anthropic\"", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileNameWithoutExtension).ToList();
        Assert.Equal([Adaptador], proyectos);
    }

    [Fact]
    public void Las_lecturas_son_una_lista_cerrada_de_informes()
    {
        var api = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.API");
        var rutas = string.Join('\n', Directory.EnumerateFiles(api, "*.cs", SearchOption.AllDirectories)
            // Varios módulos publican una ruta por cada vista registrada en su carpeta Reports de Application, que lleva ahí su nombre.
            .Concat(Directory.EnumerateFiles(Path.Combine(RepoPath.FindRepoRoot(), "src", "Core", "IngenIA365ERP.Application"), "*.cs", SearchOption.AllDirectories)
                .Where(f => f.Contains($"{Path.DirectorySeparatorChar}Reports{Path.DirectorySeparatorChar}")))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")).Select(FuenteSinComentarios.Leer));
        var problemas = new List<string>();
        foreach (var l in CatalogoDeLecturasDelAsistente.Todas)
        {
            if (!l.Ruta.StartsWith("/api/reports/", StringComparison.Ordinal)) problemas.Add($"{l.Clave}: {l.Ruta} no es un informe");
            var vista = l.Ruta[(l.Ruta.LastIndexOf('/') + 1)..];
            if (!Regex.IsMatch(rutas, $"\"/?{Regex.Escape(vista)}\"")) problemas.Add($"{l.Clave}: ninguna ruta de la API publica «{vista}»");
            // Un identificador lo pone la pantalla del usuario; el modelo nunca escoge a quién mirar.
            if (l.Filtros.Any(f => f is "person" or "loan" or "account" or "runId" || f.EndsWith("PublicId", StringComparison.Ordinal))) problemas.Add($"{l.Clave}: admite un identificador puesto por el modelo");
        }
        Assert.True(problemas.Count == 0, "Lecturas del asistente:\n  " + string.Join("\n  ", problemas));
    }

    [Fact]
    public void Solo_el_ejecutor_reenvia_la_sesion_y_solo_pide()
    {
        var ejecutores = Fuentes().Where(f => f.Relativo.StartsWith("src/", StringComparison.Ordinal) && f.Fuente.Contains(": IEjecutorDeLecturasDelUsuario", StringComparison.Ordinal)).ToList();
        var unico = Assert.Single(ejecutores);
        Assert.Contains("HttpMethod.Get", unico.Fuente, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"HttpMethod\.(Post|Put|Patch|Delete)", unico.Fuente);

        var delAsistente = Fuentes().Where(f => f.Relativo.Contains("/IngenIA365ERP.Application/Assistant/", StringComparison.Ordinal)
                                                && (f.Fuente.Contains("HttpClient", StringComparison.Ordinal) || f.Fuente.Contains("Authorization", StringComparison.Ordinal))).Select(f => f.Relativo).ToList();
        Assert.Empty(delAsistente);
    }

    [Fact]
    public void El_prefijo_es_fijo()
    {
        var uno = new InstruccionesDelAsistente(BaseDeConocimiento.DelEnsamblado());
        var otro = new InstruccionesDelAsistente(BaseDeConocimiento.DelEnsamblado());
        Assert.Equal(uno.Texto, otro.Texto);
        Assert.Equal(uno.Herramientas(2), otro.Herramientas(2));
        // Nada de la cooperativa, de la persona ni del día: con eso cada cooperativa pagaría su propia caché.
        var fuente = Fuentes().Single(f => f.Relativo.EndsWith("/InstruccionesDelAsistente.cs", StringComparison.Ordinal)).Fuente;
        Assert.DoesNotMatch(@"DateTime|DateOnly|ICurrent|IActorActual|IApplicationDbContext|Guid", fuente);
    }
}
