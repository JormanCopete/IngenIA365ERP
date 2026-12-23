namespace IngenIA365ERP.Shared.Services.Contabilidad;

/// <summary>
/// «Ver en {módulo}» (feature 009, T083): la ruta de la pantalla del módulo para el documento que
/// originó un comprobante. La API manda <c>origin.link</c> cuando lo conoce; esto es el respaldo
/// del cliente para un servidor que aún no lo calcule, y se amplía módulo a módulo (T128).
/// </summary>
public static class EnlacesDeOrigen
{
    public static string? Ruta(string? sourceType, Guid? sourcePublicId) => sourcePublicId is null ? null : sourceType switch
    {
        "PayrollRun" => $"/nomina/liquidacion?corrida={sourcePublicId}",
        "ServiceBonusRun" => $"/nomina/prima?corrida={sourcePublicId}",
        "SeveranceRun" => $"/nomina/cesantias-anuales?corrida={sourcePublicId}",
        "VacationRun" => $"/nomina/vacaciones?corrida={sourcePublicId}",
        "SettlementRun" => $"/nomina/liquidacion-definitiva/{sourcePublicId}",
        // Feature 012 (T493): Inventario (los SourceType de OrigenesDeInventario en Application).
        "InventoryDocument" => $"/inventario/documentos/{sourcePublicId}",
        // 2026-12-04 (feature 035): el comprobante de una nota de ajuste de cartera lleva a la nota.
        "AdjustmentNote" => $"/cartera/ajustes/{sourcePublicId}",
        // Feature 039: la factura de servicios que causó el comprobante.
        "ServiceInvoice" => $"/contabilidad/facturas-de-servicios/{sourcePublicId}",
        "InventoryPostingBatch" => $"/contabilidad/inventario/lotes/{sourcePublicId}",
        "InventoryProduct" => $"/inventario/productos/{sourcePublicId}",
        // Feature 013 (T0651): Cartera (los SourceType de OrigenesDeCartera en Application): el hecho en la bandeja; el resumido, su lote.
        "LendingIssuedDocument" => $"/cartera/bandeja-de-mensajes?origen={sourcePublicId}",
        "LendingPostingBatch" => $"/contabilidad/cartera/lotes/{sourcePublicId}",
        // Feature 009 E4 (T128, resto de E3): el resumido de Recaudo va a sus lotes en Contabilidad (la página no abre uno por id). El de
        // Tesorería y los hechos sueltos de los dos módulos no tienen todavía una pantalla de destino: sin enlace.
        "ReceiptsPostingBatch" => "/contabilidad/recaudo/lotes",
        _ => null,
    };
}
