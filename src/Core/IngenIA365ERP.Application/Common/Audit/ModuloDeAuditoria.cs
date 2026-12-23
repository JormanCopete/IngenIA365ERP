namespace IngenIA365ERP.Application.Common.Audit;

/// <summary>
/// De qué módulo es un evento de auditoría, deducido del espacio de nombres del comando o de la
/// entidad (feature 012, T3, T36; T059). <b>Una sola inferencia</b> para <c>AuditBehavior</c> y
/// <c>AuditableEntityInterceptor</c>: tenían cada uno la suya, con listas distintas, y un mismo cambio
/// podía quedar en un módulo por el comando y en otro por la entidad.
///
/// <para>
/// El orden importa, porque se busca por subcadena: los módulos de negocio primero (así
/// <c>Application.Inventory.Integration</c> es <c>Inventory</c> y <c>Application.Accounting.Inventory</c>
/// es <c>Accounting</c>), después los de plataforma de la 012, y <c>.Core</c> al final para que
/// <c>Core.Taxes</c> y <c>Core.PaymentMeans</c> no caigan en <c>Core</c>. El módulo decide la retención
/// (<c>AuditRetention</c>) y si el evento va encadenado (<see cref="AuditoriaEncadenada"/>).
/// </para>
/// </summary>
public static class ModuloDeAuditoria
{
    public const string Navigation = "Navigation";
    public const string Accounting = "Accounting";
    public const string Lending = "Lending";

    public const string Payroll = "Payroll";
    public const string Inventory = "Inventory";
    public const string Cdt = "CDT";
    public const string Debit = "Debit";
    public const string Treasury = "Treasury";

    /// <summary>Feature 015 (T0043; TR37, R-32): Recaudo; encadenado, con la conservación de <c>Conservacion.Anios</c> (diez años).</summary>
    public const string Receipts = "Receipts";

    /// <summary>Feature 015 (T0033, T0043; FR-227): la lista de go/no-go de una salida en vivo; encadenado, diez años.</summary>
    public const string GoLive = "GoLive";

    /// <summary>Feature 021: el canal digital del asociado (configuración, habilitaciones, avisos de pago); encadenado, diez años.</summary>
    public const string Channel = "Channel";
    public const string Security = "Security";
    public const string ElectronicInvoicing = "ElectronicInvoicing";
    public const string Integration = "Integration";
    public const string Approvals = "Approvals";
    public const string Alerts = "Alerts";
    public const string Parameters = "Parameters";
    public const string Taxes = "Taxes";
    public const string PaymentMeans = "PaymentMeans";

    /// <summary>Feature 013 (T67, T0092): habeas data, listas restrictivas y solicitudes del titular; encadenado, diez años.</summary>
    public const string Compliance = "Compliance";

    /// <summary>Feature 013 (T67, T0092): valores nacionales y su réplica; encadenado, diez años.</summary>
    public const string NationalValues = "NationalValues";
    public const string Audit = "Audit";
    public const string Web = "Web";
    public const string Admin = "Admin";

    /// <summary>Feature 020 (R2): Transporte (vehículos, conductores, servicios, facturación y envíos).</summary>
    public const string Transport = "Transport";

    /// <summary>Implantación (2026-11-28): el cotejo con cifras de referencia.</summary>
    public const string Implantacion = "Implantacion";
    public const string Core = "Core";

    /// <summary>Feature 041: el asistente integrado. Una pregunta deja quién, cuándo, pantalla, nivel y consumo; nunca su texto.</summary>
    public const string Assistant = "Assistant";

    /// <summary>Lo que devuelve <see cref="Inferir"/> cuando nada coincide y no se pide otra cosa.</summary>
    public const string General = "General";

    private static readonly (string Fragmento, string Modulo)[] Reglas =
    [
        // Feature 009 (FR-051): el ingreso a una opción del ERP es navegación, no una escritura del módulo.
        (".Audit.RegisterOptionAccess", Navigation),
        (".Accounting", Accounting),
        // Feature 014 (T007, R28): la regla «.Savings» de lo conservado se retiró con él; las captaciones son «.Lending».
        (".Lending", Lending),
        (".Payroll", Payroll),
        (".Inventory", Inventory),
        (".CDT", Cdt),
        (".Debit", Debit),
        // Feature 015 (T0043): Recaudo, y las cuentas bancarias de la persona con Tesorería (son destinos de giro; su lectura y su cambio
        // son sensibles, R-32), antes de .Core.
        (".Receipts", Receipts),
        // Feature 021: el canal digital, antes de .Core.
        (".Channel", Channel),
        (".Core.PersonBankAccounts", Treasury),
        (".Common.GoLive", GoLive),
        (".Treasury", Treasury),
        (".Security", Security),
        // Feature 012 (T3, T36): plataforma del comercio, antes de .Core.
        (".ElectronicInvoicing", ElectronicInvoicing),
        (".Integration", Integration),
        (".Approvals", Approvals),
        (".Alerts", Alerts),
        (".Parameters", Parameters),
        (".Core.Taxes", Taxes),
        (".Core.PaymentMeans", PaymentMeans),
        (".Core.Payments", PaymentMeans),
        (".Audit", Audit),
        (".Web", Web),
        // Feature 013 (T67, T0092): cumplimiento y valores nacionales, antes de .Admin y de .Core.
        (".Compliance", Compliance),
        (".NationalValues", NationalValues),
        (".Admin", Admin),
        // Feature 020 (R2): Transporte, antes de .Core.
        (".Transport", Transport),
        // Feature 041: el asistente integrado, antes de .Core.
        (".Assistant", Assistant),
        (".Core", Core),
    ];

    /// <param name="espacioDeNombres">El del comando o la entidad.</param>
    /// <param name="sinModulo">Qué devolver si no coincide nada (la entidad dice <c>Unknown</c>).</param>
    public static string Inferir(string? espacioDeNombres, string sinModulo = General)
    {
        if (string.IsNullOrEmpty(espacioDeNombres)) return sinModulo;
        foreach (var (fragmento, modulo) in Reglas)
        {
            if (Contiene(espacioDeNombres, fragmento)) return modulo;
        }
        return sinModulo;
    }

    /// <summary>
    /// El fragmento tiene que ser un segmento entero o el principio de uno terminado en punto o fin:
    /// <c>.Core</c> no coincide con <c>.CoreBanking</c>, pero <c>.Core.Taxes</c> sí con <c>.Core.Taxes.Import</c>.
    /// </summary>
    private static bool Contiene(string ns, string fragmento)
    {
        var desde = 0;
        while (true)
        {
            var i = ns.IndexOf(fragmento, desde, StringComparison.Ordinal);
            if (i < 0) return false;
            var fin = i + fragmento.Length;
            if (fin == ns.Length || ns[fin] == '.') return true;
            desde = i + 1;
        }
    }
}
