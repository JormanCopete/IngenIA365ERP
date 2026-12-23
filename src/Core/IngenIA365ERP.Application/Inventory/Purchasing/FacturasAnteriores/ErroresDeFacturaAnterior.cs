using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>Los errores de la factura anterior del proveedor y de lo que se devuelve o se acredita contra ella (feature 039). (nuevo)</summary>
public static class ErroresDeFacturaAnterior
{
    /// <summary>El índice único de (proveedor, prefijo, número) entre las vivas.</summary>
    public const string IndiceDelNumero = "UK_INV_PriorSupplierInvoices_Supplier_Number";

    /// <summary>El índice único del CUFE entre las vivas.</summary>
    public const string IndiceDelCufe = "UK_INV_PriorSupplierInvoices_Cufe";

    public static Error NotFound() => new("Inventory.PriorInvoice.NotFound", "La factura anterior no existe.");

    public static Error Duplicate(string numero) => new ErrorConDatos("Inventory.PriorInvoice.Duplicate",
        $"La factura anterior {numero} de este proveedor ya está registrada: búsquela en la lista.", new { number = numero });

    /// <summary>La factura está en el ERP: se devuelve contra su recepción, no como factura anterior.</summary>
    public static Error AlreadyInErp(string numero, Guid documentPublicId, string? displayNumber) => new ErrorConDatos("Inventory.PriorInvoice.AlreadyInErp",
        $"La factura {numero} ya está registrada en el ERP ({displayNumber ?? "borrador"}): haga la devolución contra su recepción.",
        new { number = numero, document = new { publicId = documentPublicId, displayNumber } });

    /// <summary>La factura ya está en Contabilidad como factura de servicios. (nuevo)</summary>
    public static Error RegisteredAsService(string numero, string donde) => new("Inventory.PriorInvoice.RegisteredAsService",
        $"La factura {numero} de este proveedor ya está registrada en {donde}: no se registra también como factura anterior.");

    /// <summary>Se quiso registrar como compra una factura que ya está como factura anterior.</summary>
    public static Error RegisteredAsPrior(string numero, Guid priorInvoicePublicId) => new ErrorConDatos("Inventory.SupplierInvoice.RegisteredAsPrior",
        $"La factura {numero} de este proveedor está registrada como factura anterior (comprada antes del ERP): no se registra otra vez como compra.",
        new { number = numero, priorInvoicePublicId });

    public static Error InUse(IReadOnlyList<string> documentos) => new ErrorConDatos("Inventory.PriorInvoice.InUse",
        $"La factura anterior tiene devoluciones o notas vigentes ({string.Join(", ", documentos)}): anúlelas primero para corregirla.",
        new { documents = documentos });

    public static Error IssueDateInFuture() => new("Inventory.PriorInvoice.IssueDateInvalid", "La fecha de la factura anterior no puede ser futura.");

    public static Error TaxRateInvalid(int lineNumber, string campo) => new ErrorConDatos("Inventory.PriorInvoice.TaxRateInvalid",
        campo == "vat"
            ? $"Línea {lineNumber}: la tarifa de IVA no es una tarifa de IVA por porcentaje del catálogo tributario."
            : $"Línea {lineNumber}: la retención no es una tarifa de retención en la fuente o de ICA por porcentaje del catálogo tributario.",
        new { lineNumber, field = campo });

    // --------------------------------------------------------------------------------- devolución y nota --

    /// <summary>Una devolución va contra recepciones del ERP o contra facturas anteriores, no contra las dos.</summary>
    public static Error MixedOrigins() => new("Inventory.Return.MixedOrigins",
        "Una devolución va contra recepciones del ERP o contra facturas anteriores, no contra las dos: haga una devolución para cada origen.");

    public static Error FromOtherSupplier(int lineNumber, string numero) => new ErrorConDatos("Inventory.PriorInvoice.FromOtherSupplier",
        $"Línea {lineNumber}: la factura anterior {numero} es de otro proveedor.", new { lineNumber, number = numero });

    public static Error ReturnExceedsPurchased(int lineNumber, string numero, decimal purchased, decimal alreadyReturned) => new ErrorConDatos(
        "Inventory.Return.ExceedsPurchased",
        $"Línea {lineNumber}: se devuelve más de lo comprado en la factura anterior {numero} (comprado {purchased:0.####}, ya devuelto {alreadyReturned:0.####}).",
        new { lineNumber, number = numero, purchased, alreadyReturned });

    public static Error ReturnDateBeforeInvoice(string numero, DateOnly fecha) => new ErrorConDatos("Inventory.Return.DateBeforeInvoice",
        $"La devolución no puede ser anterior a la factura {numero} ({fecha:dd/MM/yyyy}).", new { number = numero, issueDate = fecha });

    /// <summary>La nota crédito de una factura anterior acredita lo que ya se devolvió contra ella.</summary>
    public static Error NoteExceedsReturned(int lineNumber, decimal returned, decimal credited) => new ErrorConDatos("Inventory.SupplierNote.ExceedsReturned",
        $"Línea {lineNumber}: la nota acredita más de lo devuelto (devuelto {returned:0.####}, ya acreditado {credited:0.####}). Confirme primero la devolución.",
        new { lineNumber, returned, credited });

    public static Error NoteAmountExceedsLine(int lineNumber, decimal remaining) => new ErrorConDatos("Inventory.SupplierNote.ExceedsInvoice",
        $"Línea {lineNumber}: la nota pasa lo que queda por acreditar de la línea de la factura anterior ({remaining:N2}).", new { lineNumber, remaining });

    /// <summary>Contra una factura anterior sólo hay nota crédito por devolución.</summary>
    public static Error OnlyCreditNote() => new("Inventory.SupplierNote.PriorInvoiceOnlyCredit",
        "Contra una factura anterior sólo se registra la nota crédito de lo devuelto.");

    /// <summary>La devolución ya tiene su nota: primero se anula la nota.</summary>
    public static Error ReturnCredited(int lineNumber, string numero) => new ErrorConDatos("Inventory.Return.AlreadyCredited",
        $"Lo devuelto en la línea {lineNumber} de la factura anterior {numero} ya tiene nota crédito: anule primero la nota.", new { lineNumber, number = numero });
}
