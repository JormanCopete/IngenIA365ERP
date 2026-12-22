using System.Globalization;
using System.Text.RegularExpressions;

namespace IngenIA365ERP.Domain.Assistant;

/// <summary>
/// Comprueba que toda cifra de una respuesta exista en lo que el asistente leyó (feature 041, FR-036). Puro. Las cifras van en el formato del ERP
/// (<c>1,234,567.89</c>). No mira números chicos, años ni fechas, que son de la redacción (pasos, días) y no de un informe.
/// </summary>
public static partial class VerificadorDeCifras
{
    private const decimal DesdeQueCuenta = 100m;

    /// <summary>Las cifras de la respuesta que no aparecen en ninguna de las lecturas, tal como se escribieron.</summary>
    public static IReadOnlyList<string> SinRespaldo(string respuesta, IEnumerable<string> lecturas)
    {
        var citadas = Cifras(SinFechas(respuesta)).ToList();
        if (citadas.Count == 0) return [];
        var leidas = new HashSet<decimal>(lecturas.SelectMany(l => Cifras(SinFechas(l))).Select(c => Math.Abs(c.Valor)));
        return citadas.Where(c => !Existe(c, leidas)).Select(c => c.Texto).Distinct(StringComparer.Ordinal).ToList();
    }

    private static bool Existe(Cifra c, HashSet<decimal> leidas)
    {
        var valor = Math.Abs(c.Valor) * c.Escala;
        if (leidas.Contains(valor)) return true;
        // Redondeada: «12.5 millones» o «1,234,568» por 1,234,567.89.
        var margen = c.Escala / (decimal)Math.Pow(10, c.Decimales) / 2m;
        return leidas.Any(l => Math.Abs(l - valor) <= margen);
    }

    private readonly record struct Cifra(string Texto, decimal Valor, int Decimales, decimal Escala);

    private static IEnumerable<Cifra> Cifras(string texto)
    {
        foreach (Match m in PatronDeCifra().Matches(texto))
        {
            var numero = m.Groups[1].Value;
            if (!decimal.TryParse(numero, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)) continue;
            var punto = numero.IndexOf('.');
            var decimales = punto < 0 ? 0 : numero.Length - punto - 1;
            var escala = m.Groups[2].Value.ToLowerInvariant() switch
            {
                "" => 1m,
                var u when u.StartsWith("mil m", StringComparison.Ordinal) => 1_000_000_000m,
                var u when u.StartsWith("mill", StringComparison.Ordinal) => 1_000_000m,
                _ => 1_000m,
            };
            var conPorcentaje = m.Groups[3].Success;
            if (!conPorcentaje && valor * escala < DesdeQueCuenta) continue;
            if (!conPorcentaje && escala == 1m && decimales == 0 && !numero.Contains(',') && valor is >= 1900 and <= 2100) continue;
            yield return new Cifra(m.Value.Trim(), valor, decimales, escala);
        }
    }

    private static string SinFechas(string texto) => PatronDeFecha().Replace(texto, " ");

    [GeneratedRegex(@"(?<![\w.,/-])(\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)(?:\s*(mil millones|millones|mill[oó]n|mil)\b)?(\s*%)?(?![\w]|[.,]\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatronDeCifra();

    [GeneratedRegex(@"\b\d{4}-\d{2}(?:-\d{2})?(?:T[\d:.]+)?|\b\d{1,2}/\d{1,2}/\d{2,4}\b")]
    private static partial Regex PatronDeFecha();
}
