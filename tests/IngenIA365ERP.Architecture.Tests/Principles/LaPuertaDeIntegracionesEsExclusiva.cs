using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 033 (FR-005; plan §3.2): el token de las integraciones de entrada sólo abre <c>/api/integraciones/v1</c>, y esas rutas no aceptan
/// otro. Lo primero lo hace el selector por ruta (<c>CanalServicioAuthentication</c>); aquí se fija que ninguna otra ruta pida la política
/// del integrador, que su módulo la pida en el grupo y que el selector la elija. Es sobre el fuente: una ruta que acepte el token equivocado
/// no rompe ninguna prueba de unidad.
/// </summary>
public class LaPuertaDeIntegracionesEsExclusiva
{
    private static string Api => Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.API");

    private static readonly string ModuloDelIntegrador = Path.Combine("Endpoints", "Integraciones", "IntegracionesModule.cs");

    [Fact]
    public void Solo_el_modulo_del_integrador_pide_su_politica()
    {
        var ajenos = Directory.EnumerateFiles(Path.Combine(Api, "Endpoints"), "*.cs", SearchOption.AllDirectories)
            .Where(f => FuenteSinComentarios.Leer(f).Contains("PeticionDeIntegracion.Politica", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(Api, f))
            .Where(f => !f.Equals(ModuloDelIntegrador, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(ajenos.Count == 0, $"Piden la política del integrador fuera de su módulo: {string.Join(", ", ajenos)}");
    }

    [Fact]
    public void El_grupo_del_integrador_exige_su_token_y_el_modulo()
    {
        var fuente = FuenteSinComentarios.Leer(Path.Combine(Api, ModuloDelIntegrador));
        Assert.Contains(".RequireAuthorization(PeticionDeIntegracion.Politica)", fuente, StringComparison.Ordinal);
        Assert.Contains(".RequireModulo(ModulosHabilitables.IntegracionesEntrada)", fuente, StringComparison.Ordinal);
    }

    [Fact]
    public void El_selector_por_ruta_elige_el_esquema_del_integrador()
    {
        var fuente = FuenteSinComentarios.Leer(Path.Combine(Api, "Security", "CanalServicio", "CanalServicioAuthentication.cs"));
        Assert.Contains("PeticionDeIntegracion.EsRutaDeIntegracion(", fuente, StringComparison.Ordinal);
        Assert.Contains("PeticionDeIntegracion.Esquema", fuente, StringComparison.Ordinal);
    }

    [Fact]
    public void Ningun_registro_del_modulo_escribe_secretos()
    {
        foreach (var f in Directory.EnumerateFiles(Path.Combine(RepoPath.FindRepoRoot(), "src", "Core", "IngenIA365ERP.Application", "Integration", "Inbound"), "*.cs"))
        {
            var fuente = FuenteSinComentarios.Leer(f);
            Assert.DoesNotMatch(@"Log\w*\([^;]*(Secreto|secret|Secret)\b", fuente);
        }
    }
}
