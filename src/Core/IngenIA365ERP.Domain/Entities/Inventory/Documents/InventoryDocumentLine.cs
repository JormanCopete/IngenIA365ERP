using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Inventory.Documents;

/// <summary>
/// Una línea del documento genérico (<c>INV_DocumentLines</c>; feature 012, T17; data-model §5.4). Id <c>int</c>: a 5.000
/// documentos diarios de 10 líneas quedan más de cien años antes del tope. La cantidad va siempre positiva (el signo
/// lo pone la clase). Al confirmar sólo se escriben <see cref="UnitCost"/>/<see cref="TotalCost"/> de las salidas y la
/// <see cref="LocationId"/> por defecto, en la misma transacción; después la línea es tan fija como su documento
/// (lo hace cumplir <c>ApplicationDbContext.SaveChangesAsync</c>). <c>ListPrice</c>/<c>PriceListId</c> los agregó I3 (T577).
/// </summary>
public class InventoryDocumentLine : AuditableEntity
{
    public int DocumentId { get; set; }

    public InventoryDocument? Document { get; set; }

    public int LineNumber { get; set; }

    public int ProductId { get; set; }

    /// <summary>La unidad base del producto o una de sus alternas (<c>INV_UnitsOfMeasure</c>).</summary>
    public int UnitId { get; set; }

    public decimal Quantity { get; set; }

    /// <summary>Copiado de la unidad al guardar; 1 en la base.</summary>
    public decimal Factor { get; set; } = 1m;

    public decimal QuantityBase { get; set; }

    /// <summary><c>Quantity × Factor − QuantityBase</c>, visible (FR-017).</summary>
    public decimal RoundingQuantity { get; set; }

    public decimal UnitPrice { get; set; }

    /// <summary>Precio de la lista aplicada, tal como está en la lista (I3, T577; FR-053).</summary>
    public decimal? ListPrice { get; set; }

    /// <summary><c>INV_PriceLists</c>: la lista que resolvió <c>ResolutorDeListaDePrecios</c> (I3).</summary>
    public int? PriceListId { get; set; }

    /// <summary>Copia de <c>INV_PriceLists.IncludesTaxes</c> de la lista aplicada; se usa desde I3.</summary>
    public bool ListPriceIncludesTaxes { get; set; }

    public decimal GrossAmount { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal NetAmount { get; set; }

    public decimal? UnitCost { get; set; }

    public decimal? TotalCost { get; set; }

    public int? LocationId { get; set; }

    public int? ToLocationId { get; set; }

    /// <summary>Nace en I1 sin FK; <c>ComercioAmpliado</c> (I6) agrega la FK a <c>INV_Lots</c> (data-model §3.0).</summary>
    public int? LotId { get; set; }

    public Catalog.Lot? Lot { get; set; }

    /// <summary>Nace en I1 sin FK; <c>ComercioAmpliado</c> (I6) agrega la FK a <c>INV_Serials</c> (data-model §3.0).</summary>
    public int? SerialId { get; set; }

    public Catalog.Serial? Serial { get; set; }

    public int? AdjustmentCauseId { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// 2026-11-18 (feature 020, pedido del dueño): la referencia de lo que la línea vende cuando el producto la pide —la placa del vehículo
    /// de un servicio de Transporte—. Comercial no sabe qué es: la valida y la deja canónica el puerto <c>IReferenciaDeLineaDeVenta</c>. (nuevo)
    /// </summary>
    public string? ItemReference { get; set; }

    /// <summary>
    /// Nota del proveedor (US9, T342; api.md §14.5): la línea cambia el precio de lo recibido y deja un ajuste de costo
    /// <c>PriceDifference</c> sobre la recepción. Falso en toda otra clase. (nuevo)
    /// </summary>
    public bool AffectsCost { get; set; }

    /// <summary>
    /// Feature 039: la línea de la <b>factura anterior</b> del proveedor (<c>INV_PriorSupplierInvoiceLines</c>, una factura que el ERP no compró)
    /// que devuelve esta línea de devolución o que corrige esta línea de nota. Nula cuando el origen es una recepción o una factura del ERP, que
    /// va por <c>INV_DocumentLineLinks</c>. Lo devuelto y lo acreditado se suman por ella: no hay contadores guardados. (nuevo)
    /// </summary>
    public int? PriorInvoiceLineId { get; set; }
}
