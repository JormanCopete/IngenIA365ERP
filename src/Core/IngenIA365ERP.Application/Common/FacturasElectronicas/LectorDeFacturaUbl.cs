using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Common.FacturasElectronicas;

/// <summary>Un impuesto de una línea leída del XML. (nuevo)</summary>
public sealed record ImpuestoLeido(string Code, decimal? Rate, decimal Amount)
{
    /// <summary>2026-12-21 (feature 039): la base que dice el XML (<c>TaxableAmount</c>).</summary>
    public decimal Base { get; init; }
}

/// <summary>Una línea leída del XML: códigos del proveedor y de barras, descripción, cantidad, unidad, precio, descuento e impuestos. (nuevo)</summary>
public sealed record LineaLeida(string? SupplierItemCode, string? Barcode, string Description, decimal Quantity, string? UnitCode,
    decimal UnitPrice, decimal Discount, IReadOnlyList<ImpuestoLeido> Taxes)
{
    /// <summary>2026-12-21 (feature 039): el valor neto de la línea que dice el XML (<c>LineExtensionAmount</c>); nulo si no lo trae.</summary>
    public decimal? LineExtension { get; init; }
}

/// <summary>
/// Los totales del XML: <see cref="HeaderDiscount"/> y <see cref="HeaderCharges"/> son los de la cabecera (no se reparten a las líneas);
/// <see cref="FromLines"/>, lo que dan las líneas (cantidad × precio − descuento + impuestos); <see cref="Difference"/>, el valor a pagar
/// menos ése. (nuevo)
/// </summary>
public sealed record TotalesLeidos(decimal LineExtension, decimal TaxExclusive, decimal TaxInclusive, decimal Payable,
    decimal HeaderDiscount = 0m, decimal HeaderCharges = 0m, decimal FromLines = 0m, decimal Difference = 0m);

/// <summary>
/// Lo que el XML dice del emisor, para crear su persona con los datos puestos (feature 039). <see cref="Responsibilities"/>: los
/// <c>TaxLevelCode</c> (O-13 gran contribuyente, O-15 autorretenedor, O-23 agente de retención de IVA, O-47 régimen simple). (nuevo)
/// </summary>
public sealed record EmisorLeido(string? CheckDigit, bool IsCompany, string? Address, string? CityCode, string? CityName, string? Phone, string? Email,
    IReadOnlyList<string> Responsibilities)
{
    public bool Tiene(string responsabilidad) => Responsibilities.Contains(responsabilidad, StringComparer.OrdinalIgnoreCase);

    public bool IsSelfWithholder => Tiene("O-15");
    public bool IsLargeContributor => Tiene("O-13");
    public bool IsVatWithholdingAgent => Tiene("O-23");
    public bool IsSimpleTaxRegime => Tiene("O-47");
}

/// <summary>El XML o el PDF que venía en el archivo, con su nombre, para guardarlo como soporte (feature 039). (nuevo)</summary>
public sealed record ArchivoLeido(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Lo que el lector saca del XML de la factura del proveedor. (nuevo) <see cref="Warnings"/> (2026-11-13): lo que la persona debe revisar
/// antes de guardar —un descuento o un cargo a nivel de la factura, o un valor a pagar distinto del que dan las líneas—.
/// </summary>
public sealed record FacturaLeida(
    string SupplierTaxId,
    string SupplierName,
    string? Prefix,
    string Number,
    string? Cufe,
    DateOnly IssueDate,
    DateOnly? DueDate,
    string PaymentForm,
    IReadOnlyList<LineaLeida> Lines,
    TotalesLeidos Totals,
    IReadOnlyList<string>? Warnings = null)
{
    /// <summary>Feature 039: es una nota crédito (sólo <see cref="LectorDeFacturaUbl.LeerDocumento"/> la entrega).</summary>
    public bool IsCreditNote { get; init; }

    /// <summary>Feature 039: el emisor, para prellenar su persona y sus responsabilidades tributarias.</summary>
    public EmisorLeido? Supplier { get; init; }

    /// <summary>Feature 039: los impuestos de la cabecera, uno por código y tarifa (el total que manda si las líneas suman distinto por centavos).</summary>
    public IReadOnlyList<ImpuestoLeido> HeaderTaxes { get; init; } = [];

    /// <summary>Feature 039: lo ya pagado antes de la factura (<c>PrePaidAmount</c>), que baja el valor a pagar.</summary>
    public decimal Prepaid { get; init; }

    /// <summary>Feature 039: en una nota, el número y el CUFE de la factura que corrige.</summary>
    public string? CorrectedNumber { get; init; }

    public string? CorrectedCufe { get; init; }
}

/// <summary>
/// El lector de la factura electrónica del proveedor (feature 012, T345; api.md §14.4 <c>POST /prefill</c>; E10): lee en memoria
/// un XML UBL 2.1 de factura, el <c>AttachedDocument</c> que lo envuelve o el ZIP que trae cualquiera de los dos, y devuelve
/// prefijo, número, CUFE, fechas, forma de pago, líneas con sus impuestos y totales. <b>No guarda el archivo</b>: no conoce el
/// almacén de adjuntos. Un PDF, un archivo que no es XML o un XML que no es UBL: <c>Inventory.SupplierInvoice.FileUnreadable</c>;
/// una nota crédito o débito: <c>.NotAnInvoice</c>. Feature 039: <see cref="LeerNotaCredito"/> lee la nota crédito, con el mismo cuidado, y rechaza la
/// factura. (nuevo)
/// <para>
/// 2026-11-13: los descuentos y cargos de la <b>cabecera</b> (<c>cac:AllowanceCharge</c> de la factura, o
/// <c>AllowanceTotalAmount</c>/<c>ChargeTotalAmount</c> sin detalle) no se reparten a las líneas: en la factura electrónica de la DIAN no
/// bajan la base de los impuestos de las líneas, y repartirlos cambiaría el IVA descontable frente al del proveedor. Se devuelven en los
/// totales con lo que dan las líneas (cantidad × precio − descuento + impuestos) y la diferencia con el valor a pagar del XML, y con un
/// aviso para que la persona los registre aparte. Antes se ignoraban sin decir nada.
/// </para>
/// </summary>
public sealed class LectorDeFacturaUbl
{
    public const string EspacioFactura = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public const string EspacioNotaCredito = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
    public const string EspacioNotaDebito = "urn:oasis:names:specification:ubl:schema:xsd:DebitNote-2";
    public const string EspacioAdjunto = "urn:oasis:names:specification:ubl:schema:xsd:AttachedDocument-2";

    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Sts = "dian:gov:co:facturaelectronica:Structures-2-1";

    /// <summary>El tope de lo que se lee (un XML de factura no llega ni cerca).</summary>
    public const int TamanoMaximo = 10 * 1024 * 1024;

    /// <summary>
    /// Feature 039: como <see cref="Leer"/> y además admite la nota crédito y entrega los archivos que venían (el XML y, del ZIP, el PDF),
    /// para guardarlos como soporte de la factura de servicios.
    /// </summary>
    public Result<(FacturaLeida Documento, IReadOnlyList<ArchivoLeido> Archivos)> LeerDocumento(byte[] contenido, string? nombre = null)
    {
        var leida = Leer(contenido, SeEspera.FacturaONota);
        if (leida.IsFailure) return Result.Failure<(FacturaLeida, IReadOnlyList<ArchivoLeido>)>(leida.Error);
        return Result.Success<(FacturaLeida, IReadOnlyList<ArchivoLeido>)>((leida.Value, Archivos(contenido, nombre, leida.Value)));
    }

    /// <summary>Qué documento se admite: Compras lee facturas, la nota del proveedor sólo notas y las facturas de servicios cualquiera de las dos.</summary>
    private enum SeEspera
    {
        Factura,
        NotaCredito,
        FacturaONota,
    }

    private static IReadOnlyList<ArchivoLeido> Archivos(byte[] contenido, string? nombre, FacturaLeida leida)
    {
        if (!EmpiezaCon(contenido, "PK"))
            return [new ArchivoLeido(string.IsNullOrWhiteSpace(nombre) ? $"{leida.Prefix}{leida.Number}.xml" : Path.GetFileName(nombre), "application/xml", contenido)];
        using var zip = new ZipArchive(new MemoryStream(contenido), ZipArchiveMode.Read);
        var archivos = new List<ArchivoLeido>();
        foreach (var e in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            var tipo = e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? "application/xml"
                : e.FullName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : null;
            if (tipo is null || e.Length > TamanoMaximo || archivos.Any(a => a.ContentType == tipo)) continue;
            using var entrada = e.Open();
            using var memoria = new MemoryStream();
            entrada.CopyTo(memoria);
            archivos.Add(new ArchivoLeido(e.Name, tipo, memoria.ToArray()));
        }
        return archivos;
    }

    /// <summary>La factura del proveedor.</summary>
    public Result<FacturaLeida> Leer(byte[] contenido) => Leer(contenido, SeEspera.Factura);

    /// <summary>Feature 039: la nota crédito del proveedor (<c>CreditNote</c>), con la factura que corrige; el CUFE de lo leído es su CUDE.</summary>
    public Result<FacturaLeida> LeerNotaCredito(byte[] contenido) => Leer(contenido, SeEspera.NotaCredito);

    private static Result<FacturaLeida> Leer(byte[] contenido, SeEspera espera)
    {
        if (contenido.Length == 0) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("El archivo está vacío."));
        if (contenido.Length > TamanoMaximo) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("El archivo es demasiado grande."));
        if (EmpiezaCon(contenido, "%PDF")) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("Es un PDF: suba el XML de la factura electrónica."));
        if (EmpiezaCon(contenido, "PK")) return DesdeZip(contenido, espera);
        return DesdeXml(contenido, profundidad: 0, espera);
    }

    private static Result<FacturaLeida> DesdeZip(byte[] contenido, SeEspera espera)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(contenido), ZipArchiveMode.Read);
            var xml = zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.FullName, StringComparer.Ordinal).FirstOrDefault();
            if (xml is null) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("El ZIP no trae ningún XML."));
            if (xml.Length > TamanoMaximo) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("El XML del ZIP es demasiado grande."));
            using var entrada = xml.Open();
            using var memoria = new MemoryStream();
            entrada.CopyTo(memoria);
            return DesdeXml(memoria.ToArray(), profundidad: 0, espera);
        }
        catch (InvalidDataException ex)
        {
            return Falla(ErroresDeLaFacturaLeida.FileUnreadable($"El ZIP está dañado: {ex.Message}"));
        }
    }

    private static Result<FacturaLeida> DesdeXml(byte[] contenido, int profundidad, SeEspera espera)
    {
        XDocument documento;
        try
        {
            using var lector = XmlReader.Create(new MemoryStream(contenido), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            documento = XDocument.Load(lector);
        }
        catch (XmlException ex)
        {
            return Falla(ErroresDeLaFacturaLeida.FileUnreadable($"No es un XML válido: {ex.Message}"));
        }
        return Interpretar(documento, profundidad, espera);
    }

    private static Result<FacturaLeida> Interpretar(XDocument documento, int profundidad, SeEspera espera)
    {
        var raiz = documento.Root!;
        var espacio = raiz.Name.NamespaceName;
        if (espacio == EspacioAdjunto && profundidad == 0)
        {
            // El AttachedDocument trae la factura como texto en cac:Attachment/cac:ExternalReference/cbc:Description.
            var interno = raiz.Element(Cac + "Attachment")?.Element(Cac + "ExternalReference")?.Element(Cbc + "Description")?.Value;
            if (string.IsNullOrWhiteSpace(interno)) return Falla(ErroresDeLaFacturaLeida.FileUnreadable("El AttachedDocument no trae la factura."));
            return DesdeXml(Encoding.UTF8.GetBytes(interno.Trim()), profundidad + 1, espera);
        }
        var esNota = espacio == EspacioNotaCredito && raiz.Name.LocalName == "CreditNote";
        if (esNota && espera == SeEspera.Factura) return Falla(ErroresDeLaFacturaLeida.NotAnInvoice("nota crédito"));
        if (espacio == EspacioNotaDebito) return Falla(ErroresDeLaFacturaLeida.NotAnInvoice("nota débito"));
        if (!esNota && espera == SeEspera.NotaCredito)
            return Falla(espacio == EspacioFactura ? ErroresDeLaFacturaLeida.NotACreditNote() : ErroresDeLaFacturaLeida.FileUnreadable("No es una nota crédito electrónica UBL 2.1."));
        if (!esNota && (espacio != EspacioFactura || raiz.Name.LocalName != "Invoice"))
            return Falla(ErroresDeLaFacturaLeida.FileUnreadable("No es una factura electrónica UBL 2.1."));

        try
        {
            var id = Texto(raiz, Cbc + "ID") ?? throw new FormatException("El documento no trae su número (cbc:ID).");
            var prefijo = raiz.Descendants(Sts + "Prefix").Select(e => e.Value.Trim()).FirstOrDefault(p => p.Length > 0 && id.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            prefijo ??= new string(id.TakeWhile(c => !char.IsDigit(c)).ToArray());
            var numero = id[prefijo.Length..];

            var medio = raiz.Element(Cac + "PaymentMeans");
            var formaDePago = Texto(medio, Cbc + "ID") == "2" ? "Credit" : "Cash";
            var vence = Fecha(Texto(raiz, Cbc + "DueDate") ?? Texto(medio, Cbc + "PaymentDueDate"));

            var proveedor = raiz.Element(Cac + "AccountingSupplierParty")?.Element(Cac + "Party");
            var esquema = proveedor?.Element(Cac + "PartyTaxScheme");
            var nit = Texto(esquema, Cbc + "CompanyID") ?? Texto(proveedor?.Element(Cac + "PartyLegalEntity"), Cbc + "CompanyID") ?? string.Empty;
            var nombre = Texto(esquema, Cbc + "RegistrationName") ?? Texto(proveedor?.Element(Cac + "PartyLegalEntity"), Cbc + "RegistrationName") ?? string.Empty;

            var lineas = raiz.Elements(Cac + (esNota ? "CreditNoteLine" : "InvoiceLine")).Select(l =>
            {
                var cantidad = l.Element(Cbc + (esNota ? "CreditedQuantity" : "InvoicedQuantity"));
                var item = l.Element(Cac + "Item");
                var descuento = l.Elements(Cac + "AllowanceCharge")
                    .Where(a => Texto(a, Cbc + "ChargeIndicator") == "false")
                    .Sum(a => Decimal(Texto(a, Cbc + "Amount")));
                var impuestos = Impuestos(l);
                return new LineaLeida(
                    Texto(item?.Element(Cac + "SellersItemIdentification"), Cbc + "ID"),
                    Texto(item?.Element(Cac + "StandardItemIdentification"), Cbc + "ID"),
                    Texto(item, Cbc + "Description") ?? string.Empty,
                    Decimal(cantidad?.Value),
                    cantidad?.Attribute("unitCode")?.Value,
                    Decimal(Texto(l.Element(Cac + "Price"), Cbc + "PriceAmount")),
                    descuento,
                    impuestos)
                {
                    LineExtension = Texto(l, Cbc + "LineExtensionAmount") is { } neto ? Decimal(neto) : null,
                };
            }).ToList();

            var corregida = esNota ? raiz.Element(Cac + "BillingReference")?.Element(Cac + "InvoiceDocumentReference") : null;
            var totales = raiz.Element(Cac + "LegalMonetaryTotal");
            var pagar = Decimal(Texto(totales, Cbc + "PayableAmount"));
            var cabecera = DeLaCabecera(raiz, totales, lineas);
            var deLasLineas = lineas.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero) - l.Discount + l.Taxes.Sum(t => t.Amount));
            var diferencia = pagar - deLasLineas;
            return Result.Success(new FacturaLeida(
                nit.Trim(), nombre.Trim(),
                string.IsNullOrEmpty(prefijo) ? null : prefijo,
                numero,
                Texto(raiz, Cbc + "UUID")?.ToLowerInvariant(),
                Fecha(Texto(raiz, Cbc + "IssueDate")) ?? throw new FormatException("El documento no trae su fecha de emisión."),
                vence,
                formaDePago,
                lineas,
                new TotalesLeidos(Decimal(Texto(totales, Cbc + "LineExtensionAmount")), Decimal(Texto(totales, Cbc + "TaxExclusiveAmount")),
                    Decimal(Texto(totales, Cbc + "TaxInclusiveAmount")), pagar, cabecera.Descuento, cabecera.Cargos, deLasLineas, diferencia),
                Avisos(cabecera.Descuento, cabecera.Cargos, cabecera.Anticipo, pagar, deLasLineas, diferencia))
            {
                IsCreditNote = esNota,
                Supplier = Emisor(raiz, proveedor, esquema),
                HeaderTaxes = Impuestos(raiz),
                Prepaid = cabecera.Anticipo,
                CorrectedNumber = Texto(corregida, Cbc + "ID"),
                CorrectedCufe = Texto(corregida, Cbc + "UUID")?.ToLowerInvariant(),
            });
        }
        catch (FormatException ex)
        {
            return Falla(ErroresDeLaFacturaLeida.FileUnreadable(ex.Message));
        }
    }

    /// <summary>Los impuestos (<c>TaxTotal/TaxSubtotal</c>) de una línea o de la cabecera, sin las retenciones informadas (<c>WithholdingTaxTotal</c>).</summary>
    private static List<ImpuestoLeido> Impuestos(XElement padre) =>
        padre.Elements(Cac + "TaxTotal").Elements(Cac + "TaxSubtotal").Select(s =>
        {
            var categoria = s.Element(Cac + "TaxCategory");
            var porcentaje = Texto(categoria, Cbc + "Percent");
            return new ImpuestoLeido(Texto(categoria?.Element(Cac + "TaxScheme"), Cbc + "ID") ?? string.Empty,
                porcentaje is null ? null : Decimal(porcentaje) / 100m, Decimal(Texto(s, Cbc + "TaxAmount")))
            {
                Base = Decimal(Texto(s, Cbc + "TaxableAmount")),
            };
        }).ToList();

    private static EmisorLeido Emisor(XElement raiz, XElement? parte, XElement? esquema)
    {
        var direccion = esquema?.Element(Cac + "RegistrationAddress") ?? parte?.Element(Cac + "PhysicalLocation")?.Element(Cac + "Address");
        var contacto = parte?.Element(Cac + "Contact");
        return new EmisorLeido(
            esquema?.Element(Cbc + "CompanyID")?.Attribute("schemeID")?.Value is { Length: > 0 } dv ? dv.Trim() : null,
            Texto(raiz.Element(Cac + "AccountingSupplierParty"), Cbc + "AdditionalAccountID") != "2",
            Texto(direccion?.Element(Cac + "AddressLine"), Cbc + "Line"),
            Texto(direccion, Cbc + "ID"),
            Texto(direccion, Cbc + "CityName"),
            Texto(contacto, Cbc + "Telephone"),
            Texto(contacto, Cbc + "ElectronicMail"),
            (Texto(esquema, Cbc + "TaxLevelCode") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    /// <summary>
    /// 2026-11-13: los descuentos y cargos de la cabecera (sus <c>cac:AllowanceCharge</c>; sin ellos, <c>AllowanceTotalAmount</c> y
    /// <c>ChargeTotalAmount</c> si no son la suma de los de las líneas) y el anticipo (<c>PrePaidAmount</c>), que también baja el valor a pagar.
    /// </summary>
    private static (decimal Descuento, decimal Cargos, decimal Anticipo) DeLaCabecera(XElement raiz, XElement? totales, IReadOnlyList<LineaLeida> lineas)
    {
        var propios = raiz.Elements(Cac + "AllowanceCharge").ToList();
        var descuento = propios.Where(a => Texto(a, Cbc + "ChargeIndicator") == "false").Sum(a => Decimal(Texto(a, Cbc + "Amount")));
        var cargos = propios.Where(a => Texto(a, Cbc + "ChargeIndicator") == "true").Sum(a => Decimal(Texto(a, Cbc + "Amount")));
        if (descuento == 0m && Decimal(Texto(totales, Cbc + "AllowanceTotalAmount")) is var totalDescuentos && totalDescuentos > 0m
            && totalDescuentos != lineas.Sum(l => l.Discount))
            descuento = totalDescuentos;
        if (cargos == 0m && Decimal(Texto(totales, Cbc + "ChargeTotalAmount")) is var totalCargos && totalCargos > 0m)
            cargos = totalCargos;
        return (descuento, cargos, Decimal(Texto(totales, Cbc + "PrePaidAmount")));
    }

    /// <summary>
    /// 2026-11-13: el aviso de lo que el XML trae fuera de las líneas y la diferencia del valor a pagar con lo que dan las líneas (un peso o
    /// más). Sin nada de eso, ninguno.
    /// </summary>
    private static IReadOnlyList<string> Avisos(decimal descuento, decimal cargos, decimal anticipo, decimal pagar, decimal deLasLineas, decimal diferencia)
    {
        if (descuento <= 0m && cargos <= 0m && Math.Abs(diferencia) < 1m) return [];
        var partes = new List<string>();
        if (descuento > 0m) partes.Add($"un descuento a nivel de la factura de {descuento:N2}");
        if (cargos > 0m) partes.Add($"cargos a nivel de la factura de {cargos:N2}");
        if (anticipo > 0m) partes.Add($"un anticipo de {anticipo:N2}");
        var trae = partes.Count == 0 ? string.Empty : $"El XML trae {string.Join(", ", partes)} fuera de sus líneas. ";
        var nota = descuento > 0m || cargos > 0m
            ? " En la factura electrónica ese descuento o cargo no cambia la base del IVA de las líneas: regístrelo aparte (por ejemplo, con una nota del proveedor)."
            : anticipo > 0m ? " El anticipo se cruza al pagar la factura." : " Revise las cantidades, los precios y los descuentos de las líneas.";
        return [$"{trae}El valor a pagar del XML ({pagar:N2}) difiere en {diferencia:N2} del que resulta de las líneas ({deLasLineas:N2}).{nota}"];
    }

    private static string? Texto(XElement? padre, XName nombre) =>
        padre?.Element(nombre)?.Value is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    private static decimal Decimal(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? 0m : decimal.Parse(texto.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture);

    private static DateOnly? Fecha(string? texto) =>
        texto is null ? null : DateOnly.ParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool EmpiezaCon(byte[] contenido, string firma) =>
        contenido.Length >= firma.Length && Encoding.ASCII.GetString(contenido, 0, firma.Length) == firma;

    private static Result<FacturaLeida> Falla(Error error) => Result.Failure<FacturaLeida>(error);
}

/// <summary>Lo que el lector no pudo leer. Los códigos son los de siempre (nacieron con Compras) y los conocen sus pantallas. (nuevo)</summary>
public static class ErroresDeLaFacturaLeida
{
    public static Error FileUnreadable(string motivo) => new ErrorConDatos("Inventory.SupplierInvoice.FileUnreadable",
        "No se pudo leer el archivo: suba el XML de la factura electrónica (UBL 2.1), su AttachedDocument o el ZIP que lo trae.",
        new { reason = motivo });

    public static Error NotAnInvoice(string documento) => new ErrorConDatos("Inventory.SupplierInvoice.NotAnInvoice",
        $"El archivo es un {documento}, no una factura: registre las notas en Notas de proveedor.",
        new { document = documento });

    /// <summary>Se subió una factura donde se esperaba la nota crédito del proveedor (feature 039). (nuevo)</summary>
    public static Error NotACreditNote() => new ErrorConDatos("Inventory.SupplierNote.NotACreditNote",
        "El archivo es una factura: aquí se sube el XML de la nota crédito del proveedor.", new { document = "factura" });
}
