using System.Reflection;
using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Reports;

namespace IngenIA365ERP.Application.Tests.Accounting.Reports;

/// <summary>
/// 2026-12-21 (pedido del dueño): los balances, los estados financieros y los libros muestran los centavos del libro contable. La única
/// tabla en pesos enteros es la de los renglones de un formulario de impuestos.
/// </summary>
public class LosInformesContablesLlevanCentavosTests
{
    [Fact]
    public void Ninguna_columna_de_un_informe_contable_va_en_pesos_enteros()
    {
        const BindingFlags estaticos = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var tablas = typeof(LibrosQueries).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("IngenIA365ERP.Application.Accounting.Reports", StringComparison.Ordinal) == true && !t.ContainsGenericParameters)
            .SelectMany(t => t.GetFields(estaticos))
            .Select(f => (Campo: $"{f.DeclaringType!.Name}.{f.Name}", Columnas: f.IsLiteral ? null : f.GetValue(null) as IReadOnlyList<ColumnaExportable>))
            .Where(x => x.Columnas is { Count: > 0 })
            .ToList();

        tablas.Count(x => x.Columnas!.Any(c => c.Tipo == TipoDeColumna.MontoContable)).Should().BeGreaterThan(8);
        tablas.Where(x => x.Columnas![0].Nombre != "Renglón" && x.Columnas!.Any(c => c.Tipo == TipoDeColumna.Moneda))
            .Select(x => x.Campo).Should().BeEmpty("un valor contable se declara con TipoDeColumna.MontoContable");
    }
}
