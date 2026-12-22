using IngenIA365ERP.Shared.Services.Reportes;

namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// 2026-12-21 (pedido del dueño): lo que ya se vio en el libro auxiliar mientras la pantalla está abierta. Volver a una cuenta superior o ir
/// Atrás muestra al instante lo que ya se había traído; «Consultar» lo olvida todo y pide de nuevo. Guarda la hora de cada consulta, que la
/// pantalla dice, y lo más antiguo sale primero cuando se pasa de <see cref="MaximoDeTablas"/> tablas o <see cref="MaximoDeFilas"/> filas.
/// </summary>
public sealed class MemoriaDelLibro
{
    public const int MaximoDeTablas = 20;
    public const int MaximoDeFilas = 40_000;

    public sealed record Vista(TablaReporteDto Tabla, DateTime Hora);

    private readonly LinkedList<(string Consulta, Vista Vista)> _vistas = new();

    /// <summary>Lo que se trajo con esa consulta exacta (filtros, columnas y nodo); nulo si no se ha visto.</summary>
    public Vista? Buscar(string consulta)
    {
        for (var n = _vistas.First; n is not null; n = n.Next)
        {
            if (!string.Equals(n.Value.Consulta, consulta, StringComparison.Ordinal)) continue;
            _vistas.Remove(n);
            _vistas.AddFirst(n);
            return n.Value.Vista;
        }
        return null;
    }

    public Vista Guardar(string consulta, TablaReporteDto tabla, DateTime hora)
    {
        for (var n = _vistas.First; n is not null; n = n.Next)
            if (string.Equals(n.Value.Consulta, consulta, StringComparison.Ordinal)) { _vistas.Remove(n); break; }
        var vista = new Vista(tabla, hora);
        _vistas.AddFirst((consulta, vista));
        while (_vistas.Count > 1 && (_vistas.Count > MaximoDeTablas || _vistas.Sum(v => v.Vista.Tabla.Filas.Count) > MaximoDeFilas)) _vistas.RemoveLast();
        return vista;
    }

    public void Olvidar() => _vistas.Clear();

    /// <summary>
    /// La fila por la que se había entrado: la que lleva a uno de los pasos del camino en que se estaba. Nula al bajar o si no está.
    /// </summary>
    public static FilaReporteDto? FilaPorDondeSeEntro(TablaReporteDto tabla, IReadOnlyList<CaminoDelLibro.Miga> caminoAnterior)
    {
        var nodos = caminoAnterior.Where(m => m.Nodo is not null).Select(m => m.Nodo!).ToHashSet(StringComparer.Ordinal);
        if (nodos.Count == 0) return null;
        var columna = -1;
        for (var i = 0; i < tabla.Columnas.Count && columna < 0; i++) if (tabla.Columnas[i].Clave == "_nodo") columna = i;
        if (columna < 0) return null;
        return tabla.Filas.FirstOrDefault(f => columna < f.Valores.Count && f.Valores[columna].ValueKind == System.Text.Json.JsonValueKind.String
            && nodos.Contains(f.Valores[columna].GetString()!));
    }
}
