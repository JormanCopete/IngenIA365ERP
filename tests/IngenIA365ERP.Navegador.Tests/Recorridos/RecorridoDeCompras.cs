using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Lo común de los recorridos de las ventanas de Compras que el de la etapa 1 no abre: un XML de proveedor armado aquí, que el servidor lee de
/// verdad, y lo que la pantalla manda en cada escritura. Nada se simula: todo queda guardado en la cooperativa de la prueba.
/// </summary>
public abstract class RecorridoDeCompras(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : Recorrido(producto, salida, nombre)
{
    protected const string ApiDeCompras = "/api/inventory/purchases";

    /// <summary>Lo que la pantalla mandó guardar, en orden (sin la lectura del XML ni el cálculo en vivo, que no guardan nada).</summary>
    protected readonly List<(string Metodo, string Ruta, JsonNode? Cuerpo, string? Clave)> Enviados = [];

    protected sealed record LineaXml(string Codigo, string Descripcion, decimal Cantidad, decimal Precio, string? CodigoDeBarras = null, string Unidad = "94");

    protected ILocator Contenido => Pagina.Locator(".erp-content");
    protected ILocator Lineas => Contenido.Locator(".lineas-comerciales table.data-grid tbody tr");

    protected void AnotarLoQueSeManda() => Pagina.Request += (_, r) =>
    {
        var ruta = new Uri(r.Url).AbsolutePath;
        if (r.Method is "GET" or "OPTIONS" || !ruta.StartsWith(ApiDeCompras, StringComparison.Ordinal) || Regex.IsMatch(ruta, "/(prefill|calculate)$")) return;
        Enviados.Add((r.Method, ruta, r.PostData is { Length: > 0 } c ? JsonNode.Parse(c) : null, r.Headers.GetValueOrDefault("idempotency-key")));
    };

    protected (string Metodo, string Ruta, JsonNode? Cuerpo, string? Clave) Ultimo(string finDeLaRuta) =>
        Enviados.Last(e => e.Ruta.EndsWith(finDeLaRuta, StringComparison.Ordinal));

    /// <summary>Una factura de proveedor en UBL 2.1, ficticia, con IVA del 19 % en cada línea.</summary>
    protected static FilePayload Xml(string nit, string prefijo, string numero, decimal descuentoDeLaFactura, params LineaXml[] lineas)
    {
        static string V(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        static string Iva(decimal b) => $"""<cac:TaxTotal><cbc:TaxAmount currencyID="COP">{V(b * 0.19m)}</cbc:TaxAmount><cac:TaxSubtotal><cbc:TaxableAmount currencyID="COP">{V(b)}</cbc:TaxableAmount><cbc:TaxAmount currencyID="COP">{V(b * 0.19m)}</cbc:TaxAmount><cac:TaxCategory><cbc:Percent>19.00</cbc:Percent><cac:TaxScheme><cbc:ID>01</cbc:ID><cbc:Name>IVA</cbc:Name></cac:TaxScheme></cac:TaxCategory></cac:TaxSubtotal></cac:TaxTotal>""";
        var hoy = InventarioE2E.HoyEnColombia;
        var subtotal = lineas.Sum(l => l.Cantidad * l.Precio);
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2" xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2" xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2" xmlns:ext="urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2" xmlns:sts="dian:gov:co:facturaelectronica:Structures-2-1">""");
        xml.Append($"""<ext:UBLExtensions><ext:UBLExtension><ext:ExtensionContent><sts:DianExtensions><sts:InvoiceControl><sts:AuthorizedInvoices><sts:Prefix>{prefijo}</sts:Prefix></sts:AuthorizedInvoices></sts:InvoiceControl></sts:DianExtensions></ext:ExtensionContent></ext:UBLExtension></ext:UBLExtensions>""");
        xml.Append($"""<cbc:UBLVersionID>UBL 2.1</cbc:UBLVersionID><cbc:ID>{prefijo}{numero}</cbc:ID><cbc:UUID schemeName="CUFE-SHA384">{Cufe(numero)}</cbc:UUID><cbc:IssueDate>{hoy:yyyy-MM-dd}</cbc:IssueDate><cbc:DueDate>{hoy.AddDays(30):yyyy-MM-dd}</cbc:DueDate><cbc:InvoiceTypeCode>01</cbc:InvoiceTypeCode>""");
        xml.Append($"""<cac:AccountingSupplierParty><cac:Party><cac:PartyTaxScheme><cbc:RegistrationName>PROVEEDOR DEL XML</cbc:RegistrationName><cbc:CompanyID schemeID="7" schemeName="31">{nit}</cbc:CompanyID></cac:PartyTaxScheme></cac:Party></cac:AccountingSupplierParty>""");
        xml.Append($"""<cac:PaymentMeans><cbc:ID>2</cbc:ID><cbc:PaymentMeansCode>ZZZ</cbc:PaymentMeansCode><cbc:PaymentDueDate>{hoy.AddDays(30):yyyy-MM-dd}</cbc:PaymentDueDate></cac:PaymentMeans>""");
        if (descuentoDeLaFactura > 0m)
            xml.Append($"""<cac:AllowanceCharge><cbc:ID>1</cbc:ID><cbc:ChargeIndicator>false</cbc:ChargeIndicator><cbc:Amount currencyID="COP">{V(descuentoDeLaFactura)}</cbc:Amount><cbc:BaseAmount currencyID="COP">{V(subtotal)}</cbc:BaseAmount></cac:AllowanceCharge>""");
        xml.Append($"""<cac:LegalMonetaryTotal><cbc:LineExtensionAmount currencyID="COP">{V(subtotal)}</cbc:LineExtensionAmount><cbc:TaxExclusiveAmount currencyID="COP">{V(subtotal)}</cbc:TaxExclusiveAmount><cbc:TaxInclusiveAmount currencyID="COP">{V(subtotal * 1.19m)}</cbc:TaxInclusiveAmount><cbc:AllowanceTotalAmount currencyID="COP">{V(descuentoDeLaFactura)}</cbc:AllowanceTotalAmount><cbc:PayableAmount currencyID="COP">{V(subtotal * 1.19m - descuentoDeLaFactura)}</cbc:PayableAmount></cac:LegalMonetaryTotal>""");
        foreach (var (l, i) in lineas.Select((l, i) => (l, i)))
        {
            var valor = l.Cantidad * l.Precio;
            var barras = l.CodigoDeBarras is { } c ? $"""<cac:StandardItemIdentification><cbc:ID schemeID="010">{c}</cbc:ID></cac:StandardItemIdentification>""" : "";
            xml.Append($"""<cac:InvoiceLine><cbc:ID>{i + 1}</cbc:ID><cbc:InvoicedQuantity unitCode="{l.Unidad}">{V(l.Cantidad)}</cbc:InvoicedQuantity><cbc:LineExtensionAmount currencyID="COP">{V(valor)}</cbc:LineExtensionAmount>{Iva(valor)}<cac:Item><cbc:Description>{l.Descripcion}</cbc:Description><cac:SellersItemIdentification><cbc:ID>{l.Codigo}</cbc:ID></cac:SellersItemIdentification>{barras}</cac:Item><cac:Price><cbc:PriceAmount currencyID="COP">{V(l.Precio)}</cbc:PriceAmount></cac:Price></cac:InvoiceLine>""");
        }
        return new FilePayload { Name = $"{prefijo}{numero}.xml", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes(xml.Append("</Invoice>").ToString()) };
    }

    protected static string Cufe(string numero) => numero.PadLeft(96, 'a');

    protected async Task LeerXmlAsync(FilePayload xml)
    {
        await ListaAsync();
        await Contenido.Locator("input[type=file]").SetInputFilesAsync(xml);
    }

    protected ILocator Campo(ILocator zona, string etiqueta) =>
        zona.Locator("label", new() { HasText = etiqueta }).Locator("input:not([type=checkbox]), select, textarea").First;

    protected static Task BotonAsync(ILocator zona, string texto) => zona.GetByRole(AriaRole.Button, new() { Name = texto, Exact = true }).First.ClickAsync();

    /// <summary>Una recepción confirmada del proveedor, por la API: la mercancía que el almacén ya recibió. Devuelve su número.</summary>
    protected async Task<string> RecepcionAsync(PilotoComercial coop, string producto, decimal cantidad, decimal precio)
    {
        using var http = Producto.Api.CreateClient();
        var inv = coop.Ventas.Inv;
        var borrador = await InventarioE2E.BorradorAsync(http, inv.Admin, $"{ApiDeCompras}/receipts", new
        {
            documentTypePublicId = inv.Tipos["REC"], warehousePublicId = inv.Bodega("PRIN"), supplierPersonPublicId = coop.Proveedor,
            lines = new[] { new { productPublicId = inv.P(producto).Id, unitPublicId = inv.P(producto).Unidad, quantity = cantidad, unitPrice = precio } },
        });
        var id = borrador.GetProperty("publicId").GetGuid();
        await InventarioE2E.ConfirmarAsync(http, inv.Admin, $"{ApiDeCompras}/receipts", id);
        return (await InventarioE2E.GetAsync(http, inv.Admin, $"{ApiDeCompras}/receipts/{id}")).GetProperty("document").GetProperty("displayNumber").GetString()!;
    }
}
