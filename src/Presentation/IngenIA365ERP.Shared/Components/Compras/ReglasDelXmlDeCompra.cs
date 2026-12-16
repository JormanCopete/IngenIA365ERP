using System.Text.Json;
using IngenIA365ERP.Shared.Models.Compras;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>Lo que no cuadra con el XML del proveedor y pide la nota aclaratoria, igual en la compra directa y en la factura (2026-11-14).</summary>
public static class ReglasDelXmlDeCompra
{
    /// <summary>Lo que la pantalla ve sin preguntar: un descuento o cargo de la cabecera y los productos sin la unidad del proveedor.</summary>
    public static string MotivoLocal(PrellenadoDeFacturaDto? xml, int sinUnidad)
    {
        var partes = new List<string>();
        if (xml is { } x && (x.Totals.HeaderDiscount > 0m || x.Totals.HeaderCharges > 0m))
            partes.Add($"El XML trae {(x.Totals.HeaderDiscount > 0m ? $"un descuento de {x.Totals.HeaderDiscount:N2}" : $"cargos de {x.Totals.HeaderCharges:N2}")} a nivel de la factura, que no se reparte a las líneas.");
        if (sinUnidad > 0) partes.Add(sinUnidad == 1 ? "Un producto no tiene la unidad en que factura el proveedor: al confirmar se avisa al supervisor." : $"{sinUnidad} productos no tienen la unidad en que factura el proveedor: al confirmar se avisa al supervisor.");
        return string.Join(" ", partes);
    }

    /// <summary>Los motivos que devolvió el servidor (<c>data.reasons</c>).</summary>
    public static List<string>? Motivos(JsonElement? data) =>
        data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("reasons", out var razones) && razones.ValueKind == JsonValueKind.Array
            ? razones.EnumerateArray().Select(m => m.GetString()).OfType<string>().ToList()
            : null;
}
