namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Los nombres de los impuestos de una compra y la explicación del motor. Los usan <c>ImpuestosDeCompra</c>, la tabla de hoy, y la hecha con
/// el kit (feature 036, T431).
/// </summary>
public static class TextosDeImpuestosDeCompra
{
    public static string Clase(int kind) => kind switch
    {
        1 => "IVA", 2 => "INC", 3 => "ReteFuente", 4 => "ReteIVA", 5 => "ReteICA", 6 => "ICA", _ => "Otro",
    };

    public static string Tratamiento(int tratamiento) => tratamiento switch
    {
        1 => "Generado", 2 => "Descontable", 3 => "Al costo", 4 => "Retención practicada", 5 => "Retención sufrida", _ => "",
    };

    /// <summary>El resumen de la explicación del motor (el JSON de <c>ExplicacionTributaria</c>).</summary>
    public static string Resumen(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("Resumen", out var r) ? r.GetString() ?? "" : "";
        }
        catch (System.Text.Json.JsonException)
        {
            return "";
        }
    }
}
