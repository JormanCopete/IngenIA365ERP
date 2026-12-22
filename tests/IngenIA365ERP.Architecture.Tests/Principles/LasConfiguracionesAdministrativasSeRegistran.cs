using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Feature 039: toda configuración de <c>Configurations/Admin</c> se registra en <c>AdminDbContext</c>. Ese contexto las aplica una por una, no
/// por ensamblado: la que se olvida no da error, EF cae en convención y la tabla sale sin prefijo <c>ADM_</c>, sin índices únicos y sin el
/// filtro de baja lógica, así que lo retirado se sigue leyendo. Pasó con <c>PlatformMfaPolicy</c>, con <c>MfaRecoveryRequest</c> y con las
/// opciones de Cuenta365; las pruebas de Application no lo ven porque usan su propio contexto.
/// </summary>
public class LasConfiguracionesAdministrativasSeRegistran
{
    /// <summary>
    /// Ya está en producción sin registrar: corregirla es una migración que renombra la tabla y crea sus índices. Se retira de aquí en ese cambio;
    /// nunca se agrega otra.
    /// </summary>
    private static readonly string[] Pendientes = ["MfaRecoveryRequestConfiguration"];

    private static readonly Regex Configuracion = new(@"class\s+(?<nombre>\w+)\s*(\([^)]*\))?\s*:\s*IEntityTypeConfiguration<", RegexOptions.Compiled);
    private static readonly Regex Registro = new(@"ApplyConfiguration\(\s*new\s+(?<nombre>\w+)\s*\(", RegexOptions.Compiled);

    [Fact]
    public void Cada_configuracion_administrativa_esta_registrada()
    {
        var persistencia = Path.Combine(RepoPath.FindRepoRoot(), "src", "Infrastructure", "IngenIA365ERP.Persistence");
        var declaradas = Directory.EnumerateFiles(Path.Combine(persistencia, "Configurations", "Admin"), "*.cs")
            .SelectMany(f => Configuracion.Matches(File.ReadAllText(f))).Select(m => m.Groups["nombre"].Value).ToHashSet(StringComparer.Ordinal);
        var registradas = Registro.Matches(File.ReadAllText(Path.Combine(persistencia, "DbContext", "AdminDbContext.cs")))
            .Select(m => m.Groups["nombre"].Value).ToHashSet(StringComparer.Ordinal);

        Assert.True(declaradas.Count > 30, $"Sólo se encontraron {declaradas.Count} configuraciones: la regla dejó de mirar donde están.");
        var sinRegistrar = declaradas.Except(registradas).Order(StringComparer.Ordinal).ToList();
        Assert.True(sinRegistrar.SequenceEqual(Pendientes),
            $"Sin registrar en AdminDbContext.OnModelCreating: {string.Join(", ", sinRegistrar)}. Agregue «modelBuilder.ApplyConfiguration(new …())» y genere la " +
            "migración de nuevo; si una pendiente ya quedó registrada, quítela de la lista.");
    }
}
