using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// El filtro y el orden con que se consultan las líneas de un comprobante que ya no se digita: lo que hace <c>ConsultaDeLineas</c>, aparte de cómo se
/// dibuja, para que la versión con el kit haga lo mismo (feature 036, T436).
/// </summary>
public sealed class EstadoDeLaConsulta
{
    private readonly Dictionary<string, string?> _filtros = ConsultaDeLineas.Columnas.ToDictionary(c => c.Clave, _ => (string?)null);

    public string? Orden { get; private set; }
    public bool Descendente { get; private set; }

    public string? Filtro(string clave) => _filtros[clave];

    public bool HayFiltro => _filtros.Values.Any(v => !string.IsNullOrWhiteSpace(v));

    public string TextoDelFiltro =>
        string.Join(" · ", ConsultaDeLineas.Columnas.Where(c => !string.IsNullOrWhiteSpace(_filtros[c.Clave])).Select(c => $"{c.Titulo} «{_filtros[c.Clave]!.Trim()}»"));

    public string? TextoDelOrden =>
        Orden is { } o ? $"{ConsultaDeLineas.Columnas.First(c => c.Clave == o).Titulo} ({(Descendente ? "descendente" : "ascendente")})" : null;

    public List<LineaDeComprobanteDto> Visibles(IReadOnlyList<LineaDeComprobanteDto> lineas)
    {
        IEnumerable<LineaDeComprobanteDto> q = lineas;
        foreach (var c in ConsultaDeLineas.Columnas)
        {
            var f = _filtros[c.Clave];
            if (!string.IsNullOrWhiteSpace(f)) q = q.Where(l => ConsultaDeLineas.Cumple(c, l, f));
        }
        if (Orden is { } o)
        {
            var col = ConsultaDeLineas.Columnas.First(c => c.Clave == o);
            var comparador = Comparer<IComparable?>.Create(Comparar);
            q = Descendente ? q.OrderByDescending(col.Orden, comparador) : q.OrderBy(col.Orden, comparador);
        }
        else q = q.OrderBy(l => l.LineNumber);
        return q.ToList();
    }

    /// <summary>Clic en un título: ascendente, descendente y como vino.</summary>
    public void Ordenar(string clave)
    {
        if (Orden != clave) { Orden = clave; Descendente = false; }
        else if (!Descendente) Descendente = true;
        else { Orden = null; Descendente = false; }
    }

    public void Filtrar(string clave, string? valor) => _filtros[clave] = valor;

    public void Limpiar()
    {
        foreach (var k in _filtros.Keys.ToList()) _filtros[k] = null;
        Orden = null;
        Descendente = false;
    }

    /// <summary>Los vacíos al final en ascendente; textos sin distinguir mayúsculas ni tildes.</summary>
    private static int Comparar(IComparable? a, IComparable? b)
    {
        if (a is null || (a is string sa && sa.Length == 0)) return b is null || (b is string sb0 && sb0.Length == 0) ? 0 : 1;
        if (b is null || (b is string sb && sb.Length == 0)) return -1;
        if (a is string x && b is string y) return string.Compare(ConsultaDeLineas.SinTildes(x), ConsultaDeLineas.SinTildes(y), StringComparison.OrdinalIgnoreCase);
        return a.CompareTo(b);
    }
}
