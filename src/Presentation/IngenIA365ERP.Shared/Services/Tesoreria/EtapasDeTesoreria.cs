namespace IngenIA365ERP.Shared.Services.Tesoreria;

/// <summary>
/// Feature 034 (2026-12-03, pedido del dueño): los nombres en español de los estados de Tesorería y la <b>etapa</b> a la que pertenece cada uno. Los estados
/// internos no cambian (son la trazabilidad); la persona ve cuatro etapas: Por pagar, Programado, En proceso y Pagado (o Devuelto o anulado). Espejo de
/// <c>Application/Treasury/Common/NombresDeTesoreria</c>; los enums viajan como número. Las pantallas de órdenes, lotes, archivos y resultados leen de aquí
/// para que un estado se llame igual en todas. (nuevo)
/// </summary>
public static class EtapasDeTesoreria
{
    public const string PorPagar = "Por pagar";
    public const string Programado = "Programado";
    public const string EnProceso = "En proceso";
    public const string Pagado = "Pagado";
    public const string Devuelto = "Devuelto o anulado";

    /// <summary>Las cuatro etapas del pago, en orden, con lo que significa cada una para quien paga.</summary>
    public static IReadOnlyList<(string Etapa, string Significa)> Etapas { get; } =
    [
        (PorPagar, "Se debe y todavía no tiene orden de pago: una cuenta por pagar contable (causada en Contabilidad) o una factura de proveedor. Se programa con «Programar pago»."),
        (Programado, "Tiene orden de pago con fecha y cuenta de salida. Si le falta algo (cuenta destino, aprobación), la orden lo dice; cuando está lista, se paga con «Pagar seleccionadas»."),
        (EnProceso, "Está en un lote: por aprobar, aprobado, con archivo generado o enviado al banco. Falta que el banco responda o que se confirme el pago con su soporte."),
        (Pagado, "El banco lo giró (o se cobró el cheque) y quedó el comprobante de pago. Si el banco lo devolvió o se anuló, vuelve a programarse con un regiro."),
    ];

    /// <summary>Las palabras del módulo, para la ayuda de cada pantalla.</summary>
    public static IReadOnlyList<(string Termino, string Significa)> Glosario { get; } =
    [
        ("Cuenta por pagar", "Lo que la cooperativa debe a un tercero según Contabilidad (un saldo crédito con documento cruce) o una factura de proveedor de Compras."),
        ("Orden de pago", "La instrucción de pagar a una persona un valor, desde una cuenta propia, en una fecha. Nace al programar el pago o llega sola de Cartera, Captaciones, Recaudo o Compras."),
        ("Lote", "Un grupo de órdenes que sale de una misma cuenta y de una misma forma (archivo plano, portal del banco o cheques). Se aprueba por monto."),
        ("Archivo de pago", "El archivo plano que se carga en el banco. Marcarlo enviado no deja nada pagado: eso lo dice la respuesta del banco."),
        ("Resultado", "Lo que respondió el banco por cada orden: girada, rechazada o cheque no cobrado. Una girada genera el comprobante de pago."),
        ("Regiro", "Una orden nueva que reemplaza a una rechazada o anulada, con la misma deuda y la cuenta destino corregida."),
        ("Reverso", "Deshace un pago confirmado por error (el dinero no salió): la orden queda reversada, su comprobante anulado y Contabilidad recibe el espejo. Sólo cuentas por pagar contables y órdenes manuales; lo hace otra persona, con motivo."),
    ];

    public static string EstadoDeOrden(int estado) => estado switch
    {
        1 => "Recibida", 2 => "Pendiente", 3 => "Lista", 4 => "En lote", 5 => "Aprobada", 6 => "Enviada al banco", 7 => "Girada", 8 => "Rechazada",
        9 => "Cheque no cobrado", 10 => "Anulada", 11 => "Rechazada al llegar", 12 => "Agrupada", 13 => "Reversada", _ => "—",
    };

    public static string EtapaDeOrden(int estado) => estado switch
    {
        1 or 2 or 3 => Programado,
        4 or 5 or 6 or 12 => EnProceso,
        7 => Pagado,
        _ => Devuelto,
    };

    public static string EstadoDeLote(int estado) => estado switch
    {
        1 => "Borrador", 2 => "Por aprobar", 3 => "Aprobado", 4 => "Archivo generado", 5 => "Enviado al banco", 6 => "Confirmado en parte", 7 => "Confirmado",
        8 => "Rechazado por el banco", 9 => "Anulado", _ => "—",
    };

    public static string EtapaDeLote(int estado) => estado switch
    {
        1 => Programado,
        7 => Pagado,
        8 or 9 => Devuelto,
        _ => EnProceso,
    };

    public static string FormaDeOrden(int forma) => forma switch { 1 => "Transferencia", 2 => "Cheque", 3 => "Pago a tercero", 4 => "Pago ya hecho (PSE o débito)", _ => "—" };

    public static string FormaDeLote(int forma) => forma switch { 1 => "Archivo plano", 2 => "Portal del banco", 3 => "Cheques", _ => "—" };

    public static string Origen(int origen) => origen switch
    {
        1 => "Desembolso de crédito", 2 => "Pago de captaciones", 3 => "Devolución de Recaudo", 4 => "Orden manual", 5 => "Factura de proveedor",
        6 => "Cuenta por pagar contable", _ => "—",
    };

    public static string Resultado(int resultado) => resultado switch
    {
        1 => "Girada", 2 => "Rechazada por el banco", 3 => "Cheque no cobrado", 4 => "Anulada", 5 => "Pago reversado", _ => "—",
    };

    /// <summary>Las marcas antifraude de una orden, en palabras.</summary>
    public static string Marcas(int marcas) => string.Join(", ", new[]
    {
        (1, "cuenta cambiada"), (2, "cuenta compartida"), (4, "cuenta de un usuario interno"), (8, "importada sin certificación"),
    }.Where(x => (marcas & x.Item1) != 0).Select(x => x.Item2));

    /// <summary>Por qué una orden quedó pendiente y qué hacer, en palabras de la persona (los códigos los deja la validación de órdenes del servidor).</summary>
    public static string Motivo(string codigo) => codigo switch
    {
        "Treasury.Order.DestinationMissing" => "El beneficiario no tiene cuenta bancaria: regístrela en Cuentas destino o pague con cheque.",
        "Treasury.Order.DestinationNotRegistered" => "La cuenta destino no está registrada y activa: apruébela en Cuentas destino.",
        "Treasury.Order.DestinationWaiting" => "La cuenta destino está aprobada pero en sus días de espera: se podrá pagar desde la fecha que indica Cuentas destino.",
        "Treasury.BankAccount.BankWithoutTransferCode" => "El banco de la cuenta destino no tiene código ACH: complételo en Bancos o pague con cheque.",
        "Treasury.Order.BindingListMatch" => "El beneficiario coincidió en una lista vinculante: lo revisa el oficial de cumplimiento antes de pagar.",
        "Treasury.Order.BeneficiaryNotFound" => "El beneficiario no existe o fue eliminado.",
        "Treasury.ManualOrder.PendingApproval" => "La orden manual espera sus aprobaciones.",
        "Treasury.Order.InvalidAmount" => "El valor de la orden no es válido.",
        "Treasury.Order.InvalidForm" => "La forma de pago no es válida para esta orden.",
        "PaidByLendingFile" => "Se paga con el archivo de desembolsos de Cartera, no por un lote de Tesorería.",
        "AlreadyInBatch" => "Ya está en otro lote vigente.",
        "NotReady" => "Todavía no está lista: vuelva a validarla y revise sus motivos.",
        "FormMismatch" => "Su forma de pago no cabe en este lote (los cheques van en un lote de cheques; las transferencias, en archivo o portal).",
        "InvalidAmount" => "No tiene valor por pagar.",
        "VoidRequested" => "Su origen pidió anularla.",
        "ScheduledForOtherBank" => "Está programada para salir de otra cuenta propia: cámbiela con «Reprogramar» o ármela en un lote de esa cuenta.",
        _ => codigo,
    };

    /// <summary>
    /// 2026-12-04: el motivo de una orden con su cuenta destino a la vista. «No está registrada» sin decir cuál confundía: se aprobaba otra cuenta del
    /// beneficiario y la orden seguía pendiente, porque espera la que trajo el origen.
    /// </summary>
    public static string Motivo(string codigo, OrdenDePagoDto orden)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (codigo != "Treasury.Order.DestinationNotRegistered") return Motivo(codigo);
        var cuenta = string.Join(" ", new[] { orden.DestinationBankName ?? orden.DestinationBankCode, TipoDeCuenta(orden.DestinationAccountType),
            orden.DestinationAccountNumberMasked }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return $"La orden paga a la cuenta {cuenta}, que el beneficiario no tiene registrada y activa: regístrela y apruébela en Cuentas destino, " +
            "o cámbiela por una cuenta ya registrada con «Resolver destino» en Órdenes de pago.";
    }

    /// <summary>Si la orden está pendiente porque su cuenta destino falta o no está registrada: Tesorería la resuelve con «Resolver destino».</summary>
    public static bool DestinoPorResolver(OrdenDePagoDto orden) =>
        orden.PendingReasons.Any(m => m is "Treasury.Order.DestinationMissing" or "Treasury.Order.DestinationNotRegistered");

    /// <summary>El texto de «Resolver destino»: qué le pasa a la cuenta de la orden y qué se puede hacer.</summary>
    public static string TextoDeResolucion(OrdenDePagoDto orden) =>
        orden.PendingReasons.Contains("Treasury.Order.DestinationNotRegistered")
            ? Motivo("Treasury.Order.DestinationNotRegistered", orden) + $" Elija una cuenta registrada y activa de {orden.BeneficiaryName}, o gire la orden por cheque. " +
              "El módulo de origen conserva la cuenta con la que la pidió."
            : $"{orden.BeneficiaryName} llegó sin cuenta destino. Complétela con una cuenta registrada y activa del beneficiario, o gire la orden por cheque.";

    private static string? TipoDeCuenta(string? tipo) => tipo?.Trim().ToUpperInvariant() switch
    {
        "SAVINGS" or "AHORROS" or "1" => "ahorros",
        "CHECKING" or "CORRIENTE" or "2" => "corriente",
        null or "" => null,
        _ => tipo,
    };

    /// <summary>Si el motivo lo resuelve Tesorería en Cuentas destino (registrar o aprobar la cuenta del beneficiario).</summary>
    public static bool SeResuelveEnCuentasDestino(string codigo) =>
        codigo is "Treasury.Order.DestinationMissing" or "Treasury.Order.DestinationNotRegistered" or "Treasury.Order.DestinationWaiting";

    /// <summary>El paso que sigue con un lote según su estado y su forma, con la pantalla donde se hace.</summary>
    public static (string Texto, string? Enlace, string? Rotulo)? SiguientePasoDelLote(int estado, int forma, string numero) => (estado, forma) switch
    {
        (1, _) => ("enviarlo a aprobación.", null, null),
        (2, _) => ("lo aprueba quien tenga el permiso de aprobar lotes (con «una persona hace todo», también quien lo preparó).", null, null),
        (3, 1) => ("generar el archivo del banco.", null, null),
        (3, 2) => ("hacer el pago en el portal del banco y, con la constancia, «Confirmar pagado» en el lote (lo deja enviado y pagado de una vez).",
            $"/tesoreria/lotes?lote={Uri.EscapeDataString(numero)}", "Abrir el lote"),
        (3 or 5 or 6, 3) => ("emitir los cheques del lote.", "/tesoreria/cheques-girados", "Ir a Cheques girados"),
        (4, _) => ("descargar el archivo, cargarlo en el banco y marcarlo enviado.", "/tesoreria/archivos-de-pago", "Ir a Archivos de pago"),
        (5 or 6, _) => ("cuando el banco confirme, «Confirmar pagado» en el lote con la constancia (todas sus órdenes de una vez); si alguna se rechazó, regístrela en Resultados del giro.",
            $"/tesoreria/lotes?lote={Uri.EscapeDataString(numero)}", "Abrir el lote"),
        _ => null,
    };

    /// <summary>El nombre de un archivo de pago según lo último que le pasó.</summary>
    public static string EstadoDeArchivo(DateTime? enviado, DateTime? descargado, DateTime? anulado, DateTime? rechazado) =>
        rechazado is not null ? "Rechazado por el banco"
        : anulado is not null ? "Anulado"
        : enviado is not null ? "Enviado al banco"
        : descargado is not null ? "Descargado"
        : "Generado";
}
