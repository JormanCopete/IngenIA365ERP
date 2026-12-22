namespace IngenIA365ERP.Shared.Services.Inventario;

/// <summary>
/// 2026-12-21 (feature 039, B1): el valor de un parámetro que es una lista de nombres separados por coma cuyo orden cuenta: leerlo, moverlo y ver el
/// ejemplo de cómo queda. (nuevo)
/// </summary>
public static class ListaConOrden
{
    /// <summary>Lo elegido en su orden, sin repetir ni desconocidos.</summary>
    public static IReadOnlyList<string> Leer(string? valor, IReadOnlyList<string> opciones) =>
        (valor ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(opciones.Contains).Distinct().ToList();

    public static string Escribir(IEnumerable<string> elegidas) => string.Join(",", elegidas);

    /// <summary>La lista con <paramref name="nombre"/> corrido <paramref name="pasos"/> puestos (negativo = hacia arriba); en el borde queda igual.</summary>
    public static IReadOnlyList<string> Mover(IReadOnlyList<string> elegidas, string nombre, int pasos)
    {
        var lista = elegidas.ToList();
        var desde = lista.IndexOf(nombre);
        var hasta = desde + pasos;
        if (desde < 0 || hasta < 0 || hasta >= lista.Count) return elegidas;
        lista.RemoveAt(desde);
        lista.Insert(hasta, nombre);
        return lista;
    }

    /// <summary>Cómo queda el texto con las muestras: «ABC123 · 045 · DIC-2026»; nulo si no queda nada.</summary>
    public static string? Ejemplo(IEnumerable<string> elegidas, IReadOnlyDictionary<string, string> muestras)
    {
        var texto = string.Join(" · ", elegidas.Select(e => muestras.GetValueOrDefault(e, e)));
        return texto.Length == 0 ? null : texto;
    }
}
