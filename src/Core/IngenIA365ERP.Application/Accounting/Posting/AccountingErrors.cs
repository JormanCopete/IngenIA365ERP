using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Accounting.Posting;

/// <summary>Gravedad de una infracción de línea: los avisos se muestran y no impiden contabilizar (U3).</summary>
public enum Severidad { Error = 1, Aviso = 2 }

/// <summary>
/// Una infracción de una línea del comprobante, con el campo al que pertenece para que la pantalla
/// la señale. <c>LineNumber</c> 0 es una infracción del encabezado (fecha, tipo, cuadre).
/// </summary>
public sealed record ErrorDeLinea(int LineNumber, string Field, string Code, string Message, Severidad Severidad = Severidad.Error, string? AccountCode = null)
{
    public bool Bloquea => Severidad == Severidad.Error;
    public bool EsDeEncabezado => LineNumber <= 0;

    /// <summary>Como <see cref="Error"/> de un <see cref="Result"/>: los de línea llevan <c>data</c> (FR-041); los de encabezado van tal cual.</summary>
    public Error ComoError() => EsDeEncabezado
        ? new Error(Code, Message)
        : new ErrorConDatos(Code, $"Línea {LineNumber}: {Message}",
            new { lineNumber = LineNumber, field = Field, accountCode = AccountCode, rule = Code, severity = Severidad.ToString() });

    public static ErrorDeLinea DeEncabezado(Error error, string field) => new(0, field, error.Code, error.Message);
}

/// <summary>
/// Códigos de error del módulo contable (feature 009, contracts/contabilizacion.md §2 y
/// contracts/api.md). Mensajes en español y accionables (Principio VIII); los de línea llevan
/// <c>lineNumber</c>, <c>accountCode</c> y <c>rule</c> en <c>data</c> (FR-041).
/// </summary>
public static class AccountingErrors
{
    // ---- estado general ----
    public static readonly Error NotInitialized = new("Accounting.NotInitialized",
        "La contabilidad no está iniciada. La inicia quien tenga el permiso Accounting.Setup.Manage (Contabilidad › Configuración inicial).");

    // ---- tipos de comprobante ----
    public static Error VoucherTypeNotFound(string code) =>
        new("Accounting.VoucherType.NotFound", $"No existe el tipo de comprobante {code}.");
    public static Error VoucherTypeInactive(string code) =>
        new("Accounting.VoucherType.Inactive", $"El tipo de comprobante {code} está inactivo.");
    public static Error VoucherTypeNotAllowedForModule(string code, string module) =>
        new("Accounting.VoucherType.NotAllowedForModule", $"El tipo de comprobante {code} no puede usarlo {NombreDeModulo(module)}.");
    public static Error VoucherTypeSeeded(string code) =>
        new("Accounting.VoucherType.Seeded", $"El tipo {code} viene sembrado: no se elimina ni cambia de uso.");
    public static readonly Error CrossDocumentTypeNotFound = new("Accounting.CrossDocumentType.NotFound", "No existe ese tipo de documento cruce.");
    public static Error VoucherTypeCodeDuplicate(string code) =>
        new("Accounting.VoucherType.CodeDuplicate", $"Ya existe el tipo de comprobante {code}.");

    // ---- períodos ----
    public static Error PeriodNotFound(DateOnly date) =>
        new("Accounting.Period.NotFound", $"No existe un período contable para {date:yyyy-MM}. Abra el ejercicio en Contabilidad › Períodos.");
    public static Error PeriodClosed(DateOnly date) =>
        new("Accounting.Period.Closed", $"El período contable {date:yyyy-MM} está cerrado: no se puede contabilizar con esa fecha.");
    /// <summary>2026-12-02 (pedido del dueño): un comprobante digitado lleva siempre descripción.</summary>
    public static readonly Error DescriptionRequired = new("Accounting.Document.DescriptionRequired", "Escriba la descripción del comprobante: qué registra.");
    public static Error DateInFuture(DateOnly date) =>
        new("Accounting.Date.InFuture", $"La fecha {date:yyyy-MM-dd} es posterior a hoy.");
    public static readonly Error PeriodHasDrafts = new("Accounting.Period.HasDrafts",
        "El período tiene comprobantes en borrador: contabilícelos o descártelos antes de cerrar.");
    public static readonly Error PeriodAlreadyClosed = new("Accounting.Period.AlreadyClosed", "El período ya está cerrado.");
    public static readonly Error PeriodNotClosed = new("Accounting.Period.NotClosed", "El período no está cerrado.");
    public static readonly Error ReasonRequired = new("Accounting.ReasonRequired", "Indique el motivo.");
    public static readonly Error FiscalYearPeriodsOpen = new("Accounting.FiscalYear.PeriodsOpen",
        "Cierre los doce períodos antes de cerrar el ejercicio.");
    public static readonly Error FiscalYearPreviousOpen = new("Accounting.FiscalYear.PreviousOpen",
        "El ejercicio anterior sigue abierto: ciérrelo primero.");
    public static readonly Error FiscalYearResultAccountMissing = new("Accounting.FiscalYear.ResultAccountMissing",
        "Defina la cuenta de resultado del ejercicio en Contabilidad › Configuración antes de cerrar el año.");
    public static readonly Error FiscalYearNotFound = new("Accounting.FiscalYear.NotFound", "No existe ese ejercicio.");
    public static readonly Error FiscalYearAlreadyExists = new("Accounting.FiscalYear.AlreadyExists", "Ese ejercicio ya existe.");
    public static readonly Error FiscalYearNotClosed = new("Accounting.FiscalYear.NotClosed", "El ejercicio no está cerrado.");
    public static readonly Error FiscalYearAlreadyClosed = new("Accounting.FiscalYear.AlreadyClosed", "El ejercicio ya está cerrado.");
    public static readonly Error FiscalYearNotLast = new("Accounting.FiscalYear.NotLast",
        "Sólo se reabre el último ejercicio cerrado: el siguiente ya está cerrado y su cierre se apoya en éste.");
    public static Error ClosingDateInvalid(DateOnly esperada) =>
        new("Accounting.Closing.DateInvalid", $"El cierre se fecha el último día del ejercicio: {esperada:yyyy-MM-dd}.");

    // ---- documento ----
    public static Error DocumentUnbalanced(decimal difference) =>
        new("Accounting.Document.Unbalanced", $"El comprobante no cuadra: la diferencia es {difference:N2}.");
    public static readonly Error DocumentTooFewLines = new("Accounting.Document.TooFewLines", "Un comprobante lleva al menos dos líneas.");
    public static readonly Error DocumentNotFound = new("Accounting.Document.NotFound", "No existe ese comprobante.");
    public static readonly Error DocumentNotDraft = new("Accounting.Document.NotDraft", "El comprobante ya no es un borrador.");
    public static readonly Error DocumentNotPosted = new("Accounting.Document.NotPosted", "Sólo se reversa un comprobante contabilizado.");
    public static readonly Error DocumentAlreadyReversed = new("Accounting.Document.AlreadyReversed", "El comprobante ya fue reversado.");
    public static readonly Error DocumentIsReversal = new("Accounting.Document.IsReversal", "Una reversión no se reversa: reverse el original.");
    public static readonly Error DocumentIsClosing = new("Accounting.Document.IsClosing",
        "El comprobante de cierre no se reversa desde Comprobantes: reabra el ejercicio en Contabilidad › Períodos.");
    public static Error DocumentModuleOwned(string module) =>
        new("Accounting.Document.ModuleOwned", $"Este comprobante lo generó {NombreDeModulo(module)}: sólo desde ahí se anula.");
    public static readonly Error DocumentFourEyes = new("Accounting.Document.FourEyes",
        "La cooperativa exige cuatro ojos: quien contabiliza debe ser distinto de quien registró el borrador.");
    public static readonly Error DocumentManualOnly = new("Accounting.Document.ManualOnly",
        "Los borradores sólo usan tipos de comprobante manuales.");

    /// <summary>
    /// Feature 011 (research R10): descartar un borrador con soportes no los borra sin preguntar. La
    /// pantalla confirma y reintenta con <c>deleteAttachments=true</c>; <c>data.count</c> dice cuántos son.
    /// </summary>
    public static Error DocumentHasAttachments(int count) =>
        new ErrorConDatos("Accounting.Document.HasAttachments",
            count == 1
                ? "El borrador tiene 1 soporte: al descartarlo se borra y queda 90 días en la papelera."
                : $"El borrador tiene {count} soportes: al descartarlo se borran y quedan 90 días en la papelera.",
            new { count });

    /// <summary>Todas las infracciones bloqueantes juntas (FR-041): el mensaje resume las primeras y <c>data.errors</c> las trae completas.</summary>
    public static Error DocumentInvalid(IReadOnlyList<ErrorDeLinea> errores)
    {
        var bloqueantes = errores.Where(e => e.Bloquea).ToList();
        var detalle = string.Join(" · ", bloqueantes.Take(3).Select(e => e.EsDeEncabezado ? e.Message : $"línea {e.LineNumber}: {e.Message}"));
        var resto = bloqueantes.Count > 3 ? $" (y {bloqueantes.Count - 3} más)" : string.Empty;
        return new ErrorConDatos("Accounting.Document.Invalid",
            $"El comprobante tiene {bloqueantes.Count} error(es): {detalle}{resto}",
            new
            {
                errors = bloqueantes.Select(e => new
                {
                    lineNumber = e.LineNumber, field = e.Field, accountCode = e.AccountCode, rule = e.Code, message = e.Message, severity = e.Severidad.ToString(),
                }).ToList(),
            });
    }

    // ---- líneas (contrato §2, reglas 4 a 10) ----
    public static ErrorDeLinea LineAmountInvalid(int line) =>
        Linea(line, "Debit", "Accounting.Line.AmountInvalid", "Cada línea lleva débito o crédito mayor que cero, con dos decimales, nunca ambos.");
    public static ErrorDeLinea LineAccountNotFound(int line, string code) =>
        Linea(line, "Account", "Accounting.Line.AccountNotFound", $"La cuenta {code} no existe.", code);
    public static ErrorDeLinea LineAccountNotMovement(int line, string code) =>
        Linea(line, "Account", "Accounting.Line.AccountNotMovement", $"La cuenta {code} no es de movimiento; use una de sus auxiliares.", code);
    public static ErrorDeLinea LineAccountInactive(int line, string code) =>
        Linea(line, "Account", "Accounting.Line.AccountInactive", $"La cuenta {code} está inactiva.", code);
    public static ErrorDeLinea LineAccountNotEnabledForModule(int line, string code, string module) =>
        Linea(line, "Account", "Accounting.Line.AccountNotEnabledForModule", $"La cuenta {code} no está habilitada para {NombreDeModulo(module)}.", code);
    public static ErrorDeLinea LineBranchRequired(int line, string code) =>
        Linea(line, "Branch", "Accounting.Line.BranchRequired", $"La cuenta {code} exige elegir la sucursal.", code);
    public static ErrorDeLinea LineBranchInvalid(int line) =>
        Linea(line, "Branch", "Accounting.Line.BranchInvalid", "La sucursal no existe o está inactiva.");
    public static ErrorDeLinea LineBranchOutOfScope(int line) =>
        Linea(line, "Branch", "Accounting.Line.BranchOutOfScope", "Esa sucursal no está entre las asignadas a su usuario.");
    public static ErrorDeLinea LineThirdPartyRequired(int line, string code) =>
        Linea(line, "Person", "Accounting.Line.ThirdPartyRequired", $"La cuenta {code} exige tercero.", code);
    public static ErrorDeLinea LineThirdPartyInvalid(int line) =>
        Linea(line, "Person", "Accounting.Line.ThirdPartyInvalid", "El tercero no existe, está inactivo o fue eliminado.");
    public static ErrorDeLinea LineCrossDocumentRequired(int line, string code) =>
        Linea(line, "CrossDocument", "Accounting.Line.CrossDocumentRequired", $"La cuenta {code} exige documento cruce (tipo y número).", code);
    public static ErrorDeLinea LineCrossDocumentTypeInvalid(int line, string type) =>
        Linea(line, "CrossDocument", "Accounting.Line.CrossDocumentTypeInvalid", $"El tipo de documento cruce {type} no existe o está inactivo.");
    public static ErrorDeLinea LineCostCenterRequired(int line, string code) =>
        Linea(line, "CostCenter", "Accounting.Line.CostCenterRequired", $"La cuenta {code} exige centro de costo.", code);
    public static ErrorDeLinea LineCostCenterNotAllowed(int line, string code) =>
        Linea(line, "CostCenter", "Accounting.Line.CostCenterNotAllowed", $"La cuenta {code} no maneja centro de costo.", code);
    public static ErrorDeLinea LineCostCenterInvalid(int line) =>
        Linea(line, "CostCenter", "Accounting.Line.CostCenterInvalid", "El centro de costo no existe o está inactivo.");
    public static ErrorDeLinea LineTaxBaseRequired(int line, string code) =>
        Linea(line, "TaxBase", "Accounting.Line.TaxBaseRequired", $"La cuenta {code} es de impuesto: indique la base gravable.", code);
    public static ErrorDeLinea LineTaxAmountDiffers(int line, string code, decimal esperado) =>
        Linea(line, "TaxBase", "Accounting.Line.TaxAmountDiffers", $"Base × tarifa da {esperado:N2}; difiere del valor de la línea.", code, Severidad.Aviso);
    public static ErrorDeLinea LineTaxAmountMismatch(int line, string code, decimal esperado, decimal tolerancia) =>
        Linea(line, "TaxBase", "Accounting.Line.TaxAmountMismatch", $"Base × tarifa da {esperado:N2} y la diferencia supera la tolerancia de {tolerancia:N2}.", code);
    public static ErrorDeLinea LineTaxRateMissing(int line, string code) =>
        Linea(line, "TaxBase", "Accounting.Line.TaxRateMissing", $"La cuenta {code} no tiene tarifa vigente para la fecha.", code);

    // ---- parametrización y elegibilidad (otros módulos, FR-016) ----
    public static Error AccountNotEligible(string code, string module, string rule) =>
        new ErrorConDatos("Accounting.Account.NotEligible", $"La cuenta {code} no sirve para {NombreDeModulo(module)}: {rule}.",
            new { accountCode = code, module, rule });
    public static Error ParameterizationMissing(string module, string que) =>
        new("Accounting.Parameterization.Missing", $"{NombreDeModulo(module)} no tiene configurada {que}. Configúrela antes de continuar.");
    public static Error InstitutionalLinkMissing(string entidad) =>
        new("Accounting.Parameterization.InstitutionalLinkMissing", $"{entidad} no tiene persona vinculada como tercero (Personas). Vincúlela antes de continuar.");

    // ---- cuentas ----
    public static Error AccountNotFound(string code) => new("Accounting.Account.NotFound", $"La cuenta {code} no existe.");
    public static Error AccountCodeInvalid(string detalle) => new("Accounting.Account.CodeInvalid", detalle);
    public static Error AccountCodeDuplicate(string code) => new("Accounting.Account.CodeDuplicate", $"Ya existe la cuenta {code}.");
    public static Error AccountLevelNotAllowed(byte level, byte movement) =>
        new("Accounting.Account.LevelNotAllowed", $"La empresa trabaja con movimiento en nivel {movement}: no se crean cuentas de nivel {level}.");
    public static Error AccountLocked(DateOnly desde) =>
        new("Accounting.Account.Locked", $"La cuenta tiene movimientos desde el {desde:yyyy-MM-dd}: sólo puede cambiar el nombre e inactivarla.");
    public static readonly Error AccountFromCatalog = new("Accounting.Account.FromCatalog",
        "Las cuentas del catálogo (niveles 1 a 4) no se editan ni se eliminan; sólo se activan o inactivan.");
    public static readonly Error AccountHasMovements = new("Accounting.Account.HasMovements",
        "La cuenta tiene movimientos: no se elimina, inactívela.");
    public static Error AccountReferenced(IReadOnlyList<Accounts.ReferenciaDeCuenta> referencias) =>
        new ErrorConDatos("Accounting.Account.Referenced",
            $"La cuenta está parametrizada en: {string.Join("; ", referencias.Select(r => $"{r.Module} › {r.Where} ({r.Detail})"))}. Cambie esas parametrizaciones o inactívela.",
            new { references = referencias });
    public static readonly Error AccountHasChildren = new("Accounting.Account.HasChildren", "La cuenta tiene auxiliares debajo: elimine o mueva esas primero.");
    public static readonly Error AccountBankNotFound = new("Accounting.Account.BankNotFound", "El banco indicado no existe.");
    public static readonly Error AccountParentNotFound = new("Accounting.Account.ParentNotFound", "La cuenta padre no existe.");
    public static readonly Error AccountNotMovement = new("Accounting.Account.NotMovement",
        "Las reglas sólo se configuran en cuentas de movimiento.");
    /// <summary>Carga masiva de auxiliares (E2, 2026-09-22): todas las filas malas juntas; nada se guarda.</summary>
    public static Error AccountsInvalid(IReadOnlyList<IngenIA365ERP.Application.Common.Imports.ErrorDeFila> errores) =>
        new ErrorConDatos("Accounting.Accounts.Invalid",
            $"El archivo tiene {errores.Count} fila(s) con error (la primera, fila {errores[0].Row}: {errores[0].Message}); no se guardó nada.",
            new { errors = errores });

    // ---- configuración ----
    public static readonly Error SetupAlreadyInitialized = new("Accounting.Setup.AlreadyInitialized", "La contabilidad ya está iniciada.");
    public static Error SetupCatalogNotFound(string code) => new("Accounting.Setup.CatalogNotFound", $"No existe el catálogo {code}.");
    public static Error SetupLengthsInvalid(string detalle) => new("Accounting.Setup.LengthsInvalid", detalle);
    public static Error SetupLocked(int auxiliares, DateOnly? primerMovimiento) =>
        new ErrorConDatos("Accounting.Setup.Locked", primerMovimiento is null
            ? $"Ya existen {auxiliares} cuenta(s) auxiliar(es): el catálogo, el nivel y las longitudes no cambian."
            : $"Ya existen {auxiliares} auxiliar(es) y hay movimientos desde el {primerMovimiento:yyyy-MM-dd}: el catálogo, el nivel y las longitudes no cambian.",
            new { companyAccounts = auxiliares, firstMovementAt = primerMovimiento });
    public static readonly Error SetupBranchNotFound = new("Accounting.Setup.BranchNotFound", "La sucursal principal no existe o está inactiva.");
    public static readonly Error SetupResultAccountNotMovement = new("Accounting.Setup.ResultAccountNotMovement",
        "La cuenta de resultado del ejercicio debe ser una cuenta de movimiento activa.");

    // ---- catálogos ----
    public static Error CatalogInvalid(IReadOnlyList<IngenIA365ERP.Application.Common.Imports.ErrorDeFila> errores) =>
        new ErrorConDatos("Accounting.Catalog.Invalid",
            $"El archivo tiene {errores.Count} fila(s) con error (la primera, fila {errores[0].Row}: {errores[0].Message}). Corríjalas y vuelva a importar; no se guardó nada.",
            new { errors = errores });
    public static readonly Error CatalogNotFound = new("Accounting.Catalog.NotFound", "No existe ese catálogo.");
    public static readonly Error CatalogNotImported = new("Accounting.Catalog.NotImported", "Sólo los catálogos importados se pueden retirar.");
    public static readonly Error CatalogInUse = new("Accounting.Catalog.InUse", "Ese catálogo es el de la empresa: no se retira.");

    // ---- apertura ----
    public static readonly Error OpeningAlreadyExists = new("Accounting.Opening.AlreadyExists",
        "Ya hay una apertura contabilizada: reverse la existente antes de cargar otra.");
    public static Error OpeningInvalid(IReadOnlyList<IngenIA365ERP.Application.Common.Imports.ErrorDeFila> errores) =>
        new ErrorConDatos("Accounting.Opening.Invalid",
            $"El archivo de apertura tiene {errores.Count} fila(s) con error (la primera, fila {errores[0].Row}: {errores[0].Message}); no se guardó nada.",
            new { errors = errores });
    public static Error OpeningDateInvalid(DateOnly esperada) =>
        new("Accounting.Opening.DateInvalid", $"La apertura se fecha el día anterior al primer período: {esperada:yyyy-MM-dd}.");
    public static Error OpeningDateOutOfRange(DateOnly propuesta, DateOnly fin) =>
        new("Accounting.Opening.DateOutOfRange",
            $"La apertura se fecha entre el {propuesta:yyyy-MM-dd} (la víspera del primer período) y el {fin:yyyy-MM-dd} (el fin del primer ejercicio): después de esa fecha un saldo ya no es inicial.");
    public static Error OpeningDateClosed(DateOnly fecha) =>
        new("Accounting.Opening.DateClosed", $"El período de {fecha:yyyy-MM} está cerrado: reábralo o elija otra fecha para la apertura.");

    // ---- Inventario por mensajes (feature 012, I2; contracts/contabilidad.md §11 y contracts/api.md §26.7) ----

    /// <summary>
    /// Lo de Inventario no se reversa por el contrato (T29, §6): cada anulación, nota o ajuste llega como un comprobante
    /// nuevo de su propio mensaje. <c>data.origin</c> nombra el documento que lo originó.
    /// </summary>
    public static Error DocumentInventoryCorrectsWithNewVoucher(string module, string? sourceType, Guid? sourcePublicId) =>
        new ErrorConDatos("Accounting.Document.InventoryCorrectsWithNewVoucher",
            "Lo que viene de Inventario no se reversa: se corrige anulando el documento o con su nota en Inventario, y llega como comprobante nuevo.",
            new { origin = new { module, moduleName = ModuloContable.Nombre(module), sourceType, sourcePublicId } });

    /// <summary>
    /// El mensaje que <c>ReverseDocumentCommand</c> da a un comprobante de Inventario (§6): el mismo código de siempre,
    /// <c>ModuleOwned</c>, con lo que hay que hacer; en un resumido, cuántos documentos reúne.
    /// </summary>
    public static string MensajeDeComprobanteDeInventario(int? documentosDelResumido) =>
        "Este comprobante lo generó Inventario: se corrige anulando el documento o con su nota en Inventario; llega como comprobante nuevo."
        + (documentosDelResumido is { } n
            ? n == 1 ? " Es un comprobante resumido y reúne 1 documento." : $" Es un comprobante resumido y reúne {n} documentos."
            : string.Empty);

    /// <summary>Cierre del mes con mensajes de Inventario sin procesar y sin reconocerlos (§8): es un aviso, no un bloqueo.</summary>
    public static Error PeriodInventoryPending(int pending, int inBatch, int rejected, DateOnly? oldestOperationDate, IReadOnlyList<string> types) =>
        new ErrorConDatos("Accounting.Period.InventoryPending",
            $"Hay {pending + inBatch + rejected} operación(es) de Inventario fechadas en el mes que Contabilidad aún no recibe ({pending} pendiente(s), {inBatch} en lote, {rejected} rechazada(s)). "
            + "Procéselas ahora o cierre de todos modos: lo que siga pendiente se rechazará por período cerrado y se recupera reabriendo el mes.",
            new { pending, inBatch, rejected, oldestOperationDate, types });

    public static Error InventoryRuleMissing(string operation, string role, object values, DateOnly date, IReadOnlyList<int> lineNumbers) =>
        new ErrorConDatos("Accounting.InventoryRule.Missing",
            $"No hay regla vigente al {date:yyyy-MM-dd} para la operación {operation} y el rol {role}. Configúrela en Contabilidad › Inventario › Matriz.",
            new { operation, role, values, date, lineNumbers });

    public static Error InventoryRuleOverlaps(object existing) =>
        new ErrorConDatos("Accounting.InventoryRule.Overlaps",
            "Ya hay una regla con las mismas dimensiones cuya vigencia se cruza con la nueva: cree una versión en vez de otra regla.",
            new { existing });

    public static Error InventoryRuleRetroactiveOverPosted(DateOnly lastPostedDate, string document) =>
        new ErrorConDatos("Accounting.InventoryRule.RetroactiveOverPosted",
            $"La versión empieza antes del {lastPostedDate:yyyy-MM-dd}, cuando ya se contabilizó {document} con la regla vigente. Póngale una fecha posterior.",
            new { lastPostedDate, document });

    public static Error InventoryRuleTaxRateMismatch(string tax, string account, decimal ruleOrAccountRate, decimal messageRate) =>
        new ErrorConDatos("Accounting.InventoryRule.TaxRateMismatch",
            $"La tarifa de {tax} en la regla o en la cuenta {account} ({ruleOrAccountRate:0.######}) no es la del documento ({messageRate:0.######}).",
            new { tax, account, ruleOrAccountRate, messageRate });

    public static Error InventoryRuleDimensionRequired(string operation, string role, string dimension) =>
        new ErrorConDatos("Accounting.InventoryRule.DimensionRequired",
            $"La operación {operation} con el rol {role} exige la dimensión {dimension}.",
            new { operation, role, dimension });

    public static Error InventoryRuleDimensionNotAllowed(string operation, string role, string dimension) =>
        new ErrorConDatos("Accounting.InventoryRule.DimensionNotAllowed",
            $"La operación {operation} con el rol {role} no admite la dimensión {dimension}.",
            new { operation, role, dimension });

    public static Error InventoryRuleDimensionCodeUnknown(string dimension, string code) =>
        new ErrorConDatos("Accounting.InventoryRule.DimensionCodeUnknown",
            $"El código {code} no existe en Inventario como {dimension}.",
            new { dimension, code });

    /// <summary>Feature 012, T507: la regla pedida no existe (o está borrada). (nuevo)</summary>
    public static readonly Error InventoryRuleNotFound = new("Accounting.InventoryRule.NotFound", "No existe esa regla de la matriz de Inventario.");

    /// <summary>Feature 012, T507: la operación no es de <c>OperacionesDeInventario</c>. (nuevo)</summary>
    public static Error InventoryRuleOperationUnknown(string operation) =>
        new ErrorConDatos("Accounting.InventoryRule.OperationUnknown",
            $"«{operation}» no es una operación de la matriz de Inventario.",
            new { operation });

    /// <summary>Feature 012, T507: el rol no es de <c>RolesDeCuenta</c> o no lo usa la operación. (nuevo)</summary>
    public static Error InventoryRuleRoleNotInOperation(string operation, string role, IReadOnlyList<string> roles) =>
        new ErrorConDatos("Accounting.InventoryRule.RoleNotInOperation",
            $"La operación {operation} no usa el rol «{role}». Admite: {string.Join(", ", roles)}.",
            new { operation, role, roles });

    /// <summary>Feature 012, T507: una vigencia que termina antes de la víspera de su inicio. (nuevo)</summary>
    public static Error InventoryRuleValidToInvalid(DateOnly validFrom, DateOnly validTo) =>
        new ErrorConDatos("Accounting.InventoryRule.ValidToInvalid",
            $"La vigencia empieza el {validFrom:yyyy-MM-dd}: no puede terminar el {validTo:yyyy-MM-dd}.",
            new { validFrom, validTo });

    /// <summary>
    /// Feature 012, I3 (T659; contracts/contabilidad.md §3.4): la cuenta del medio de un crédito provisional no exige tercero y documento
    /// cruce, y la cuenta por cobrar quedaría sin cliente ni venta que saldar. (nuevo)
    /// </summary>
    public static Error InventoryCreditAccountRequirements(string account, string? paymentMeansCode) =>
        new ErrorConDatos("Accounting.InventoryRule.CreditAccountRequirements",
            $"La cuenta {account} del medio de crédito {paymentMeansCode} debe exigir tercero y documento cruce: la venta a crédito se cobra contra el cliente y la factura.",
            new { account, paymentMeansCode });

    public static Error InventoryMessageUnbalanced(decimal difference) =>
        new ErrorConDatos("Accounting.InventoryMessage.Unbalanced",
            $"El contenido del mensaje no cuadra (diferencia {difference:N2}): es un defecto de quien lo emitió, no de la matriz.",
            new { difference });

    public static Error InventoryMessageCurrencyNotSupported(string currency, decimal exchangeRate) =>
        new ErrorConDatos("Accounting.InventoryMessage.CurrencyNotSupported",
            $"Contabilidad sólo recibe pesos colombianos con tasa 1; el mensaje viene en {currency} con tasa {exchangeRate:0.######}.",
            new { currency, exchangeRate });

    public static Error InventoryMessageWaitingForOriginal(Guid originalMessageId) =>
        new ErrorConDatos("Accounting.InventoryMessage.WaitingForOriginal",
            "El documento original todavía no está contabilizado: se reintenta cuando lo esté.",
            new { originalMessageId });

    public static Error InventoryBatchAlreadyRunning(Guid batchPublicId, long number) =>
        new ErrorConDatos("Accounting.InventoryBatch.AlreadyRunning",
            $"Ya hay un lote en curso (lote {number}): espere a que termine.",
            new { batchPublicId, number });

    // ---- Cartera por hechos: la matriz (feature 013, US7, T0641–T0643; contracts/contabilidad.md §3 y §23; api.md §23.7; data-model §10) ----

    /// <summary>Sin regla vigente para un rol con importe (§3.3, paso 5): el consumo rechaza el hecho y la validación previa lo informa.</summary>
    public static Error LendingRuleMissing(string operation, string role, object values, DateOnly date, IReadOnlyList<string> loans) =>
        new ErrorConDatos("Accounting.LendingRule.Missing",
            $"La matriz de Cartera no tiene regla vigente al {date:yyyy-MM-dd} para el hecho {operation} y el rol {role} con esas dimensiones. Configúrela en Contabilidad › Cartera › Matriz.",
            new { operation, role, values, date, loans });

    public static Error LendingRuleOverlaps(object existing) =>
        new ErrorConDatos("Accounting.LendingRule.Overlaps",
            "Ya hay una versión de esa regla vigente en esas fechas: para cambiar la cuenta agregue una versión en vez de otra regla.",
            new { existing });

    public static Error LendingRuleRetroactiveOverPosted(DateOnly lastPostedDate, string document) =>
        new ErrorConDatos("Accounting.LendingRule.RetroactiveOverPosted",
            $"La regla empezaría antes de hechos ya contabilizados ({lastPostedDate:yyyy-MM-dd}, {document}). Póngale una fecha posterior y corrija lo contabilizado con un comprobante manual.",
            new { lastPostedDate, document });

    public static Error LendingRuleDimensionRequired(string operation, string role, string dimension) =>
        new ErrorConDatos("Accounting.LendingRule.DimensionRequired",
            $"El rol {role} exige la dimensión {dimension}: indíquela (no admite «*»).",
            new { operation, role, dimension });

    public static Error LendingRuleDimensionNotAllowed(string operation, string role, string dimension) =>
        new ErrorConDatos("Accounting.LendingRule.DimensionNotAllowed",
            $"El rol {role} no admite la dimensión {dimension}: déjela en «*».",
            new { operation, role, dimension });

    public static Error LendingRuleDimensionCodeUnknown(string dimension, string code) =>
        new ErrorConDatos("Accounting.LendingRule.DimensionCodeUnknown",
            $"«{code}» no es un valor de {dimension} que Cartera conozca. Elija uno del catálogo de la matriz.",
            new { dimension, code });

    /// <summary>
    /// Feature 014, T049 (contracts/contabilidad.md §4.1; research §7, E24): una regla de un rol de captaciones o aportes con
    /// <c>lineNature = Placement</c>. El contrato lo llamaba <c>NatureMismatch</c>, pero ese código ya es el aviso de la 013 «la naturaleza de
    /// la cuenta no es la del rol». (nuevo)
    /// </summary>
    public static Error LendingRuleLineNatureMismatch(string role, string lineNature) =>
        new ErrorConDatos("Accounting.LendingRule.LineNatureMismatch",
            $"El rol {role} es de captaciones o aportes: no admite líneas de naturaleza «{lineNature}». Use Deposit o Contribution.",
            new { role, lineNature });

    /// <summary>Feature 013, T0642: la regla pedida no existe (o está borrada). (nuevo)</summary>
    public static readonly Error LendingRuleNotFound = new("Accounting.LendingRule.NotFound", "No existe esa regla de la matriz de Cartera.");

    /// <summary>Feature 013, T0642: el hecho no es de <c>OperacionesDeCartera</c> ni <c>*</c>. (nuevo)</summary>
    public static Error LendingRuleOperationUnknown(string operation) =>
        new ErrorConDatos("Accounting.LendingRule.OperationUnknown",
            $"«{operation}» no es un hecho de Cartera que pase a Contabilidad. Elija uno del catálogo de la matriz o «*».",
            new { operation });

    /// <summary>Feature 013, T0642: el rol no es de <c>RolesDeCuentaDeCartera</c> o el hecho fijado no lo usa. (nuevo)</summary>
    public static Error LendingRuleRoleNotInOperation(string operation, string role, IReadOnlyList<string> roles) =>
        new ErrorConDatos("Accounting.LendingRule.RoleNotInOperation",
            roles.Count == 0
                ? $"«{role}» no es un rol de la matriz de Cartera."
                : $"El hecho {operation} no usa el rol «{role}». Admite: {string.Join(", ", roles)}.",
            new { operation, role, roles });

    /// <summary>Feature 013, T0642: una vigencia que termina antes de la víspera de su inicio. (nuevo)</summary>
    public static Error LendingRuleValidToInvalid(DateOnly validFrom, DateOnly validTo) =>
        new ErrorConDatos("Accounting.LendingRule.ValidToInvalid",
            $"La vigencia empieza el {validFrom:yyyy-MM-dd}: no puede terminar el {validTo:yyyy-MM-dd}.",
            new { validFrom, validTo });

    // ---- Cartera por hechos: el consumidor, las correcciones, el cierre y los indicadores (feature 013, US7, T0646–T0652;
    //      contracts/contabilidad.md §7, §9, §12, §15 y §23) ----

    /// <summary>
    /// 2026-11-27 (feature 028, T046): el desembolso recoge una clase de producto que su comprobante todavía no sabe asentar (en E1 sólo se recogen
    /// créditos; aportes, ahorro y facturas llegan con E2 y E4): defecto de quien lo emitió, no de la matriz.
    /// </summary>
    public static Error LendingPayoffKindNotSupported(string kind) =>
        new ErrorConDatos("Accounting.LendingFact.PayoffKindNotSupported",
            $"El desembolso recoge un producto de la clase «{kind}» que su comprobante todavía no sabe contabilizar: es un defecto de quien lo emitió, no de la matriz. Repórtelo a soporte.",
            new { kind });

    /// <summary>El hecho no cuadra o trae importes con más de dos decimales (§7.1, paso 7): defecto de quien lo emitió, no de la matriz.</summary>
    public static Error LendingFactUnbalanced(decimal difference) =>
        new ErrorConDatos("Accounting.LendingFact.Unbalanced",
            $"El hecho de Cartera no cuadra o trae importes con más de dos decimales (diferencia {difference:N2}): es un defecto de quien lo emitió, no de la matriz. Repórtelo a soporte.",
            new { difference });

    /// <summary>
    /// Feature 014 (T143): un hecho de captaciones o de aportes mueve el saldo de una cuenta y no dice a dónde va la contrapartida —un retiro sin recaudador
    /// ni orden de giro, un CDAT que se abona en otra cuenta sin sus dimensiones—: defecto de quien lo emitió, no de la matriz.
    /// </summary>
    public static Error LendingFactCounterpartUnknown(string factType, string detail) =>
        new ErrorConDatos("Accounting.LendingFact.CounterpartUnknown",
            $"El hecho {factType} no dice a dónde va la contrapartida ({detail}): es un defecto de quien lo emitió, no de la matriz. Repórtelo a soporte.",
            new { factType, detail });

    public static Error LendingFactCurrencyNotSupported(string currency, decimal exchangeRate) =>
        new ErrorConDatos("Accounting.LendingFact.CurrencyNotSupported",
            $"Contabilidad sólo recibe de Cartera pesos colombianos con tasa 1; el hecho viene en {currency} con tasa {exchangeRate:0.######}.",
            new { currency, exchangeRate });

    public static Error LendingFactWaitingForOriginal(Guid originalMessageId) =>
        new ErrorConDatos("Accounting.LendingFact.WaitingForOriginal",
            "El hecho original de Cartera todavía no está contabilizado: éste se reintenta cuando lo esté.",
            new { originalMessageId });

    /// <summary>
    /// Lo de Cartera no se reversa por el contrato (T55, §9): cada reverso (del pago, del desembolso, del cierre) llega como un comprobante
    /// nuevo de su propio hecho. <c>data.origin</c> nombra lo que lo originó.
    /// </summary>
    public static Error DocumentLendingCorrectsWithNewVoucher(string module, string? sourceType, Guid? sourcePublicId) =>
        new ErrorConDatos("Accounting.Document.LendingCorrectsWithNewVoucher",
            "Lo que viene de Cartera no se reversa: se corrige en Cartera (reverso del pago, del desembolso o reapertura del cierre) y llega como comprobante nuevo.",
            new { origin = new { module, moduleName = ModuloContable.Nombre(module), sourceType, sourcePublicId } });

    /// <summary>
    /// El mensaje que <c>ReverseDocumentCommand</c> da a un comprobante de Cartera (§9): el código de siempre, <c>ModuleOwned</c>, con lo que hay
    /// que hacer; en un resumido, cuántos créditos reúne.
    /// </summary>
    public static string MensajeDeComprobanteDeCartera(int? creditosDelResumido) =>
        "Este comprobante lo generó Cartera: se corrige en Cartera (reverso del pago, del desembolso o reapertura del cierre) y llega como comprobante nuevo."
        + (creditosDelResumido is { } n
            ? n == 1 ? " Es un comprobante resumido y reúne 1 crédito." : $" Es un comprobante resumido y reúne {n} créditos."
            : string.Empty);

    /// <summary>
    /// Feature 014, US8 (T147; contabilidad.md §8.4 de la 014, US8-4): el mensaje de <c>ModuleOwned</c> para un comprobante de captaciones o aportes; en un
    /// resumido, cuántas cuentas reúne.
    /// </summary>
    public static string MensajeDeComprobanteDeCaptaciones(int? cuentasDelResumido) =>
        "Este comprobante lo generó la Cartera desde captaciones y aportes: se corrige en la Cartera con el reverso de la operación de la cuenta y llega como comprobante nuevo, con su propia fecha."
        + (cuentasDelResumido is { } n
            ? n == 1 ? " Es un comprobante resumido y reúne 1 cuenta." : $" Es un comprobante resumido y reúne {n} cuentas."
            : string.Empty);

    /// <summary>Cierre contable de un mes que Cartera, activada, no cerró (§12, a): bloqueo sin reconocimiento.</summary>
    /// <summary>
    /// Feature 015, US24 (T0321; FR-167, FR-228; E-04): Recaudo o Tesorería se activaron en el mes con un cuadre de apertura provisional y todavía no registran el
    /// definitivo: el mes de la activación no cierra. Sin reconocimiento. (nuevo)
    /// </summary>
    public static Error PeriodOpeningSquarePending(IReadOnlyList<IngenIA365ERP.Application.Common.Integration.Accounting.PendienteDeCierreDto> pendientes) =>
        new ErrorConDatos("Accounting.Period.OpeningSquarePending",
            string.Join(" ", pendientes.Select(p => p.Message)),
            new { pending = pendientes.Select(p => new { module = p.Module, code = p.Code, message = p.Message }).ToList() });

    /// <summary>
    /// Feature 015, T1 (T0422; FR-132; D29): conciliaciones bancarias de Tesorería o sesiones de caja de Recaudo del mes sin cerrar. El código es el del primero
    /// (<c>Accounting.Period.ReconciliationsOpen</c> o <c>.CashSessionsOpen</c>) y <c>data.pending[]</c> los lista todos; sin <c>Contabilidad.CierreExigeConciliaciones</c>
    /// se reconoce con <c>acknowledgeOperationalPending</c>. (nuevo)
    /// </summary>
    public static Error PeriodOperationalPending(IReadOnlyList<IngenIA365ERP.Application.Common.Integration.Accounting.PendienteDeCierreDto> pendientes) =>
        new ErrorConDatos(pendientes[0].Code,
            string.Join(" ", pendientes.Select(p => p.Message)) + (pendientes.Any(p => p.Blocks) ? string.Empty : " Si debe cerrar igual, reconózcalo."),
            new { pending = pendientes.Select(p => new { module = p.Module, code = p.Code, message = p.Message, blocks = p.Blocks }).ToList() });

    public static Error PeriodLendingNotClosed(string month, DateOnly activationDate, object? lastLendingClose, DateOnly? depositAccrualPendingFrom = null) =>
        new ErrorConDatos("Accounting.Period.LendingNotClosed",
            $"Cartera está activa desde el {activationDate:yyyy-MM-dd} y todavía no cerró {month}: ciérrelo primero en Cartera › Cierres y vuelva a intentarlo."
            + (depositAccrualPendingFrom is { } dia ? $" La causación de captaciones está pendiente desde el {dia:yyyy-MM-dd}." : string.Empty),
            new { month, activationDate, lastLendingClose, depositAccrualPendingFrom });

    /// <summary>Cierre del mes con hechos de Cartera sin procesar y sin reconocerlos (§12, b): es un aviso, no un bloqueo.</summary>
    public static Error PeriodLendingPending(int pending, int inBatch, int rejected, DateOnly? oldestOperationDate, IReadOnlyList<string> types) =>
        new ErrorConDatos("Accounting.Period.LendingPending",
            $"Hay {pending + inBatch + rejected} hecho(s) de Cartera fechados en el mes que Contabilidad aún no recibe ({pending} pendiente(s), {inBatch} en lote, {rejected} rechazado(s)). "
            + "Procéselos ahora o cierre de todos modos: lo que siga pendiente se rechazará por período cerrado y se recupera reabriendo el mes.",
            new { pending, inBatch, rejected, oldestOperationDate, types });

    /// <summary>
    /// La carga de Cartera aplicada todavía no se activó y su día de activación cae en el mes que se cierra (§12, c; FR-142): aviso reconocible. Desde
    /// la respuesta del dueño del 2026-10-14 cerrar el mes ya no impide activar: lo que emita la activación se registra en el primer mes abierto.
    /// </summary>
    public static Error PeriodLendingLoadWillExpire(DateOnly cutoffDate, Guid loadPublicId) =>
        new ErrorConDatos("Accounting.Period.LendingLoadWillExpire",
            $"La carga de Cartera con corte al {cutoffDate:yyyy-MM-dd} todavía no se activó y su día de activación cae en este mes: si lo cierra, la activación sigue siendo posible, pero lo que emita se registrará en el primer mes abierto siguiente. Active Cartera primero o cierre de todos modos.",
            new { cutoffDate, loadPublicId });

    public static Error LendingBatchAlreadyRunning(Guid batchPublicId, long number) =>
        new ErrorConDatos("Accounting.LendingBatch.AlreadyRunning",
            $"Ya hay un lote de Cartera en curso (lote {number}): espere a que termine.",
            new { batchPublicId, number });

    public static readonly Error LendingBatchNotFound = new("Accounting.LendingBatch.NotFound", "No existe ese lote de Cartera.");

    /// <summary>Feature 013, T0649 (§15): el indicador regulatorio se registra con su soporte (el formato o el certificado).</summary>
    public static readonly Error RegulatoryIndicatorSupportRequired = new("Accounting.RegulatoryIndicator.SupportRequired",
        "Adjunte el soporte del indicador (el formato de patrimonio técnico o el certificado) antes de registrarlo.");

    /// <summary>Quien registra el indicador tiene que ser un usuario activo de la cooperativa (SEC_Users), que es quien queda firmándolo.</summary>
    public static readonly Error RegulatoryIndicatorUserUnresolved = new("Accounting.RegulatoryIndicator.UserUnresolved",
        "Su usuario no está activo en esta cooperativa: el indicador se registra a nombre de un usuario de la cooperativa.");

    public static readonly Error RegulatoryIndicatorSupportInvalid = new("Accounting.RegulatoryIndicator.SupportInvalid",
        "El soporte no existe o no es un adjunto de indicador regulatorio: súbalo de nuevo desde la pantalla de indicadores.");

    public static readonly Error RegulatoryIndicatorNotFound = new("Accounting.RegulatoryIndicator.NotFound", "No existe ese indicador regulatorio.");

    /// <summary>Corregir es registrar otro del <b>mismo corte y tipo</b> (§4.4); uno ya reemplazado no se vuelve a reemplazar.</summary>
    public static readonly Error RegulatoryIndicatorSupersedesInvalid = new("Accounting.RegulatoryIndicator.SupersedesInvalid",
        "Sólo se corrige un indicador vigente del mismo tipo y del mismo corte: elija el que reemplaza en la lista.");

    public static Error RegulatoryIndicatorAlreadyRegistered(DateOnly cutoffDate) =>
        new ErrorConDatos("Accounting.RegulatoryIndicator.AlreadyRegistered",
            $"Ya hay un indicador de ese tipo con corte al {cutoffDate:yyyy-MM-dd}: para corregirlo, registre el nuevo indicando cuál reemplaza.",
            new { cutoffDate });

    // ---- concurrencia ----
    public static readonly Error StaleRowVersion = Error.StaleRowVersion;

    private static ErrorDeLinea Linea(int line, string field, string code, string message, string? accountCode = null, Severidad severidad = Severidad.Error) =>
        new(line, field, code, message, severidad, accountCode);

    public static string NombreDeModulo(string module) => ModuloContable.Nombre(module);

    /// <summary>
    /// Feature 015, US8 (T0261; contabilidad.md §9; FR-145): lo de Recaudo y Tesorería no se reversa desde Comprobantes: se corrige con su documento (anulación,
    /// ajuste, reverso) en su módulo y llega como comprobante nuevo de su hecho espejo. El código es el de siempre, <c>ModuleOwned</c>. (nuevo)
    /// </summary>
    public static Error DocumentReceiptsOrTreasuryOwned(string module, string? sourceType, Guid? sourcePublicId) =>
        new ErrorConDatos("Accounting.Document.ModuleOwned",
            module == ModuloContable.Recaudo
                ? "Lo que viene de Recaudo no se reversa desde Comprobantes: se corrige desde Recaudo (anulación del recibo, ajuste de la sesión o reverso) y llega como comprobante nuevo."
                : "Lo que viene de Tesorería no se reversa desde Comprobantes: se corrige desde Tesorería (anulación del cheque, resultado del giro) y llega como comprobante nuevo.",
            new { origin = new { module, moduleName = ModuloContable.Nombre(module), sourceType, sourcePublicId } });
}
