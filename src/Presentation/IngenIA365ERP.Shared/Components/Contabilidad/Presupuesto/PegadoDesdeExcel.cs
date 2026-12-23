using System.Text;

namespace IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;

/// <summary>Lo copiado de Excel (celdas separadas por tabulador) como el archivo que se cargaría, para que pase por las mismas reglas.</summary>
public static class PegadoDesdeExcel
{
    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    /// <summary>
    /// Nulo si no hay nada. Si la primera fila no trae el título «cuenta», se le ponen los títulos según cuántas columnas haya: dos son cuenta y total;
    /// más, cuenta y los meses en orden.
    /// </summary>
    public static byte[]? ComoArchivo(string? pegado)
    {
        var filas = (pegado ?? "").Replace("\r", "").Split('\n').Where(f => f.Trim().Length > 0).ToList();
        if (filas.Count == 0) return null;
        if (!filas[0].Split('\t').Any(c => c.Trim().Equals("cuenta", StringComparison.OrdinalIgnoreCase)))
        {
            var columnas = filas.Max(f => f.Split('\t').Length);
            filas.Insert(0, string.Join('\t', columnas == 2 ? ["cuenta", "total"] : new[] { "cuenta" }.Concat(Meses).Take(Math.Max(columnas, 2))));
        }
        return Encoding.UTF8.GetBytes(string.Join('\n', filas));
    }
}
