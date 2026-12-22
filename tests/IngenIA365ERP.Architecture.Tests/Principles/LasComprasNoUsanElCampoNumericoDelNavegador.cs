using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-10 (pedido del dueño): las cantidades y los precios de Compras van con <c>CampoDeValor</c>, no con el campo numérico del
/// navegador (<c>type="number"</c>). La razón de hoy es la coma: ese campo la pierde según el equipo y «1,5» queda en 15, sin aviso.
/// El punto es decimal en los dos (decisión del dueño, 2026-12-15, que reemplaza su pedido del 2026-12-10 de leer «15.680» como miles).
/// </summary>
public class LasComprasNoUsanElCampoNumericoDelNavegador
{
    private static readonly Regex CampoNumerico = new(@"type\s*=\s*""number""", RegexOptions.Compiled);

    [Fact]
    public void Ninguna_pantalla_de_compras_usa_type_number()
    {
        var shared = Path.Combine(RepoPath.FindRepoRoot(), "src", "Presentation", "IngenIA365ERP.Shared");
        var carpetas = new[] { Path.Combine(shared, "Pages", "Compras"), Path.Combine(shared, "Components", "Compras") };
        var hallados = carpetas.Where(Directory.Exists)
            .SelectMany(c => Directory.EnumerateFiles(c, "*.razor", SearchOption.AllDirectories))
            .SelectMany(archivo =>
            {
                var fuente = File.ReadAllText(archivo);
                return CampoNumerico.Matches(fuente).Select(m => $"{Path.GetRelativePath(shared, archivo)}:{fuente[..m.Index].Count(ch => ch == '\n') + 1}");
            })
            .ToList();

        Assert.True(Directory.Exists(carpetas[0]), "No se encontró Pages/Compras: la prueba no estaría mirando nada.");
        Assert.True(hallados.Count == 0, "Use CampoDeValor en vez de type=\"number\" (según el equipo lee «1,5» como 15): " + string.Join(", ", hallados));
    }
}
