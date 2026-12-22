using System.Globalization;
using System.Net;
using System.Text;
using IngenIA365ERP.Shared.Configuration;

namespace IngenIA365ERP.Shared.Services.Ventas;

/// <summary>
/// La tirilla de una venta en HTML (feature 012, I3, T639; contracts/api.md §20.2 <c>TicketDto</c>): el mismo cuerpo lo pinta
/// <c>TirillaDeVenta</c> en pantalla y lo imprime <see cref="IImpresionDeDocumentos"/> como documento completo en un iframe, a 58 u 80 mm.
/// Todo texto se codifica. Sin colores: sale en la impresora térmica en negro. De la tarjeta sólo aparecen los últimos cuatro dígitos,
/// que es lo único que existe. (nuevo)
/// </summary>
public static class HtmlDeTirilla
{
    private static readonly CultureInfo Co = CulturaDelProducto.Cultura;

    /// <summary>El ancho de impresión en milímetros: el del formato de la tirilla (58 u 80); la carta usa 190.</summary>
    public static int AnchoEnMilimetros(int formato) => formato is 58 or 80 ? formato : 190;

    /// <summary>El documento completo para imprimir.</summary>
    public static string Documento(TirillaDto t)
    {
        var ancho = AnchoEnMilimetros(t.Format);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>")
          .Append(E($"{t.Document.ClassLabel} {t.Document.Prefix}{t.Document.Number}"))
          .Append("</title><style>")
          .Append("@page{size:").Append(ancho).Append("mm auto;margin:2mm}")
          .Append("body{margin:0;font-family:monospace;font-size:").Append(ancho <= 58 ? "10" : "11").Append("px;width:").Append(ancho - 4).Append("mm}")
          .Append(".centro{text-align:center}.derecha{text-align:right}.fuerte{font-weight:bold}")
          .Append("table{width:100%;border-collapse:collapse}td{vertical-align:top;padding:0}hr{border:0;border-top:1px dashed}")
          .Append("</style></head><body>")
          .Append(Cuerpo(t))
          .Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// El cuerpo (sin <c>html</c> ni estilos): lo que se pinta en pantalla. 2026-12-03 (pedido del dueño, con las tirillas de otros comercios como
    /// referencia): logotipo opcional, membrete completo (condición tributaria, dirección, municipio, teléfono y correo), forma de pago, código de
    /// cada producto, detalle de valores (gravado, excluido, descuentos, impuestos), información tributaria por tarifa, cambio, total de ítems,
    /// el QR y el fabricante del software.
    /// </summary>
    public static string Cuerpo(TirillaDto t)
    {
        var sb = new StringBuilder();
        var h = t.Header;
        sb.Append("<div class=\"centro\">");
        if (!string.IsNullOrWhiteSpace(h.LogoDataUri) && h.LogoDataUri.StartsWith("data:image/", StringComparison.Ordinal))
            sb.Append("<div><img src=\"").Append(E(h.LogoDataUri)).Append("\" alt=\"\" style=\"max-width:60%;max-height:22mm\"></div>");
        sb.Append("<div class=\"fuerte\">").Append(E(h.CompanyName)).Append("</div>")
          .Append("<div>NIT ").Append(E(h.Nit)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.RegimeText)) sb.Append("<div>").Append(E(h.RegimeText)).Append("</div>");
        foreach (var condicion in h.TaxConditions ?? []) sb.Append("<div>").Append(E(condicion)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.Address)) sb.Append("<div>").Append(E(h.Address)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.City)) sb.Append("<div>").Append(E(h.City)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.Phone)) sb.Append("<div>Tel. ").Append(E(h.Phone)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.Email)) sb.Append("<div>").Append(E(h.Email)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.BranchName)) sb.Append("<div>").Append(E(h.BranchName)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(h.ResolutionText)) sb.Append("<div>").Append(E(h.ResolutionText)).Append("</div>");
        if (t.Copy) sb.Append("<div class=\"fuerte\">COPIA</div>");
        sb.Append("</div><hr>");

        var d = t.Document;
        sb.Append("<div class=\"fuerte\">").Append(E(d.ClassLabel)).Append(' ').Append(E(d.Prefix)).Append(d.Number?.ToString(CultureInfo.InvariantCulture)).Append("</div>");
        if (d.IssuedAt is { } fecha) sb.Append("<div>Fecha ").Append(E(fecha.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Co))).Append("</div>");
        if (!string.IsNullOrWhiteSpace(d.CashRegisterCode)) sb.Append("<div>Caja ").Append(E(d.CashRegisterCode)).Append(" · ").Append(E(d.CashierName)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(d.SalespersonName)) sb.Append("<div>Vendedor ").Append(E(d.SalespersonName)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(d.PaymentForm))
        {
            sb.Append("<div>Forma de pago: ").Append(E(d.PaymentForm));
            if (d.DueDate is { } vence) sb.Append(" · vence ").Append(E(vence.ToString("dd/MM/yyyy", Co)));
            sb.Append("</div>");
        }
        var p = t.Party;
        sb.Append("<div>Cliente: ").Append(E(p.Name)).Append("</div><div>").Append(E(TipoDeIdentificacion(p.IdType))).Append(' ').Append(E(p.IdNumber)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(p.Phone)) sb.Append("<div>Tel. ").Append(E(p.Phone)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(p.Address)) sb.Append("<div>").Append(E(p.Address)).Append("</div>");
        sb.Append("<hr>");

        sb.Append("<table><tr class=\"fuerte\"><td>Descripción<br>Cant. UM x P.Unit.</td><td class=\"derecha\">Total</td></tr>");
        foreach (var l in t.Lines)
        {
            var codigo = string.IsNullOrWhiteSpace(l.Code) ? string.Empty : $"{l.Code} ";
            sb.Append("<tr><td colspan=\"2\">").Append(E(codigo + l.Description)).Append(' ').Append(E(l.TaxMark)).Append("</td></tr>")
              .Append("<tr><td>").Append(N(l.Quantity, 2)).Append(' ').Append(E(l.UnitCode)).Append(" x ").Append(N(l.UnitPrice)).Append("</td>")
              .Append("<td class=\"derecha\">").Append(N(l.Total)).Append("</td></tr>");
            if (l.Discount > 0m) sb.Append("<tr><td>Descuento</td><td class=\"derecha\">-").Append(N(l.Discount)).Append("</td></tr>");
        }
        sb.Append("</table><hr><table>");
        Fila(sb, "TOTAL", t.Totals.Total, fuerte: true);
        if (t.Totals.AmountDue != t.Totals.Total) Fila(sb, "A pagar", t.Totals.AmountDue, fuerte: true);
        sb.Append("</table>");

        // Detalle de valores, como lo leen los clientes: lo gravado, lo excluido, los descuentos y los impuestos.
        sb.Append("<div class=\"centro fuerte\">Detalle de valores</div><table>");
        if (t.Totals.Taxable is { } gravado) Fila(sb, "Venta gravada", gravado);
        if (t.Totals.NonTaxable is { } excluido) Fila(sb, "Venta excluida", excluido);
        if (t.Totals.Taxable is null) Fila(sb, "Subtotal", t.Totals.Subtotal);
        Fila(sb, "Descuentos", t.Totals.DiscountTotal);
        Fila(sb, "Impuestos", t.Totals.TaxTotal);
        foreach (var r in t.Withholdings) Fila(sb, r.Label, -r.Amount);
        sb.Append("</table>");
        if (t.Taxes.Count > 0)
        {
            sb.Append("<div class=\"centro fuerte\">Información tributaria</div><table><tr class=\"fuerte\"><td>Tarifa</td><td class=\"derecha\">Base</td><td class=\"derecha\">Impuesto</td></tr>");
            foreach (var i in t.Taxes)
                sb.Append("<tr><td>").Append(E(i.RatePercent is { } tarifa ? $"{i.Label} ({N(tarifa, 2)} %)" : i.Label)).Append("</td><td class=\"derecha\">")
                  .Append(N(i.Base)).Append("</td><td class=\"derecha\">").Append(N(i.Amount)).Append("</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<hr><div class=\"centro fuerte\">Medios de pago</div><table>");
        foreach (var pago in t.Payments)
        {
            var detalle = pago.Last4 is { Length: 4 } ? $"{pago.MeansName} ****{pago.Last4}" : pago.MeansName;
            if (!string.IsNullOrWhiteSpace(pago.Reference)) detalle += $" ref. {pago.Reference}";
            Fila(sb, detalle, pago.Amount);
        }
        if (t.Change > 0m) Fila(sb, "Cambio", t.Change, fuerte: true);
        sb.Append("</table><div>Total ítems: ").Append(t.Lines.Count.ToString(CultureInfo.InvariantCulture)).Append("</div>");
        if (t.Notes is { Count: > 0 } notas)
        {
            sb.Append("<hr>");
            foreach (var n in notas) sb.Append("<div>").Append(E(n)).Append("</div>");
        }

        if (t.Electronic is { } el)
        {
            sb.Append("<hr>");
            if (!string.IsNullOrWhiteSpace(el.UniqueCode))
                sb.Append("<div>").Append(E(el.UniqueCodeKind)).Append(":</div><div style=\"word-break:break-all\">").Append(E(el.UniqueCode)).Append("</div>");
            if (el.ValidatedAt is { } validado)
                sb.Append("<div>Validado DIAN ").Append(E(validado.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Co))).Append("</div>");
            if (!string.IsNullOrWhiteSpace(el.QrImage) && el.QrImage.StartsWith("data:image/", StringComparison.Ordinal))
                sb.Append("<div class=\"centro\"><img src=\"").Append(E(el.QrImage)).Append("\" alt=\"Código QR\" style=\"width:30mm;height:30mm\"></div>");
            if (!string.IsNullOrWhiteSpace(el.Legend)) sb.Append("<div class=\"fuerte centro\">").Append(E(el.Legend)).Append("</div>");
        }
        if (!string.IsNullOrWhiteSpace(h.SoftwareFooter) || t.Footer.Count > 0)
        {
            sb.Append("<hr><div class=\"centro\">");
            if (!string.IsNullOrWhiteSpace(h.SoftwareFooter)) sb.Append("<div>").Append(E(h.SoftwareFooter)).Append("</div>");
            foreach (var f in t.Footer) sb.Append("<div>").Append(E(f)).Append("</div>");
            sb.Append("</div>");
        }
        return sb.ToString();
    }

    /// <summary>La sigla del tipo de identificación DIAN (13 → CC); un código que no conoce lo deja como viene.</summary>
    public static string TipoDeIdentificacion(string? codigo) => codigo switch
    {
        "11" => "RC",
        "12" => "TI",
        "13" => "CC",
        "21" => "TE",
        "22" => "CE",
        "31" => "NIT",
        "41" => "PA",
        "42" => "DIE",
        "47" => "PEP",
        "48" => "PPT",
        "50" => "NIT ext.",
        "91" => "NUIP",
        _ => codigo ?? string.Empty,
    };

    private static void Fila(StringBuilder sb, string etiqueta, decimal valor, bool fuerte = false) =>
        sb.Append(fuerte ? "<tr class=\"fuerte\">" : "<tr>").Append("<td>").Append(E(etiqueta)).Append("</td><td class=\"derecha\">").Append(N(valor)).Append("</td></tr>");

    private static string N(decimal v, int decimales = 0) => v.ToString(decimales == 0 ? "N0" : "0.##", Co);

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
}
