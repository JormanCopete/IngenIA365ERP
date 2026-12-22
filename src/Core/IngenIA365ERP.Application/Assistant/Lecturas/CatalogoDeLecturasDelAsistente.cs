namespace IngenIA365ERP.Application.Assistant.Lecturas;

/// <summary>Una consulta que el asistente puede leer en nombre del usuario.</summary>
/// <param name="Clave">Como la nombra el modelo (<c>cartera/aging</c>).</param>
/// <param name="Filtros">Los que el modelo puede poner. Ninguno identifica a una persona.</param>
/// <param name="FiltrosDePantalla">Los que además se aceptan si los puso la pantalla del usuario (identificadores que el modelo nunca ve).</param>
/// <param name="PermisoDeDatosPersonales">En las vistas marcadas con datos personales, el que hoy exige exportarlas (FR-035).</param>
/// <param name="NombreEsDeCatalogo">La columna «Nombre» es de una cuenta o un rubro, no de una persona.</param>
/// <param name="SeccionesSeguras">El título de las secciones y las notas no nombran a nadie.</param>
public sealed record LecturaDelAsistente(
    string Clave, string Nombre, string Descripcion, string Ruta, IReadOnlyList<string> Filtros, IReadOnlyList<string> FiltrosDePantalla,
    string? PermisoDeDatosPersonales = null, bool NombreEsDeCatalogo = false, bool SeccionesSeguras = false);

/// <summary>
/// La lista cerrada de lo que el asistente puede leer (feature 041, FR-031, plan §3.4). Todo es <c>GET</c>, existe, exige su permiso y no
/// escribe: lo comprueba <c>LasLecturasDelAsistenteSonUnaListaCerrada</c>. Una vista nueva se suma aquí a propósito, nunca sola.
/// </summary>
public static class CatalogoDeLecturasDelAsistente
{
    public const string EstadoDeCuenta = "cartera/person-statement";

    private const string DatosDeCartera = "Lending.Reports.ExportPersonalData";
    private static readonly string[] Rango = ["from", "to"];
    private static readonly string[] Corte = ["asOf"];

    private static readonly string[] DeContabilidad = ["from", "to", "accountFrom", "accountTo", "niifItem", "voucherType", "origin", "level", "withThirdParties",
        "includeClosing", "onlyMovement", "showEntries", "presentation", "onlyContrary", "includeZero", "unit", "accumulated", "compare", "compareFrom", "compareTo"];

    private static readonly string[] DePantallaContable = ["accountPublicId", "person", "costCenter", "branch", "crossDocument", "user", "columns", "node",
        "accounts", "users", "modules", "modulesMode", "groupBy", "detail", "summaries", "year", "month", "includeRetired"];

    private static readonly string[] DePantallaDeCartera = ["branch", "line", "modality", "subsegment", "advisor", "collector", "stage", "loan", "agreement", "account", "load"];

    public static IReadOnlyList<LecturaDelAsistente> Todas { get; } =
    [
        Contable("trial-balance", "Balance de prueba", "Saldo anterior, débitos, créditos y saldo final por cuenta.", true),
        Contable("trial-balance-detailed", "Balance de prueba detallado", "El balance con cada auxiliar abierto por tercero, documento cruce y centro de costo."),
        Contable("account-balances", "Saldos por cuenta", "Los saldos de una cuenta o rango con el mismo detalle (accountFrom obligatorio)."),
        Contable("ledger", "Libro auxiliar", "Los movimientos de una cuenta: accountFrom y accountTo la fijan, showEntries=true trae las líneas."),
        Contable("user-module-ledger", "Auxiliar por usuario y módulo", "Los movimientos por quien los hizo y el módulo de origen."),
        Contable("journal", "Libro diario", "Los comprobantes del rango en orden de fecha."),
        Contable("general-ledger", "Libro mayor y balances", "Por cuenta mayor: saldo anterior, movimientos y saldo final.", true),
        Contable("voucher-list", "Relación de comprobantes", "Los comprobantes del rango con su tipo, número y total."),
        Contable("third-party-statement", "Estado de cuenta de un tercero", "Los movimientos contables de un tercero (sólo desde su pantalla)."),
        Contable("pending-documents", "Documentos pendientes", "Los documentos cruce con saldo, por cuenta y tercero."),
        Contable("daily-average", "Saldo promedio diario", "El saldo promedio por cuenta en el rango.", true),
        Contable("financial-position", "Estado de situación financiera", "Activos, pasivos y patrimonio al corte (to).", true),
        Contable("income-statement", "Estado de resultados", "Ingresos, costos y gastos del rango; compare=previous-period o previous-year los compara.", true),
        Contable("equity-changes", "Cambios en el patrimonio", "El movimiento del patrimonio en el rango.", true),
        Contable("cash-flow", "Flujo de efectivo", "Las entradas y salidas de efectivo del rango.", true),
        Contable("budget-execution", "Ejecución del presupuesto", "Lo presupuestado contra lo ejecutado.", true),
        Contable("withholdings", "Retenciones", "Las retenciones practicadas y sufridas del rango."),
        Contable("vat", "IVA", "El IVA generado y descontable del rango."),
        Contable("ica", "ICA", "Las bases y retenciones de ICA del rango."),
        Contable("gmf", "Gravamen a los movimientos financieros", "El GMF del rango."),

        DeCartera(EstadoDeCuenta, "Estado de cuenta de una persona", "Sus créditos, aportes y ahorros con saldos, cuotas y mora (sólo desde su pantalla).", Corte, true,
            ["person", "columns", "includeClosed"]),
        DeCartera("cartera/aging", "Cartera por edades", "Saldo de capital por rango de días de mora al corte.", ["asOf", "ranges"], true),
        DeCartera("cartera/portfolio-summary", "Resumen de saldos de cartera", "Por línea: número de créditos, valor inicial y saldo por concepto.", Corte, false),
        DeCartera("cartera/portfolio-detail", "Detalle de cartera", "Cada crédito vivo al corte con sus saldos, cuota, plazo, tasa y mora.", Corte, true),
        DeCartera("cartera/pending-installments", "Cuotas pendientes", "Cada cuota con saldo al corte (status: vencidas o por vencer).", ["asOf", "status"], true),
        DeCartera("cartera/line-balances", "Saldos por línea", "Saldos por cuenta contable, línea y concepto.", Corte, false),
        DeCartera("cartera/placement", "Colocación", "Créditos y monto desembolsado del rango (groupBy).", ["from", "to", "groupBy"], false),
        DeCartera("cartera/receipts", "Recaudo de cartera", "Pagos del rango por línea, recaudador, modalidad o medio (groupBy).", ["from", "to", "groupBy"], false),
        DeCartera("cartera/transactions", "Movimientos de un crédito", "Las filas del libro de Cartera del rango.", ["from", "to", "kind", "dateKind"], true),
        DeCartera("cartera/quality", "Calidad de la cartera", "Cartera bruta, vencida y en riesgo con sus indicadores (groupBy).", ["asOf", "groupBy"], false),
        DeCartera("cartera/vintages", "Cosechas", "Por mes de desembolso, la mora a 30, 60 y 90 días.", Rango, false),
        DeCartera("cartera/concentration", "Concentración", "Los mayores deudores, y la cartera por línea, sector y pagaduría (by, top).", ["asOf", "by", "top"], true),
        DeCartera("cartera/collection-stages", "Cartera por etapa de cobranza", "Los créditos en cobranza por etapa.", Corte, true),
        DeCartera("cartera/promises", "Promesas de pago", "Las promesas con su estado.", ["status"], true),
        DeCartera("cartera/payment-agreements", "Acuerdos de pago", "Los acuerdos con sus cuotas cumplidas y vencidas.", ["status"], true),
        DeCartera("cartera/restructured", "Reestructurados", "Las reestructuraciones aplicadas al corte.", Corte, true),
        DeCartera("cartera/charge-offs", "Cartera castigada", "Los créditos castigados y lo recuperado en el rango.", Rango, true),
        DeCartera("cartera/usury", "Usura", "Créditos topados por la usura al corte.", ["asOf", "points"], true),
        DeCartera("cartera/payoffs", "Recogidas", "Los productos que recogieron los desembolsos del rango.", Rango, true),
        DeCartera("cartera/advance-installments", "Cuotas anticipadas", "Lo pagado por adelantado que falta aplicar.", ["from", "to", "status"], true),
        DeCartera("cartera/payroll-agreements", "Pagadurías", "Por convenio: créditos, exigible, pendiente de giro y mora.", Corte, false),
        DeCartera("cartera/adjustments", "Ajustes de cartera", "Las líneas de las notas de ajuste del rango.", Rango, true) with { PermisoDeDatosPersonales = null },
        DeCartera("cartera/accounting-reconciliation", "Cuadre de Cartera con Contabilidad", "Saldo de Cartera contra saldo contable y qué explica la diferencia.", Corte, false),
        DeCartera("captaciones/deposit-balances", "Saldos de captaciones", "El saldo de las cuentas por línea, oficina o clase (groupBy).", ["asOf", "groupBy"], false),
        DeCartera("captaciones/contributions-by-member", "Aportes por asociado", "El saldo de aportes de cada asociado al corte.", ["asOf", "class"], true),
        DeCartera("captaciones/installments-in-arrears", "Cuotas de aportes en mora", "Las cuotas de aportes y ahorro permanente vencidas.", Corte, true),
        DeCartera("captaciones/deposit-transactions", "Movimientos de cuentas", "Las filas del libro de las cuentas en el rango.", ["from", "to", "kind", "dateKind"], true),
        DeCartera("captaciones/interest-and-withholding", "Intereses y retención", "Las liquidaciones de intereses del rango.", ["from", "to", "class"], true),
        DeCartera("captaciones/term-deposit-maturities", "Vencimientos de CDAT", "Los CDAT que vencen en el rango.", Rango, true),
        DeCartera("captaciones/deposits-reconciliation", "Conciliación de captaciones", "Captaciones y aportes contra la contabilidad al corte.", Corte, false),
        DeCartera("captaciones/liquidity-fund", "Fondo de liquidez", "La base, el requerido y el constituido al corte.", Corte, false),

        DeInventario("kardex", "Kardex", "Los movimientos de un producto (sólo desde su pantalla).", Rango),
        DeInventario("stock", "Existencias", "Físico, reservado, disponible y en tránsito por bodega.", ["onlyWithStock"]),
        DeInventario("valuation", "Valorizado", "Cantidad, costo promedio y valor por producto a una fecha.", ["asOf", "includeTransit"]),
        DeInventario("count-differences", "Diferencias de conteo", "Teórico, contado y diferencia de cada conteo cerrado.", ["from", "to", "onlyWithDifference"]),
        DeInventario("purchase-matches", "Cruce de compras a tres vías", "Lo pedido, lo recibido y lo facturado.", ["from", "to", "status"]),

        DeRecaudo("session-close", "Cierre de sesiones", "Cada sesión de caja: apertura, cierre, base, recibos y estado.", Rango),
        DeRecaudo("day-close", "Cierre del día por punto", "Esperado, contado y diferencia por medio de pago.", Rango),
        DeRecaudo("daily-collection", "Recaudo del día", "Lo recaudado, agrupado por punto, caja, medio, canal o producto (groupBy).", ["from", "to", "groupBy"]),
        DeRecaudo("receipts-by-cashier", "Recibos por cajero", "Recibos, valor aplicado, vueltas y anulaciones.", Rango),
        DeRecaudo("voided-receipts", "Recibos anulados", "Las anulaciones del rango con su motivo.", Rango),
        DeRecaudo("exceptions", "Excepciones del recibo", "Recibos con fecha valor anterior o digitados por contingencia.", Rango),
        DeRecaudo("unidentified-items", "Partidas por identificar", "Las partidas abiertas al corte con su antigüedad.", Corte),
        DeRecaudo("consolidated-collection", "Recaudo consolidado", "El recaudo del rango por todos los canales.", Rango),
        DeRecaudo("cash-box-movement", "Movimiento de caja", "El movimiento de cada sesión con su saldo y su arqueo.", Rango),
        DeRecaudo("third-party-collections", "Recaudo para terceros", "Lo recibido para terceros.", Rango),

        DeTesoreria("orders-by-state", "Órdenes de pago por estado", "Las órdenes vivas al corte con su antigüedad.", Corte),
        DeTesoreria("batches", "Lotes de pago", "Los lotes del rango con su total y su estado.", Rango),
        DeTesoreria("issued-checks", "Cheques girados", "Los cheques del rango con su estado.", Rango),
        DeTesoreria("bank-balances", "Saldos bancarios", "Por cuenta propia: libros, extracto y diferencia.", Corte),
        DeTesoreria("reconciliations", "Conciliaciones bancarias", "Las conciliaciones del rango con sus partidas y diferencia.", Rango),
        DeTesoreria("payment-vouchers", "Comprobantes de pago", "Los comprobantes del rango: bruto, retención y neto.", Rango),
        DeTesoreria("liquidity", "Liquidez", "La posición de liquidez.", Corte),
        DeTesoreria("cash-flow", "Flujo de caja", "El flujo de caja proyectado.", ["from", "to", "asOf"]),
        DeTesoreria("payables", "Cuentas por pagar", "Lo pendiente de pagar.", ["from", "to", "asOf"]),

        DeTransporte("vencimientos", "Vencimientos de documentos", "Los documentos de vehículos vencidos o por vencer (days).", ["days"]),
        DeTransporte("facturacion", "Facturación de servicios", "Los cargos de un período (period=aaaa-mm) por vehículo y servicio.", ["period"]),
        DeTransporte("facturacion-previa", "Vista previa de la facturación", "Lo que facturaría el período; no guarda nada.", ["period"]),
        DeTransporte("vehiculos", "Vehículos", "El parque con su estado.", []),

        DeNomina("resumen", "Resumen de una liquidación de nómina", "Los totales de la liquidación (sólo desde su pantalla).", ["runId"]),
        DeNomina("detalle", "Detalle de una liquidación de nómina", "Devengos y deducciones por empleado (sólo desde su pantalla).", ["runId"]),
        DeNomina("saldos-vacaciones", "Saldos de vacaciones", "Los días de vacaciones pendientes por empleado (asOf).", ["search"], Corte),
    ];

    private static readonly Dictionary<string, LecturaDelAsistente> PorClave = Todas.ToDictionary(l => l.Clave, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, LecturaDelAsistente> PorRuta = Todas.ToDictionary(l => l.Ruta, StringComparer.OrdinalIgnoreCase);

    public static LecturaDelAsistente? Buscar(string? clave) => clave is null ? null : PorClave.GetValueOrDefault(clave.Trim());

    /// <summary>
    /// La consulta que publicó la pantalla (<c>/api/reports/…?from=…</c>), si está en la lista; sus filtros, sólo los admitidos. Lo demás de la
    /// dirección (formato incluido) se descarta: el servidor arma la suya.
    /// </summary>
    public static (LecturaDelAsistente Lectura, IReadOnlyDictionary<string, string> Filtros)? DeLaPantalla(string? consulta)
    {
        if (string.IsNullOrWhiteSpace(consulta) || consulta.Length > 4000 || consulta[0] != '/') return null;
        var partes = consulta.Split('?', 2);
        var ruta = partes[0].TrimEnd('/');
        var filtros = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var par in partes.Length == 2 ? partes[1].Split('&', StringSplitOptions.RemoveEmptyEntries) : [])
        {
            var kv = par.Split('=', 2);
            var valor = kv.Length == 2 ? Uri.UnescapeDataString(kv[1].Replace('+', ' ')) : string.Empty;
            if (valor.Length > 0) filtros[Uri.UnescapeDataString(kv[0])] = valor;
        }

        // El estado de cuenta en pantalla tiene su propia ruta; el asistente lee la misma información por la vista del centro de informes.
        if (string.Equals(ruta, "/api/lending/person-statement", StringComparison.OrdinalIgnoreCase))
        {
            ruta = PorClave[EstadoDeCuenta].Ruta;
            if (filtros.Remove("personPublicId", out var persona)) filtros["person"] = persona;
            if (filtros.Remove("date", out var fecha)) filtros["asOf"] = fecha;
        }
        if (!PorRuta.TryGetValue(ruta, out var lectura)) return null;
        var admitidos = lectura.Filtros.Concat(lectura.FiltrosDePantalla).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (lectura, filtros.Where(f => admitidos.Contains(f.Key)).ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase));
    }

    private static LecturaDelAsistente Contable(string vista, string nombre, string descripcion, bool sinPersonas = false) =>
        new($"contabilidad/{vista}", nombre, descripcion, $"/api/reports/accounting/{vista}", DeContabilidad, DePantallaContable,
            NombreEsDeCatalogo: true, SeccionesSeguras: sinPersonas);

    private static LecturaDelAsistente DeCartera(string clave, string nombre, string descripcion, string[] filtros, bool datosPersonales, string[]? dePantalla = null) =>
        new(clave, nombre, descripcion, $"/api/reports/lending/{clave[(clave.IndexOf('/') + 1)..]}", filtros, dePantalla ?? DePantallaDeCartera,
            datosPersonales ? DatosDeCartera : null, NombreEsDeCatalogo: !datosPersonales, SeccionesSeguras: !datosPersonales);

    private static LecturaDelAsistente DeInventario(string vista, string nombre, string descripcion, string[] filtros) =>
        new($"inventario/{vista}", nombre, descripcion, $"/api/reports/inventory/{vista}", filtros,
            ["product", "warehouse", "category", "accountingGroup", "location", "lot", "supplier", "count"], NombreEsDeCatalogo: true);

    private static LecturaDelAsistente DeRecaudo(string vista, string nombre, string descripcion, string[] filtros) =>
        new($"recaudo/{vista}", nombre, descripcion, $"/api/reports/receipts/{vista}", filtros, ["branch", "point", "cashBox"]);

    private static LecturaDelAsistente DeTesoreria(string vista, string nombre, string descripcion, string[] filtros) =>
        new($"tesoreria/{vista}", nombre, descripcion, $"/api/reports/treasury/{vista}", filtros, ["account", "branch"]);

    private static LecturaDelAsistente DeTransporte(string vista, string nombre, string descripcion, string[] filtros) =>
        new($"transporte/{vista}", nombre, descripcion, $"/api/reports/transport/{vista}", filtros, ["status", "affiliation", "service", "serviceFilter", "run"]);

    private static LecturaDelAsistente DeNomina(string vista, string nombre, string descripcion, string[] dePantalla, string[]? filtros = null) =>
        new($"nomina/{vista}", nombre, descripcion, $"/api/reports/payroll/{vista}", filtros ?? [], dePantalla);
}
