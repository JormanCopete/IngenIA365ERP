using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// Las reglas puras de la forma de una nota de ajuste (feature 035): qué operación admite cada clase de línea, de qué lado va cada línea y la huella del
/// contenido. <b>El lado</b> es el contable desde la nota, como en un comprobante: abonar un crédito, una factura o un concepto, consignar en una cuenta o crear
/// un saldo a favor o un anticipo es un <b>crédito</b> (baja lo que la persona debe o sube lo que se le debe); usar un saldo a favor o un anticipo es un
/// <b>débito</b>, y también <b>bajar</b> una cuenta de aportes o de ahorro (2026-12-10); las cuentas contables van del lado que digan. Cada persona cuadra: sus débitos igualan sus créditos (D4: no se pasa valor entre asociados), salvo con «Ajustes.CrucesEntrePersonas» en «Sí» (2026-12-18), donde basta que cuadre la nota.
/// (nuevo)
/// </summary>
public static class ContenidoDeLaNota
{
    public const string Debito = "Debit";
    public const string Credito = "Credit";

    /// <summary>Las operaciones que admite cada clase de línea.</summary>
    public static IReadOnlyList<AdjustmentOperation> OperacionesDe(AdjustmentLineKind clase) => clase switch
    {
        AdjustmentLineKind.Loan or AdjustmentLineKind.Invoice or AdjustmentLineKind.MiscConcept => [AdjustmentOperation.Pay],
        // 2026-12-10 (pedido del dueño): la cuenta también se baja, si «Ajustes.BajarCuentas» lo deja.
        AdjustmentLineKind.Account => [AdjustmentOperation.Pay, AdjustmentOperation.Withdraw],
        AdjustmentLineKind.CreditBalance or AdjustmentLineKind.Advance => [AdjustmentOperation.Create, AdjustmentOperation.Use],
        AdjustmentLineKind.LedgerAccount => [AdjustmentOperation.Debit, AdjustmentOperation.Credit],
        _ => [],
    };

    public static bool Admite(AdjustmentLineKind clase, AdjustmentOperation operacion) => OperacionesDe(clase).Contains(operacion);

    /// <summary>El lado contable de la línea (<see cref="Debito"/> o <see cref="Credito"/>).</summary>
    public static string Lado(AdjustmentLineKind clase, AdjustmentOperation operacion) => (clase, operacion) switch
    {
        (AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit) => Debito,
        (AdjustmentLineKind.LedgerAccount, _) => Credito,
        (_, AdjustmentOperation.Use) => Debito,
        (_, AdjustmentOperation.Withdraw) => Debito,
        _ => Credito,
    };

    public static bool EsDebito(AdjustmentNoteLine l) => Lado(l.Kind, l.Operation) == Debito;

    /// <summary>
    /// ¿La línea va en el recibo sin caja de la persona? Lo que se abona o consigna: crédito, cuenta, factura, concepto vario. La cuenta que se <b>baja</b> no
    /// (2026-12-10): la baja la aplica Captaciones por <c>IAjustesEnCuentas</c>.
    /// </summary>
    public static bool VaEnElRecibo(AdjustmentLineKind clase, AdjustmentOperation operacion) =>
        operacion == AdjustmentOperation.Pay
        && clase is AdjustmentLineKind.Loan or AdjustmentLineKind.Account or AdjustmentLineKind.Invoice or AdjustmentLineKind.MiscConcept;

    /// <inheritdoc cref="VaEnElRecibo(AdjustmentLineKind, AdjustmentOperation)"/>
    public static bool VaEnElRecibo(AdjustmentNoteLine l) => VaEnElRecibo(l.Kind, l.Operation);

    /// <summary>2026-12-10: ¿la línea baja una cuenta de aportes o de ahorro?</summary>
    public static bool EsBaja(AdjustmentLineKind clase, AdjustmentOperation operacion) =>
        clase == AdjustmentLineKind.Account && operacion == AdjustmentOperation.Withdraw;

    /// <inheritdoc cref="EsBaja(AdjustmentLineKind, AdjustmentOperation)"/>
    public static bool EsBaja(AdjustmentNoteLine l) => EsBaja(l.Kind, l.Operation);

    /// <summary>
    /// 2026-12-18: lo que las líneas de una persona que no son cuentas contables (su recibo sin caja, las cuentas que baja, sus saldos a favor y anticipos)
    /// dejan en el puente de ajustes, con signo de débito (positivo: el puente va al débito en el comprobante de la nota). Si la persona cuadra sola es lo
    /// mismo que sus cuentas contables con el signo contrario; con «Ajustes.CrucesEntrePersonas» no tiene por qué, y el puente sigue en cero por persona.
    /// </summary>
    public static decimal NetoDelPuente(IEnumerable<AdjustmentNoteLine> dePersona) =>
        dePersona.Where(l => l.Kind != AdjustmentLineKind.LedgerAccount).Sum(l => EsDebito(l) ? l.Amount : -l.Amount);

    /// <summary>
    /// 2026-12-18: ¿la nota lleva comprobante propio? Sí si tiene cuentas contables o si alguna persona deja algo en el puente (una nota que pasa valor de un
    /// asociado a otro sin cuentas contables: el comprobante salda el puente persona por persona).
    /// </summary>
    public static bool LlevaComprobantePropio(IEnumerable<AdjustmentNoteLine> lineas)
    {
        var lista = lineas as IReadOnlyCollection<AdjustmentNoteLine> ?? lineas.ToList();
        return lista.Any(l => l.Kind == AdjustmentLineKind.LedgerAccount) || lista.GroupBy(l => l.PersonId).Any(g => NetoDelPuente(g) != 0m);
    }

    /// <summary>¿La línea mueve un saldo a favor o un anticipo?</summary>
    public static bool MueveSaldo(AdjustmentLineKind clase) => clase is AdjustmentLineKind.CreditBalance or AdjustmentLineKind.Advance;

    /// <summary>El nombre de la clase para la persona.</summary>
    public static string NombreDeClase(AdjustmentLineKind clase) => clase switch
    {
        AdjustmentLineKind.Loan => "Crédito",
        AdjustmentLineKind.Account => "Cuenta de aportes o ahorro",
        AdjustmentLineKind.CreditBalance => "Saldo a favor",
        AdjustmentLineKind.Advance => "Anticipo de concepto",
        AdjustmentLineKind.Invoice => "Factura a crédito",
        AdjustmentLineKind.MiscConcept => "Concepto vario",
        AdjustmentLineKind.LedgerAccount => "Cuenta contable",
        _ => clase.ToString(),
    };

    /// <summary>El nombre de la operación para la persona.</summary>
    public static string NombreDeOperacion(AdjustmentLineKind clase, AdjustmentOperation operacion) => (clase, operacion) switch
    {
        (AdjustmentLineKind.Account, AdjustmentOperation.Pay) => "Consignar",
        (_, AdjustmentOperation.Withdraw) => "Bajar",
        (_, AdjustmentOperation.Pay) => "Abonar",
        (_, AdjustmentOperation.Create) => "Crear",
        (_, AdjustmentOperation.Use) => "Usar",
        (_, AdjustmentOperation.Debit) => "Débito",
        (_, AdjustmentOperation.Credit) => "Crédito",
        _ => operacion.ToString(),
    };

    /// <summary>
    /// La huella del contenido: el encabezado y las líneas vivas en su orden, con todo lo que cambia lo que la nota hace. Enviar, aprobar y aplicar exigen que no
    /// haya cambiado desde la revisión que la selló.
    /// </summary>
    public static string Huella(AdjustmentNote nota, IEnumerable<AdjustmentNoteLine> lineas)
    {
        ArgumentNullException.ThrowIfNull(nota);
        ArgumentNullException.ThrowIfNull(lineas);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(inv, $"{nota.Number}|{nota.ValueDate:yyyy-MM-dd}|{nota.BranchId}|{nota.ReasonId}|{nota.Description.Trim()}|{nota.SupportAttachmentPublicId}\n");
        foreach (var l in lineas.Where(l => !l.IsDeleted).OrderBy(l => l.Ordinal))
        {
            sb.Append(inv, $"{l.Ordinal}|{l.PersonId}|{(int)l.Kind}|{(int)l.Operation}|{l.Amount:0.00}|{l.ProductPublicId}|{l.ProductNumber}|{l.MiscConceptId}|")
                .Append(inv, $"{l.LoanModality}|{l.AccountModality}|{l.AccountId}|{l.ThirdPartyPersonId}|{l.CostCenterId}|{l.AccountBranchId}|{Cruce(l)}|{l.Detail}\n");
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>
    /// El documento cruce en la huella: sin tipo, el número solo, como antes de la entrega E (2026-12-09), así la huella de una nota que ya estaba por aprobar
    /// al desplegar no cambia; con tipo, «tipo número».
    /// </summary>
    private static string? Cruce(AdjustmentNoteLine l) => l.CrossDocumentType is { } tipo ? $"{tipo} {l.CrossDocument}" : l.CrossDocument;

    /// <summary>2026-12-09 (entrega E): el tipo de cruce con que la línea contable va al comprobante: el elegido o, sin él, <paramref name="otro"/>; nulo sin documento.</summary>
    public static string? TipoDeCruce(AdjustmentNoteLine l, string otro)
    {
        ArgumentNullException.ThrowIfNull(l);
        return string.IsNullOrWhiteSpace(l.CrossDocument) ? null : string.IsNullOrWhiteSpace(l.CrossDocumentType) ? otro : l.CrossDocumentType.Trim();
    }
}
