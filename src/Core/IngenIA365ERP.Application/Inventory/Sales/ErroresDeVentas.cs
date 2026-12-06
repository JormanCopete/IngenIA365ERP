using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Domain.Enums.Inventory;

namespace IngenIA365ERP.Application.Inventory.Sales;

/// <summary>
/// Los errores de las ventas y notas de oficina (feature 012, I3, T608–T612; contracts/api.md §18.5, §22.5). Un solo catálogo: el
/// mismo código, mensaje y <c>data</c> en el borrador (como <c>issue</c>) y en la confirmación. <c>Inventory.Sales.SalespersonInvalid</c>
/// vive en <c>ErroresDelPos</c> (lo comparte el POS). (nuevo)
/// </summary>
public static class ErroresDeVentas
{
    public const string FiscalClassMismatchCode = "Inventory.Sales.FiscalClassMismatch";
    public const string PersonInactiveCode = "Inventory.Sales.PersonInactive";
    public const string NotReadyCode = "ElectronicInvoicing.NotReady";
    public const string CreditNoteClassMismatchCode = "Inventory.CreditNote.ClassMismatch";
    public const string ExceedsRemainingCode = "Inventory.CreditNote.ExceedsRemaining";
    public const string CreditNoteOriginInvalidCode = "Inventory.CreditNote.OriginInvalid";
    public const string CorrectionConceptRequiredCode = "Inventory.CreditNote.CorrectionConceptRequired";
    public const string RefundMeansNotAllowedCode = "Payments.RefundMeansNotAllowed";
    public const string FiscalUseCorrectionCode = "Inventory.Document.FiscalUseCorrection";
    public const string RefundExceedsCashCode = "Inventory.CreditNote.RefundExceedsCash";

    /// <summary>La ruta de las notas de venta (§18.3): la corrección de un fiscal emitido.</summary>
    public const string RutaDeNotas = "/api/inventory/sales/credit-notes";

    /// <summary>El tipo pide una clase distinta de la que permite el veredicto de <see cref="GuardiaDeEmisionFiscal"/> (§18.2).</summary>
    public static Error FiscalClassMismatch(DocumentClass clase, EvaluacionFiscal evaluacion) => new ErrorConDatos(FiscalClassMismatchCode,
        evaluacion.Veredicto == VeredictoFiscal.NonElectronic
            ? $"La cooperativa no está obligada a facturar electrónicamente: use un tipo de comprobante no electrónico, no uno de clase {clase}."
            : $"El tipo de documento es de clase {clase}, que no corresponde a la forma de emisión de la cooperativa.",
        new { verdict = evaluacion.Veredicto.ToString(), allowedClasses = evaluacion.ClasesAdmitidas.Select(c => c.ToString()).ToList() });

    /// <summary>La guardia fiscal bloqueó: ninguna venta fiscal confirma hasta completar lo que falta (§24.3).</summary>
    public static Error NotReady(EvaluacionFiscal evaluacion) => new ErrorConDatos(NotReadyCode,
        "La cooperativa todavía no puede emitir documentos de venta: " + string.Join(" ", evaluacion.Motivos.Select(m => m.Message)),
        new { missing = evaluacion.Motivos.Select(m => new { code = m.Code, message = m.Message, where = m.Where, permission = m.Permission, whoFixes = new { page = m.Page, permission = m.Permission } }).ToList() });

    /// <summary>Venta de contado a una persona inactiva con <c>Ventas.PersonaInactivaDeContado = Bloquear</c> (§18.2).</summary>
    public static Error PersonInactive(string nombre) => new ErrorConDatos(PersonInactiveCode,
        $"{nombre} está inactiva: la política de la cooperativa no permite venderle de contado.", new { name = nombre });

    /// <summary>La nota no es de la clase que corresponde a su original (§18.3).</summary>
    public static Error CreditNoteClassMismatch(DocumentClass originClass, DocumentClass expectedClass) => new ErrorConDatos(CreditNoteClassMismatchCode,
        $"La nota de un documento {originClass} es de clase {expectedClass}: elija un tipo de esa clase.",
        new { originClass = originClass.ToString(), expectedClass = expectedClass.ToString() });

    /// <summary>El original no admite nota: no es una venta confirmada de las clases de §18.3. (nuevo)</summary>
    public static Error CreditNoteOriginInvalid() => new(CreditNoteOriginInvalidCode,
        "Sólo se hace nota sobre una factura, un documento equivalente POS o un comprobante de venta confirmado.");

    /// <summary>La nota electrónica exige el concepto de corrección del catálogo DIAN (§18.3). (nuevo)</summary>
    public static Error CorrectionConceptRequired() => new(CorrectionConceptRequiredCode,
        "Indique el concepto de corrección de la DIAN: la nota electrónica lo exige.");

    /// <summary>Lo que queda por acreditar de una línea del original (<c>data.lines[]</c>).</summary>
    public sealed record Restante(Guid OriginLinePublicId, decimal RemainingQuantity, decimal RemainingAmount);

    /// <summary>Alguna línea acredita más de lo que queda (original − notas confirmadas o en aprobación) (§18.3).</summary>
    public static Error ExceedsRemaining(IReadOnlyList<Restante> lineas) => new ErrorConDatos(ExceedsRemainingCode,
        "La nota acredita más de lo que queda por acreditar en el documento original.", new { lines = lineas });

    /// <summary>Reintegro por un medio distinto de los de la venta sin <c>Inventory.Sales.RefundOtherMeans</c> (§18.3, 422 y no 404).</summary>
    public static Error RefundMeansNotAllowed(string meansCode) => new ErrorConDatos(RefundMeansNotAllowedCode,
        $"El reintegro va por el mismo medio de la venta; {meansCode} no fue un medio de esa venta y reintegrar por otro medio exige permiso.",
        new { paymentMeansCode = meansCode });

    /// <summary>
    /// 2026-12-05: el reintegro en efectivo de la nota supera lo que tiene la caja de quien la hace (<see cref="EfectivoParaReintegros"/>). La caja
    /// quedaría en negativo y no cerraría. (nuevo)
    /// </summary>
    /// <remarks>
    /// Con <paramref name="includesReceipts"/> (la caja unida a Recaudo que concentra el efectivo, 2026-12-05) lo disponible ya suma lo de la sesión de
    /// Recaudo, que el sistema trae solo: lo que falta tiene que entrar a Recaudo o devolverse por otro medio.
    /// </remarks>
    public static Error RefundExceedsCash(string cashRegisterCode, string meansCode, decimal available, decimal refund, bool includesReceipts = false) =>
        new ErrorConDatos(RefundExceedsCashCode, includesReceipts
            ? $"La caja {cashRegisterCode} y su caja de Recaudo tienen {available:N0} en {meansCode} y la nota devuelve {refund:N0}: faltan {refund - available:N0}. "
              + "Antes de confirmar, entre el efectivo a la caja de Recaudo (sacado de la caja fuerte o recibido de otra caja en Recaudo → Mi caja); o devuelva "
              + "por otro medio."
            : $"La caja {cashRegisterCode} tiene {available:N0} en {meansCode} y la nota devuelve {refund:N0}: faltan {refund - available:N0}. Antes de confirmar, "
              + "pida al cajero que tiene el dinero un «Traslado a otra caja» hacia esta caja (Punto de venta → Movimientos de caja) o registre un "
              + "«Ingreso de base» desde la caja fuerte; o devuelva por otro medio.",
            new { cashRegisterCode, paymentMeansCode = meansCode, available, refund, missing = refund - available, includesReceipts });

    /// <summary>
    /// 2026-12-05: el mismo rechazo que <see cref="RefundExceedsCash"/> para la caja que cuenta el efectivo a ciegas (<c>Caja.CierreCiego</c>): no dice
    /// cuánto hay ni cuánto falta, así el aviso del borrador no le revela al cajero lo esperado. (nuevo)
    /// </summary>
    public static Error RefundExceedsCashSinCifra(string cashRegisterCode, string meansCode, bool includesReceipts = false) =>
        new ErrorConDatos(RefundExceedsCashCode, includesReceipts
            ? $"La caja {cashRegisterCode} y su caja de Recaudo no tienen el {meansCode} que devuelve la nota. Antes de confirmar, entre el efectivo a la caja "
              + "de Recaudo (sacado de la caja fuerte o recibido de otra caja en Recaudo → Mi caja); o devuelva por otro medio."
            : $"La caja {cashRegisterCode} no tiene el {meansCode} que devuelve la nota. Antes de confirmar, pida al cajero que tiene el dinero un «Traslado a "
              + "otra caja» hacia esta caja (Punto de venta → Movimientos de caja) o registre un «Ingreso de base» desde la caja fuerte; o devuelva por otro medio.",
            new { cashRegisterCode, paymentMeansCode = meansCode, includesReceipts, blindCount = true });

    /// <summary>
    /// 2026-12-05: a la caja unida le falta efectivo para la devolución y quien confirma no ve la sesión de Recaudo que lo tiene (otra oficina o sin
    /// alcance), así que el sistema no lo puede traer. (nuevo)
    /// </summary>
    public static Error RefundNeedsReceiptsScope(string cashRegisterCode, string meansCode, decimal available, decimal refund, bool blindCount = false) =>
        blindCount
            ? new ErrorConDatos(RefundExceedsCashCode,
                $"La caja {cashRegisterCode} no tiene el {meansCode} que devuelve la nota. El efectivo de esta caja pasó a Recaudo y usted no tiene acceso a "
                + "esa caja de Recaudo, así que el sistema no lo puede traer. Pida que confirme la nota alguien con acceso a la caja de Recaudo de esa "
                + "oficina, o devuelva por otro medio.",
                new { cashRegisterCode, paymentMeansCode = meansCode, includesReceipts = true, receiptsOutOfScope = true, blindCount = true })
            : RefundNeedsReceiptsScopeConCifras(cashRegisterCode, meansCode, available, refund);

    private static Error RefundNeedsReceiptsScopeConCifras(string cashRegisterCode, string meansCode, decimal available, decimal refund) =>
        new ErrorConDatos(RefundExceedsCashCode,
            $"La caja {cashRegisterCode} tiene {available:N0} en {meansCode} y la nota devuelve {refund:N0}: faltan {refund - available:N0}. El efectivo de "
            + "esta caja pasó a Recaudo y usted no tiene acceso a esa caja de Recaudo, así que el sistema no lo puede traer. Pida que confirme la nota "
            + "alguien con acceso a la caja de Recaudo de esa oficina, o devuelva por otro medio.",
            new { cashRegisterCode, paymentMeansCode = meansCode, available, refund, missing = refund - available, includesReceipts = true, receiptsOutOfScope = true });

    /// <summary>Un fiscal emitido no se anula con documento contrario: se corrige con su nota (FR-066, §18.2).</summary>
    public static Error FiscalUseCorrection(DocumentClass originClass)
    {
        var (correccion, ruta) = originClass switch
        {
            DocumentClass.PosEquivalentDocument => (DocumentClass.PosAdjustmentNote, RutaDeNotas),
            DocumentClass.SupportDocument => (DocumentClass.SupportDocumentAdjustmentNote, RutaDeDocumentosSoporte),
            _ => (DocumentClass.CreditNote, RutaDeNotas),
        };
        return new ErrorConDatos(FiscalUseCorrectionCode,
            "Un documento fiscal emitido no se anula con un documento contrario: se corrige con su nota de anulación total.",
            new { correctionClass = correccion.ToString(), route = ruta, totalVoid = true });
    }

    /// <summary>La ruta del documento soporte y su nota de ajuste (§14.7).</summary>
    public const string RutaDeDocumentosSoporte = "/api/inventory/purchases/support-documents";

    /// <summary>
    /// Un fiscal <b>rechazado</b> por la DIAN no está expedido: no se anula ni se corrige con nota, se resuelve por los casos a, b y c de §24.5
    /// (<c>data.route</c> al documento electrónico). (nuevo, I4 T738)
    /// </summary>
    public static Error FiscalUseCorrectionRejected(Guid electronicDocumentPublicId) => new ErrorConDatos(FiscalUseCorrectionCode,
        "La DIAN rechazó el documento: no está expedido. Se corrige, se reemplaza o se cancela desde Documentos electrónicos.",
        new
        {
            route = $"/api/electronic-invoicing/documents/{electronicDocumentPublicId}",
            cases = new[] { "correct", "replacement-draft", "replace", "cancel" },
        });

    /// <summary>
    /// El documento se envió a la DIAN y no tiene respuesta: ni se anula ni se corrige hasta saberla (se consulta con
    /// <c>query-status</c>). (nuevo, I4 T738)
    /// </summary>
    public static Error AwaitingResponse(Guid electronicDocumentPublicId) => new ErrorConDatos(
        IngenIA365ERP.Domain.ElectronicInvoicing.TransicionesDelDocumentoElectronico.CodigoEsperaRespuesta,
        "El documento se envió a la DIAN y todavía no tiene respuesta: consulte su estado antes de corregirlo.",
        new { status = "Sent", electronicDocumentPublicId });
}
