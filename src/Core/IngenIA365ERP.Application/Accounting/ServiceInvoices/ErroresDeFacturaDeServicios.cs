using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Inventory.Purchasing;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>Los errores de las facturas de servicios (feature 039, frente D), en español y accionables (Principio VIII). (nuevo)</summary>
public static class ErroresDeFacturaDeServicios
{
    private const string P = "Accounting.ServiceInvoice.";

    public static readonly Error NotFound = new(P + "NotFound", "No existe esa factura de servicios.");
    public static readonly Error NotDraft = new(P + "NotDraft", "La factura ya no es un borrador: anúlela o registre una nota si hay que corregirla.");
    public static readonly Error NotConfirmed = new(P + "NotConfirmed", "Sólo se anula una factura confirmada; un borrador se descarta.");
    public static readonly Error SupplierRequired = new(P + "SupplierRequired", "Elija el proveedor.");
    public static readonly Error SupplierNotFound = new(P + "SupplierNotFound", "No existe ese proveedor o está eliminado.");
    public static readonly Error NumberRequired = new(P + "NumberRequired", "Escriba el número de la factura del proveedor.");
    public static readonly Error CufeInvalid = new(P + "CufeInvalid", "El CUFE son 96 caracteres hexadecimales.");
    public static readonly Error BranchNotFound = new(P + "BranchNotFound", "No existe esa sucursal.");
    public static readonly Error MunicipalityNotFound = new(P + "MunicipalityNotFound", "No existe ese municipio.");
    public static readonly Error WithholdingConceptNotFound = new(P + "WithholdingConceptNotFound", "No existe ese concepto de retención.");
    public static readonly Error CostCenterNotFound = new(P + "CostCenterNotFound", "No existe ese centro de costo.");
    public static readonly Error CorrectsRequired = new(P + "CorrectsRequired", "Elija la factura que corrige la nota.");
    public static readonly Error CorrectsInvalid = new(P + "CorrectsInvalid", "La nota se registra contra una factura de servicios confirmada del mismo proveedor.");
    public static readonly Error SourceFileMismatch = new(P + "SourceFileMismatch", "El archivo es de otra factura: suba el XML o el ZIP de ésta.");

    public static Error AccountNotFound(int linea, string codigo) => new(P + "AccountNotFound",
        linea == 0 ? $"No existe la cuenta {codigo}." : $"Línea {linea}: no existe la cuenta {codigo}.");

    public static Error DueDateInvalid(DateOnly emision) => new(P + "DueDateInvalid",
        $"El vencimiento no puede ser anterior a la emisión ({emision:dd/MM/yyyy}); a crédito es obligatorio.");

    public static Error IssueDateInFuture(DateOnly hoy) => new(P + "IssueDateInFuture", $"La fecha de emisión no puede ser posterior a hoy ({hoy:dd/MM/yyyy}).");

    public static Error Duplicate(string numero, string donde) => new(P + "Duplicate", $"La factura {numero} de este proveedor ya está registrada en {donde}.");

    /// <summary>Todo lo que falta junto: el mensaje resume lo primero y <c>data.issues</c> lo trae completo.</summary>
    public static Error NotReady(IReadOnlyList<ServiceInvoiceIssueDto> faltas)
    {
        var bloquean = faltas.Where(f => f.Blocks).ToList();
        var resto = bloquean.Count > 3 ? $" (y {bloquean.Count - 3} más)" : string.Empty;
        return new ErrorConDatos(P + "NotReady", string.Join(" · ", bloquean.Take(3).Select(f => f.Message)) + resto, new { issues = bloquean });
    }

    public static Error NoteExceedsInvoice(decimal queda) => new(P + "NoteExceedsInvoice", $"La nota pasa lo que queda de la factura ({queda:N2}).");

    public static Error TakenByTreasury(string orden) => new(P + "TakenByTreasury",
        $"Tesorería ya la tomó para pagarla (orden {orden}): anule o reverse esa orden primero, o registre una nota crédito.");

    public static Error AlreadyPaid(decimal pagado) => new(P + "AlreadyPaid",
        $"El libro ya tiene {pagado:N2} aplicados a esta factura: reverse ese pago primero, o registre una nota crédito.");

    public static Error HasNotes(string notas) => new(P + "HasNotes", $"La factura tiene notas registradas ({notas}): anúlelas o descártelas primero.");

    // -------------------------------------------------------------------------- documento soporte (feature 039, D2) --

    public static readonly Error IsReplacement = new(P + "IsReplacement",
        "Este borrador reemplaza un documento que la DIAN rechazó: termínelo desde Ventas > Documentos electrónicos, donde toma el mismo número.");
    public static readonly Error NotIssuable = new(P + "NotIssuable", "Ese documento no se emite a la DIAN o no está confirmado.");
    public static readonly Error AdjustmentNotVoidable = new(P + "AdjustmentNotVoidable", "Una nota de ajuste que ya se envió a la DIAN no se anula: registre un documento soporte nuevo si hace falta.");
    public static readonly Error CorrectionConceptRequired = new(P + "CorrectionConceptRequired", "Elija el motivo de la nota de ajuste según la lista de la DIAN.");
    public static readonly Error SupportNoHeader = new(P + "SupportNoHeader",
        "El documento soporte no lleva descuento ni cargo de cabecera ni un total distinto del de sus líneas: póngalos en las líneas.");
    public static readonly Error SupportLineInvalid = new(P + "SupportLineInvalid", "Cada línea del documento soporte lleva cantidad y valor mayores que cero.");
    public static readonly Error ReplacementSupplierFixed = new(P + "ReplacementSupplierFixed", "Un reemplazo conserva el proveedor, la clase y la fecha del documento rechazado.");

    public static Error ServiceDateOutOfWeek(DateOnly desde, DateOnly hasta) => new(P + "ServiceDateOutOfWeek",
        $"En un documento soporte semanal el día de cada línea va entre el {desde:dd/MM/yyyy} y el {hasta:dd/MM/yyyy}.");

    public static Error SupportDocumentRequired(string proveedor) => new(P + "SupportDocumentRequired",
        $"{proveedor} no figura como obligado a facturar: registre un documento soporte. Si sí factura, márquelo en su ficha o escriba el CUFE de la factura.");

    public static Error SupplierObligated(string proveedor) => new(P + "SupplierObligated",
        $"{proveedor} está obligado a facturar: pídale su factura electrónica y regístrela; no se le hace documento soporte.");

    public static Error SupportPrefixAmbiguous(string prefijos) => new(P + "SupportPrefixAmbiguous",
        $"Hay varias resoluciones de documento soporte vigentes ({prefijos}): elija el prefijo de Contabilidad en Facturas de servicios > Configuración.");

    public static Error ContingencyOpen(string canal) => new(P + "ContingencyOpen",
        $"Hay una contingencia abierta en el canal {canal}: el documento soporte se confirma cuando se cierre.");

    public static Error SupportRejected(string numero) => new(P + "SupportRejected",
        $"La DIAN rechazó {numero}: corríjalo, reemplácelo o anúlelo en Ventas > Documentos electrónicos, con su mismo número.");

    // -------------------------------------------------------------------------------- eventos RADIAN (feature 039, D3) --

    /// <summary>Los códigos de las transiciones, comunes con Compras, dichos para un servicio.</summary>
    public static Error Radian(string codigo) => new(codigo, codigo switch
    {
        TransicionesDeEventoRadian.CodigoFueraDeOrden => "El recibo del servicio (032) exige primero el acuse de recibo (030).",
        TransicionesDeEventoRadian.CodigoFechaInvalida => "La fecha del evento va entre la emisión de la factura y hoy.",
        TransicionesDeEventoRadian.CodigoYaRegistrado => "Ese evento ya está registrado, emitido o en emisión; un registro hecho por fuera se corrige.",
        _ => "Los eventos RADIAN sólo aplican a una factura electrónica a crédito, confirmada y pendiente de ellos.",
    });

    /// <summary>Quien intenta tocar el comprobante desde Comprobantes: lo gobierna la factura.</summary>
    public static Error VoucherOwned(string numero, Guid factura) => new ErrorConDatos("Accounting.Document.ServiceInvoiceOwned",
        $"El comprobante es de la factura de servicios {numero}: corríjala, descártela o anúlela en Contabilidad > Facturas de servicios.",
        new { serviceInvoicePublicId = factura });

    public static Error ParameterAccountInvalid(string codigo) => new("Parameters.ValueInvalid",
        $"La cuenta {codigo} no existe, no recibe movimiento o está inactiva: escriba el código de una auxiliar activa del plan.");

    public static Error ParameterCodeUnknown(string que, string codigo) => new("Parameters.ValueInvalid", $"No existe {que} {codigo}.");
}
