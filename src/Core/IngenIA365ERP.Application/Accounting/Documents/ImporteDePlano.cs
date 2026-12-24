using System.Text.RegularExpressions;

namespace IngenIA365ERP.Application.Accounting.Documents;

/// <summary>Cómo se lee un importe escrito en un archivo contable: lo comparten la carga de un comprobante (038) y la del presupuesto (042).</summary>
public static partial class ImporteDePlano
{
    /// <summary>«1.234» puede ser mil doscientos treinta y cuatro o uno con tres decimales: no se adivina.</summary>
    public static bool EsAmbiguo(string crudo) => MilesAmbiguos().IsMatch(crudo);

    [GeneratedRegex(@"^-?\d{1,3}([.,]\d{3})+([.,]\d+)?$")]
    private static partial Regex MilesAmbiguos();
}
