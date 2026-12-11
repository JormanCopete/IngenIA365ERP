using System.Text.RegularExpressions;
using IngenIA365ERP.Architecture.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// 2026-12-10 (pedido del dueño): en Compras se digitan cantidades y precios como «15.680» (punto de miles). El campo numérico del
/// navegador (<c>type="number"</c>) lo lee como 15,68 y el error no se ve hasta el total; <c>CampoDeValor</c> lo lee bien y es lo que usa
/// la compra directa. Ninguna pantalla ni componente de Compras vuelve a poner el campo del navegador.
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
        Assert.True(hallados.Count == 0, "Use CampoDeValor en vez de type=\"number\" (lee «15.680» como 15,68): " + string.Join(", ", hallados));
    }
}
