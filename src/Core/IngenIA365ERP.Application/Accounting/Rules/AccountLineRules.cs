using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Accounting.Rules;

/// <summary>Lo que las reglas necesitan saber de la cuenta: sus banderas y la tarifa vigente a la fecha de la línea.</summary>
public sealed record CuentaParaReglas(
    int Id,
    string Code,
    bool IsMovement,
    bool IsActive,
    AccountingModules EnabledModules,
    bool RequiresThirdParty,
    bool RequiresCrossDocument,
    bool RequiresCostCenter,
    bool RequiresBranch,
    bool RequiresTaxBase,
    decimal? TarifaVigente)
{
    public static CuentaParaReglas De(ChartOfAccount cuenta, DateOnly fecha) => new(
        cuenta.Id, cuenta.Code, cuenta.IsMovement, cuenta.IsActive, cuenta.EnabledModules,
        cuenta.RequiresThirdParty, cuenta.RequiresCrossDocument, cuenta.RequiresCostCenter, cuenta.RequiresBranch,
        cuenta.RequiresTaxBase, TarifaVigenteDe(cuenta, fecha));

    /// <summary>La tarifa con la vigencia más reciente que no sea posterior a la fecha (FR-065).</summary>
    public static decimal? TarifaVigenteDe(ChartOfAccount cuenta, DateOnly fecha) => cuenta.TaxRates
        .Where(r => !r.IsDeleted && r.ValidFrom <= fecha)
        .OrderByDescending(r => r.ValidFrom)
        .Select(r => (decimal?)r.Rate)
        .FirstOrDefault();
}

/// <summary>Una línea ya resuelta: sucursal propuesta o explícita, referencias por Id y tipo de cruce en mayúsculas.</summary>
public sealed record LineaParaReglas(
    int LineNumber,
    string AccountRef,
    decimal Debit,
    decimal Credit,
    int? BranchId,
    bool BranchExplicita,
    int? PersonId,
    int? CostCenterId,
    string? CrossDocumentType,
    string? CrossDocumentNumber,
    decimal? TaxBase)
{
    public decimal Importe => Debit > 0 ? Debit : Credit;
}

/// <summary>
/// Lo que rodea a la línea: el módulo que la manda, la tolerancia de impuestos de la empresa, el
/// alcance de sucursales de quien digita y los conjuntos de referencias vigentes (sucursales,
/// terceros, centros de costo y tipos de documento cruce), ya consultados por quien llama.
/// </summary>
public sealed record ContextoDeReglas(
    string Module,
    decimal TaxTolerance,
    AlcanceDeSucursales Alcance,
    IReadOnlySet<int> SucursalesVigentes,
    IReadOnlySet<int> TercerosVigentes,
    IReadOnlySet<int> CentrosVigentes,
    IReadOnlySet<string> TiposDeCruceVigentes,
    DocumentKind Kind = DocumentKind.Regular,
    bool CualquierCuentaEnAjustes = false)
{
    public bool EsContabilidad => Module == ModuloContable.Contabilidad;

    /// <summary>
    /// 2026-12-20 (feature 035, pedido del dueño; parámetro de Cartera <c>Ajustes.CualquierCuentaDelPlan</c>): en una línea <b>del módulo Ajustes</b> de un
    /// comprobante que lo pidió (<see cref="PostingRequest.CualquierCuentaEnAjustes"/>) no se exige cuenta activa ni habilitada para el módulo; sí que sea de
    /// movimiento y las demás reglas. Las líneas de otro módulo del mismo comprobante (el puente de Recaudo, lo de Cartera) siguen con las suyas: el poster
    /// las mide con su módulo. Sólo ponen la bandera la nota de ajuste (<c>ComprobanteDeLaNota</c>) y su validación de línea
    /// (<c>ValidacionDeLineaDeAjuste</c>); lo vigila <c>SoloLaNotaDeAjusteAceptaCualquierCuenta</c>.
    /// </summary>
    public bool PerdonaCuentaDeAjustes => CualquierCuentaEnAjustes && Module == ModuloContable.Ajustes;

    /// <summary>
    /// El cierre del ejercicio (feature 009 E2, US6) no digita: cancela lo que ya pasó por cada
    /// cuenta de resultado, agrupado por sucursal y centro de costo. Lo que se exige a quien digita
    /// —cuenta activa y habilitada para el módulo, tercero, documento cruce, base gravable— ya se
    /// exigió cuando el movimiento entró; volver a pedirlo aquí dejaría el año sin cerrar por una
    /// cuenta que Nómina alimentó y Contabilidad no tiene habilitada, o por un ingreso que exige
    /// tercero y se cancela en bloque.
    /// </summary>
    public bool EsCierre => Kind == DocumentKind.Closing;

    /// <summary>
    /// La apertura (US13) trae los saldos con que la cooperativa llega, vengan del módulo que
    /// vengan: «habilitada para» gobierna quién mueve la cuenta de aquí en adelante, no de dónde
    /// vino su saldo. El resto de las reglas (tercero, cruce, centro, sucursal) sí aplican fila a
    /// fila (FR-085), que para eso se importa con detalle. La base gravable tampoco se exige: un
    /// saldo acumula muchas operaciones y no tiene una sola base, y la plantilla de apertura no la
    /// lleva (feature 016, implantación de COOFLOPAL). Si una línea digitada la trae, se verifica.
    /// </summary>
    public bool EsApertura => Kind == DocumentKind.Opening;
}

/// <summary>
/// El único conjunto de reglas de línea (feature 009, FR-014; contracts/contabilizacion.md §2,
/// reglas 4 a 10). Lo aplica el contrato de contabilización a toda línea, venga de la digitación o
/// de un módulo, y la validación campo a campo de la pantalla. Es puro: recibe la cuenta ya cargada
/// y los conjuntos de referencias vigentes, y devuelve las infracciones con su gravedad.
/// </summary>
public static class AccountLineRules
{
    public static IReadOnlyList<ErrorDeLinea> Evaluar(CuentaParaReglas? cuenta, LineaParaReglas linea, ContextoDeReglas contexto)
    {
        var errores = new List<ErrorDeLinea>();
        var n = linea.LineNumber;

        // 4. importe: exactamente uno mayor que cero, con dos decimales
        if (!ImporteValido(linea.Debit, linea.Credit))
            errores.Add(AccountingErrors.LineAmountInvalid(n));

        // 5. cuenta: existe, de movimiento, activa, habilitada para el módulo
        if (cuenta is null)
        {
            errores.Add(AccountingErrors.LineAccountNotFound(n, linea.AccountRef));
            return errores;
        }
        var code = cuenta.Code;
        if (!cuenta.IsMovement) errores.Add(AccountingErrors.LineAccountNotMovement(n, code));
        else if (!cuenta.IsActive && !contexto.EsCierre && !contexto.PerdonaCuentaDeAjustes) errores.Add(AccountingErrors.LineAccountInactive(n, code));
        else if (!contexto.EsCierre && !contexto.EsApertura && !contexto.PerdonaCuentaDeAjustes && !ModuloContable.Habilitada(cuenta.EnabledModules, contexto.Module))
            errores.Add(AccountingErrors.LineAccountNotEnabledForModule(n, code, contexto.Module));

        // 6. sucursal: explícita si la cuenta lo exige; vigente; dentro del alcance sólo al digitar en Contabilidad
        if (cuenta.RequiresBranch && !linea.BranchExplicita)
            errores.Add(AccountingErrors.LineBranchRequired(n, code));
        else if (linea.BranchId is not { } sucursal || !contexto.SucursalesVigentes.Contains(sucursal))
            errores.Add(AccountingErrors.LineBranchInvalid(n));
        else if (contexto.EsContabilidad && !contexto.Alcance.Permite(sucursal))
            errores.Add(AccountingErrors.LineBranchOutOfScope(n));

        // 7. tercero
        if (cuenta.RequiresThirdParty && linea.PersonId is null && !contexto.EsCierre)
            errores.Add(AccountingErrors.LineThirdPartyRequired(n, code));
        else if (linea.PersonId is { } tercero && !contexto.TercerosVigentes.Contains(tercero))
            errores.Add(AccountingErrors.LineThirdPartyInvalid(n));

        // 8. documento cruce
        var tipo = string.IsNullOrWhiteSpace(linea.CrossDocumentType) ? null : linea.CrossDocumentType.Trim();
        if (cuenta.RequiresCrossDocument && (tipo is null || string.IsNullOrWhiteSpace(linea.CrossDocumentNumber)) && !contexto.EsCierre)
            errores.Add(AccountingErrors.LineCrossDocumentRequired(n, code));
        else if (tipo is not null && !contexto.TiposDeCruceVigentes.Contains(tipo))
            errores.Add(AccountingErrors.LineCrossDocumentTypeInvalid(n, tipo));

        // 9. centro de costo: presente si lo exige, ausente si no lo maneja, vigente
        if (cuenta.RequiresCostCenter && linea.CostCenterId is null && !contexto.EsCierre)
            errores.Add(AccountingErrors.LineCostCenterRequired(n, code));
        else if (!cuenta.RequiresCostCenter && linea.CostCenterId is not null)
            errores.Add(AccountingErrors.LineCostCenterNotAllowed(n, code));
        else if (linea.CostCenterId is { } centro && !contexto.CentrosVigentes.Contains(centro))
            errores.Add(AccountingErrors.LineCostCenterInvalid(n));

        // 10. base gravable: presente si la cuenta es de impuesto; aviso dentro de la tolerancia, error fuera
        if (cuenta.RequiresTaxBase && !contexto.EsCierre && !(contexto.EsApertura && linea.TaxBase is null))
        {
            if (linea.TaxBase is not { } baseGravable)
                errores.Add(AccountingErrors.LineTaxBaseRequired(n, code));
            else if (cuenta.TarifaVigente is not { } tarifa)
                errores.Add(AccountingErrors.LineTaxRateMissing(n, code));
            else
            {
                var esperado = decimal.Round(baseGravable * tarifa, 2, MidpointRounding.AwayFromZero);
                var diferencia = Math.Abs(linea.Importe - esperado);
                if (diferencia > contexto.TaxTolerance)
                    errores.Add(AccountingErrors.LineTaxAmountMismatch(n, code, esperado, contexto.TaxTolerance));
                else if (diferencia > 0m)
                    errores.Add(AccountingErrors.LineTaxAmountDiffers(n, code, esperado));
            }
        }

        return errores;
    }

    /// <summary>Regla 4: débito o crédito mayor que cero (nunca ambos, nunca negativos) con dos decimales.</summary>
    public static bool ImporteValido(decimal debit, decimal credit) =>
        debit >= 0m && credit >= 0m && (debit > 0m) != (credit > 0m) && DosDecimales(debit) && DosDecimales(credit);

    private static bool DosDecimales(decimal valor) => decimal.Round(valor, 2) == valor;
}
