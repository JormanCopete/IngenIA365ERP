using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;

/// <summary>Los nombres de los meses como se ven en las pantallas del presupuesto.</summary>
public static class MesesDelPresupuesto
{
    private static System.Globalization.CultureInfo Cultura => CulturaDelProducto.Cultura;

    public static IReadOnlyList<OpcionDeLista<int>> Opciones { get; } =
        [.. Enumerable.Range(1, 12).Select(m => new OpcionDeLista<int>(m, Cultura.TextInfo.ToTitleCase(Cultura.DateTimeFormat.GetMonthName(m))))];

    /// <summary>«Ene», «Feb»…; <paramref name="indice"/> de 0 a 11.</summary>
    public static string Corto(int indice) => Cultura.TextInfo.ToTitleCase(Cultura.DateTimeFormat.GetAbbreviatedMonthName(indice + 1).TrimEnd('.'));
}
