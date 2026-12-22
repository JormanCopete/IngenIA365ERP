using System.Globalization;
using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Services.Cartera;

/// <summary>
/// Los textos en español de los créditos, el estado de cuenta, la liquidación, el libro y las corridas (feature 013, US4, T0508–T0510), con los
/// nombres de <c>Domain/Enums/Lending</c> que viajan como texto. Ninguno muestra un código técnico (FR-013); un valor que no conoce se muestra tal
/// cual en vez de inventarle un nombre. (nuevo)
/// </summary>
public static class TextosDeCreditos
{
    private static readonly CultureInfo Colombia = CulturaDelProducto.Cultura;

    public static string Pesos(decimal valor) => valor.ToString("C2", Colombia);

    public static string Fecha(DateOnly? fecha) => fecha?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";

    public static string Instante(DateTime? instante) => instante is { } i
        ? DateTime.SpecifyKind(i, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
        : "—";

    /// <summary>K6b: un valor en UVR, a la diezmilésima («1.234,5678 UVR»).</summary>
    public static string Uvr(decimal? valor) => valor is { } v ? v.ToString("N4", Colombia) + " UVR" : "—";

    /// <summary>K6b: el valor en pesos de una UVR, con sus cuatro decimales («$ 405,1234»).</summary>
    public static string ValorDeUvr(decimal? valor) => valor is { } v ? "$ " + v.ToString("N4", Colombia) : "—";

    /// <summary>K6b: la unidad del capital de un crédito («Pesos» o «Uvr»).</summary>
    public static string UnidadDeCapital(string? unidad) => unidad == "Uvr" ? "UVR" : "Pesos";

    /// <summary>K6b: el nombre de un límite de vivienda de la Ley 546 (valor nacional <c>LIMITE</c>) y si su valor es una fracción o meses.</summary>
    public static (string Nombre, bool EnMeses) LimiteDeVivienda(string codigo) => codigo switch
    {
        "VIVIENDA_PLAZO_MINIMO_MESES" => ("Plazo mínimo", true),
        "VIVIENDA_PLAZO_MAXIMO_MESES" => ("Plazo máximo", true),
        "VIVIENDA_FINANCIABLE" => ("Porcentaje financiable del inmueble", false),
        "VIVIENDA_FINANCIABLE_VIS" => ("Porcentaje financiable de vivienda de interés social", false),
        "VIVIENDA_CUOTA_INGRESO" => ("Primera cuota frente a los ingresos familiares", false),
        _ => (codigo, false),
    };

    /// <summary>K6b: el valor de un límite de vivienda como se lee (meses o porcentaje).</summary>
    public static string ValorDeLimiteDeVivienda(string codigo, decimal valor) =>
        LimiteDeVivienda(codigo).EnMeses ? valor.ToString("0", Colombia) + " meses" : Porcentaje(valor);

    /// <summary>Una tasa como fracción (0,245) en porcentaje con dos decimales.</summary>
    public static string Porcentaje(decimal? fraccion) => fraccion is { } f ? (f * 100m).ToString("N2", Colombia) + " %" : "—";

    public static IReadOnlyList<(string Valor, string Texto)> EstadosDeCredito { get; } =
    [
        ("Active", "Vigente"), ("PendingDisbursement", "Pendiente de giro"), ("PaidOff", "Cancelado"), ("WrittenOff", "Castigado"),
        ("Voided", "Anulado"), ("Novated", "Novado"),
    ];

    public static string EstadoDeCredito(string? v) => EstadosDeCredito.FirstOrDefault(e => e.Valor == v).Texto ?? v ?? "—";

    public static string Origen(string? v) => v switch
    {
        "Origination" => "Originado en Cartera",
        "Commercial" => "Venta a crédito",
        "Migration" => "Saldo inicial",
        // 2026-11-25 (feature 026).
        "BulkCharge" => "Cargo masivo",
        _ => v ?? "—",
    };

    public static string Concepto(string? v) => v switch
    {
        "Principal" => "Capital",
        "CurrentInterest" => "Interés corriente",
        "DefaultInterest" => "Interés de mora",
        "CurrentInterestInSuspense" => "Interés corriente en suspenso",
        "DefaultInterestInSuspense" => "Interés de mora en suspenso",
        "Insurance" => "Seguro",
        "CollectionFee" => "Honorarios de cobranza",
        "OtherCharge" => "Otros cargos",
        "Advance" => "Anticipo",
        "CreditBalance" => "Saldo a favor",
        // 2026-11-16 (pedido del dueño; feature 024, fase 2).
        "Administration" => "Administración",
        // 2026-11-16 (feature 024, fase 4): lo reconocido al inicio del ciclo y todavía no causado.
        "RecognizedInterest" => "Interés reconocido por causar (diferido)",
        "RecognizedInsurance" => "Seguro reconocido por causar (diferido)",
        "RecognizedAdministration" => "Administración reconocida por causar (diferido)",
        "RecognizedInterestDirect" => "Interés reconocido por causar",
        "RecognizedInsuranceDirect" => "Seguro reconocido por causar",
        "RecognizedAdministrationDirect" => "Administración reconocida por causar",
        "RecognizedInterestInSuspense" => "Interés en suspenso reconocido por causar",
        _ => v ?? "—",
    };

    /// <summary>Los conceptos en el orden en que se muestran los saldos (la administración, después del seguro).</summary>
    public static IReadOnlyList<string> OrdenDeConceptos { get; } =
    [
        "Principal", "CurrentInterest", "DefaultInterest", "CurrentInterestInSuspense", "DefaultInterestInSuspense", "Insurance", "Administration",
        "CollectionFee", "OtherCharge",
    ];

    public static string ClaseDeOperacion(string? v) => v switch
    {
        "Disbursement" => "Desembolso",
        "OpeningBalance" => "Saldo inicial",
        "Payment" => "Pago",
        "PaymentReversal" => "Reverso de pago",
        "DisbursementReversal" => "Reverso de desembolso",
        "RateReset" => "Reajuste de tasa",
        "TermsChange" => "Cambio de condiciones",
        "Charge" => "Cargo",
        "Waiver" => "Condonación",
        "CommercialAdjustment" => "Ajuste comercial",
        "WriteOff" => "Castigo",
        "PreferenceChange" => "Cambio de preferencia de abono",
        "CreditBalanceResolution" => "Resolución de saldo a favor",
        "ProvisionalCollection" => "Recaudo provisional",
        _ => v ?? "—",
    };

    public static string ClaseDeMovimiento(string? v) => v switch
    {
        "Disbursement" => "Desembolso",
        "OpeningBalance" => "Saldo inicial",
        "Accrual" => "Causación",
        "AccrualAdjustment" => "Ajuste de causación",
        "SuspenseReclassification" => "Reclasificación a suspenso",
        "PaymentAllocation" => "Aplicación de pago",
        "PaymentReallocation" => "Reaplicación de pago",
        "AdvanceReceived" => "Anticipo recibido",
        "AdvanceApplied" => "Anticipo aplicado",
        "CreditBalanceRecognized" => "Saldo a favor reconocido",
        "CreditBalanceSettled" => "Saldo a favor resuelto",
        "Charge" => "Cargo",
        "Waiver" => "Condonación",
        "CommercialAdjustment" => "Ajuste comercial",
        "WriteOff" => "Castigo",
        "Recovery" => "Recuperación",
        "MonetaryCorrection" => "Corrección monetaria UVR",
        "UnaccruedInstallmentInterest" => "Interés de la cuota en curso al cancelar",
        // 2026-11-16 (feature 024, fase 4).
        "PeriodRecognition" => "Reconocimiento de la cuota del período",
        "RecognitionRelease" => "Devolución de lo reconocido no causado",
        _ => v ?? "—",
    };

    public static string EstadoDeCuota(string? v) => v switch
    {
        "Paid" => "Pagada",
        "PastDue" => "Vencida",
        "Covered" => "Cubierta por anticipo",
        "Upcoming" => "Por vencer",
        _ => v ?? "—",
    };

    public static string Marca(string? v) => v switch
    {
        "Suspended" => "Causación suspendida",
        "UsuryCapped" => "Topado en la usura",
        "Restructured" => "Reestructurado",
        "ValidationFailed" => "Validación fallida",
        _ => v ?? "—",
    };

    /// <summary>La causa de un bloqueo del deudor (<c>DebtorBlockReason</c> por su nombre).</summary>
    public static string CausaDeBloqueo(string? v) => v switch
    {
        "Manual" => "Manual",
        "Arrears" => "Mora",
        "ValidationFailed" => "Validación fallida",
        "WrittenOff" => "Castigo",
        "RestrictiveListMatch" => "Coincidencia en listas",
        "AssociateWithdrawal" => "Retiro del asociado",
        "Deceased" => "Fallecimiento",
        "Insolvency" => "Insolvencia",
        "Garnishment" => "Embargo",
        "LimitRevalidation" => "Cupo por revalidar",
        _ => v ?? "—",
    };

    public static string ClaseDeTasa(string? v) => v switch { "Fixed" => "Fija", "Variable" => "Variable", _ => v ?? "—" };

    public static string CausaDelPlan(string? v) => v switch
    {
        "Origination" => "Desembolso",
        "CommercialSale" => "Venta a crédito",
        "Migration" => "Saldo inicial",
        "RateReset" => "Reajuste de tasa",
        "Restructuring" => "Reestructuración",
        "Modification" => "Modificación",
        "Extension" => "Prórroga",
        "PaymentDateChange" => "Cambio de fecha de pago",
        "RateChange" => "Cambio de tasa",
        "Novation" => "Novación",
        "TermCorrection" => "Cambio de plazo",
        "CutoverCorrection" => "Corrección desde el corte",
        // 2026-11-25 (feature 026).
        "BulkCharge" => "Cargo masivo",
        // 2026-12-11.
        "DefaultRateCorrection" => "Corrección de la tasa de mora",
        _ => v ?? "—",
    };

    public static string EstadoDeMensaje(string? v) => v switch
    {
        "Pending" => "Pendiente",
        "InBatch" => "En lote",
        "Delivered" => "Entregado",
        "Rejected" => "Rechazado",
        "NotApplicable" => "No aplica",
        _ => v ?? "—",
    };

    // ------------------------------------------------------------------------------------------------- corridas --

    public static string ClaseDeCorrida(string? v) => v switch
    {
        "DailyCycle" => "Ciclo diario",
        "MonthlyClose" => "Cierre mensual",
        "CloseReopen" => "Reapertura de cierre",
        "NationalValueCorrection" => "Corrección por valor nacional",
        "ScheduledTask" => "Tarea diaria",
        // 2026-12-11.
        "DefaultRateCorrection" => "Corrección de la tasa de mora",
        _ => v ?? "—",
    };

    public static IReadOnlyList<(string Valor, string Texto)> EstadosDeCorrida { get; } =
    [
        ("Requested", "Pedida"), ("Running", "En curso"), ("Completed", "Terminada"), ("CompletedWithErrors", "Terminada con créditos sin causar"),
        ("Failed", "Fallida"),
    ];

    public static string EstadoDeCorrida(string? v) => EstadosDeCorrida.FirstOrDefault(e => e.Valor == v).Texto ?? v ?? "—";

    public static string PasoDelCiclo(string? v) => v switch
    {
        "Replica" => "Valores nacionales",
        "Reajuste" => "Reajuste de tasa",
        "Causacion" => "Causación",
        "Suspension" => "Suspensión",
        "Anticipos" => "Anticipos",
        "Bloqueos" => "Bloqueos",
        "Cobranza" => "Cobranza",
        "Verificacion" => "Verificación del libro",
        _ => v ?? "—",
    };

    public static string QuienPidio(CorridaEnListaDto c) => c.RequestedBy.Kind == "Person" ? c.RequestedBy.Name ?? "Una persona" : "Proceso automático";
}
