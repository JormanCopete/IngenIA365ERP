using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;

/// <summary>Un renglón de la vista por niveles: una cuenta de agrupación con su subtotal o una fila del presupuesto.</summary>
public sealed class NodoDelPresupuesto
{
    public required string Id { get; init; }
    public string? Padre { get; init; }
    public required string Nombre { get; init; }
    public string Alcance { get; init; } = "";
    public decimal T1 { get; private set; }
    public decimal T2 { get; private set; }
    public decimal T3 { get; private set; }
    public decimal T4 { get; private set; }
    public decimal Total => T1 + T2 + T3 + T4;

    private void Sumar(LineaDelPresupuesto l)
    {
        T1 += l.Amounts[..3].Sum();
        T2 += l.Amounts[3..6].Sum();
        T3 += l.Amounts[6..9].Sum();
        T4 += l.Amounts[9..].Sum();
    }

    /// <summary>
    /// Suma hacia arriba lo que hay en la pantalla, también lo que falta guardar. Una cuenta recién agregada no trae su padre: va bajo el grupo con el
    /// código más largo que la contiene. Un grupo sin filas (por el filtro) no sale.
    /// </summary>
    public static IReadOnlyList<NodoDelPresupuesto> Armar(IReadOnlyList<GrupoPresupuestoDto> grupos, IReadOnlyList<LineaDelPresupuesto> lineas)
    {
        var porCodigo = grupos.ToDictionary(g => g.Code, StringComparer.Ordinal);
        var nodos = new Dictionary<string, NodoDelPresupuesto>(StringComparer.Ordinal);
        var hojas = new List<NodoDelPresupuesto>();
        foreach (var l in lineas)
        {
            var padre = l.ParentCode is { } p && porCodigo.ContainsKey(p) ? p
                : grupos.Where(g => l.AccountCode.StartsWith(g.Code, StringComparison.Ordinal)).MaxBy(g => g.Code.Length)?.Code;
            var hoja = new NodoDelPresupuesto { Id = $"{l.AccountCode}|{l.BranchPublicId}|{l.CostCenterPublicId}", Padre = padre, Nombre = $"{l.AccountCode} {l.AccountName}", Alcance = l.Alcance };
            hoja.Sumar(l);
            hojas.Add(hoja);
            for (var codigo = padre; codigo is not null && porCodigo.TryGetValue(codigo, out var g); codigo = g.ParentCode)
            {
                if (!nodos.TryGetValue(codigo, out var nodo))
                    nodos[codigo] = nodo = new NodoDelPresupuesto { Id = g.Code, Padre = g.ParentCode is { } a && porCodigo.ContainsKey(a) ? a : null, Nombre = $"{g.Code} {g.Name}" };
                nodo.Sumar(l);
            }
        }
        return [.. nodos.Values.Concat(hojas).OrderBy(n => n.Id, StringComparer.Ordinal)];
    }
}
