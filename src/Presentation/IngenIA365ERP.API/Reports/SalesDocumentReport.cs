using System.Globalization;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Treasury.Checkbooks;
using IngenIA365ERP.Domain.Common.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// El comprobante no electrónico en carta (feature 012, I3, T626; contracts/api.md §20.3, §27): el mismo <see cref="TicketDto"/> de la
/// tirilla —el comprador de la <b>copia fiscal vigente</b>, los impuestos guardados al confirmar y los pagos con sólo los últimos
/// cuatro de una tarjeta—, pintado en carta con QuestPDF. Lleva las marcas del pie («COPIA», «SIN VALIDEZ FISCAL») como sello visible.
/// La representación gráfica de los documentos electrónicos es de I4 (<c>RepresentacionGraficaReport</c>). (nuevo)
/// </summary>
public static class SalesDocumentReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public static byte[] Generate(TicketDto t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var numero = t.Document.Number is { } n ? $"{t.Document.Prefix}{n.ToString(CultureInfo.InvariantCulture)}" : "sin número";
        var documento = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(8.5f));

                page.Header().Column(col =>
                {
                    var h = t.Header;
                    var logo = Imagen(h.LogoDataUri);
                    col.Item().Row(row =>
                    {
                        if (logo is not null) row.ConstantItem(90).Height(60).AlignMiddle().Image(logo).FitArea();
                        row.RelativeItem().PaddingLeft(logo is null ? 0 : 8).Column(c =>
                        {
                            c.Item().Text(h.CompanyName).Bold().FontSize(12);
                            if (!string.IsNullOrWhiteSpace(h.Nit)) c.Item().Text($"NIT {h.Nit}").SemiBold();
                            if (!string.IsNullOrWhiteSpace(h.RegimeText)) c.Item().Text(h.RegimeText).FontSize(8);
                            foreach (var condicion in h.TaxConditions ?? []) c.Item().Text(condicion).FontSize(8);
                            if (!string.IsNullOrWhiteSpace(h.Address)) c.Item().Text(h.Address);
                            if (!string.IsNullOrWhiteSpace(h.City)) c.Item().Text(h.City);
                            if (!string.IsNullOrWhiteSpace(h.Phone)) c.Item().Text($"Tel. {h.Phone}");
                            if (!string.IsNullOrWhiteSpace(h.Email)) c.Item().Text($"Correo: {h.Email}");
                            if (!string.IsNullOrWhiteSpace(h.BranchName)) c.Item().Text(h.BranchName);
                        });
                        row.ConstantItem(200).Border(1).Padding(6).Column(c =>
                        {
                            c.Item().AlignCenter().Text(t.Document.ClassLabel.ToUpper(Co)).SemiBold().FontSize(10.5f);
                            c.Item().AlignCenter().Text(numero).Bold().FontSize(14);
                        });
                    });
                    if (!string.IsNullOrWhiteSpace(h.ResolutionText)) col.Item().PaddingTop(2).Text(h.ResolutionText).FontSize(7);
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Border(0.5f).Padding(4).Column(c =>
                        {
                            Dato(c, "Cliente", t.Party.Name);
                            Dato(c, Sigla(t.Party.IdType), t.Party.IdNumber);
                            if (!string.IsNullOrWhiteSpace(t.Party.Address)) Dato(c, "Dirección", t.Party.Address);
                            if (!string.IsNullOrWhiteSpace(t.Party.Phone)) Dato(c, "Teléfono", t.Party.Phone);
                            if (!string.IsNullOrWhiteSpace(t.Party.Email)) Dato(c, "Correo", t.Party.Email);
                            if (!string.IsNullOrWhiteSpace(t.Document.SalespersonName)) Dato(c, "Vendedor", t.Document.SalespersonName);
                        });
                        row.ConstantItem(200).PaddingLeft(6).Border(0.5f).Padding(4).Column(c =>
                        {
                            if (t.Document.IssuedAt is { } fecha) Dato(c, "Fecha", fecha.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Co));
                            if (!string.IsNullOrWhiteSpace(t.Document.PaymentForm)) Dato(c, "Forma de pago", t.Document.PaymentForm);
                            if (t.Document.DueDate is { } vence) Dato(c, "Vencimiento", vence.ToString("yyyy-MM-dd", Co));
                            if (t.Payments.Count > 0) Dato(c, "Medio de pago", string.Join(", ", t.Payments.Select(p => p.MeansName).Distinct()));
                            if (!string.IsNullOrWhiteSpace(t.Document.CashRegisterCode)) Dato(c, "Caja", t.Document.CashRegisterCode);
                            if (!string.IsNullOrWhiteSpace(t.Document.CashierName)) Dato(c, "Cajero", t.Document.CashierName);
                        });
                    });
                    foreach (var nota in t.Notes ?? []) col.Item().Text(nota);
                    col.Item().PaddingTop(4);
                });

                page.Content().Column(col =>
                {
                    foreach (var marca in t.Footer) col.Item().AlignCenter().Text(marca).Bold().FontSize(14);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(60);
                            c.RelativeColumn(3);
                            c.ConstantColumn(55);
                            c.ConstantColumn(35);
                            c.ConstantColumn(70);
                            c.ConstantColumn(60);
                            c.ConstantColumn(75);
                            c.ConstantColumn(40);
                        });
                        table.Header(h =>
                        {
                            foreach (var (titulo, derecha) in new[] { ("Código", false), ("Descripción", false), ("Cantidad", true), ("Unidad", false), ("Precio", true), ("Descuento", true), ("Total", true), ("Imp.", false) })
                            {
                                var celda = h.Cell().BorderBottom(1).Padding(2);
                                if (derecha) celda.AlignRight().Text(titulo).Bold(); else celda.Text(titulo).Bold();
                            }
                        });
                        foreach (var l in t.Lines)
                        {
                            table.Cell().Padding(2).Text(l.Code);
                            table.Cell().Padding(2).Text(l.Description);
                            table.Cell().Padding(2).AlignRight().Text(l.Quantity.ToString("0.####", Co));
                            table.Cell().Padding(2).Text(l.UnitCode);
                            table.Cell().Padding(2).AlignRight().Text(Pesos(l.UnitPrice));
                            table.Cell().Padding(2).AlignRight().Text(l.Discount == 0m ? string.Empty : Pesos(l.Discount));
                            table.Cell().Padding(2).AlignRight().Text(Pesos(l.Total));
                            table.Cell().Padding(2).Text(l.TaxMark);
                        }
                    });

                    col.Item().PaddingTop(8).Row(row =>
                    {
                        row.RelativeItem().PaddingRight(10).Column(c =>
                        {
                            c.Item().Text(x => { x.Span("SON: ").Bold(); x.Span(ValorEnLetras.Pesos(t.Totals.AmountDue).ToUpper(Co)); });
                            c.Item().PaddingTop(2).Text($"TOTAL ÍTEMS: {t.Lines.Count}").SemiBold();
                            if (t.Taxes.Count > 0)
                            {
                                c.Item().PaddingTop(4).Text("Información tributaria").Bold();
                                foreach (var i in t.Taxes)
                                    c.Item().Text($"{i.Label}{(i.RatePercent is { } tarifa ? $" ({tarifa.ToString("0.##", Co)} %)" : string.Empty)}: base {Pesos(i.Base)} · valor {Pesos(i.Amount)}");
                            }
                            if (t.Withholdings.Count > 0)
                            {
                                c.Item().PaddingTop(4).Text("Retenciones").Bold();
                                foreach (var r in t.Withholdings) c.Item().Text($"{r.Label}: {Pesos(r.Amount)}");
                            }
                            if (t.Payments.Count > 0)
                            {
                                c.Item().PaddingTop(4).Text("Medios de pago").Bold();
                                foreach (var p in t.Payments)
                                {
                                    var detalle = p.Last4 is { Length: > 0 } ultimos ? $" · **** {ultimos}" : p.Reference is { Length: > 0 } referencia ? $" · {referencia}" : string.Empty;
                                    c.Item().Text($"{p.MeansName}{detalle}: {Pesos(p.Amount)}");
                                }
                                if (t.Change > 0m) c.Item().Text($"Cambio: {Pesos(t.Change)}");
                            }
                        });
                        row.ConstantItem(200).Border(0.5f).Padding(4).Column(c =>
                        {
                            Total(c, "Subtotal", t.Totals.Subtotal);
                            Total(c, "Descuentos", t.Totals.DiscountTotal);
                            if (t.Totals.Taxable is { } gravado) Total(c, "Venta gravada", gravado);
                            if (t.Totals.NonTaxable is { } excluido) Total(c, "Venta excluida", excluido);
                            Total(c, "Impuestos", t.Totals.TaxTotal);
                            Total(c, "TOTAL", t.Totals.Total, negrita: true);
                            if (t.Totals.AmountDue != t.Totals.Total) Total(c, "A pagar", t.Totals.AmountDue, negrita: true);
                        });
                    });

                    if (t.Electronic is { } e)
                    {
                        var qr = Imagen(e.QrImage);
                        col.Item().PaddingTop(10).Row(row =>
                        {
                            if (qr is not null) row.ConstantItem(96).Image(qr);
                            row.RelativeItem().PaddingLeft(qr is null ? 0 : 8).Column(c =>
                            {
                                if (!string.IsNullOrWhiteSpace(e.UniqueCode))
                                {
                                    c.Item().Text(e.UniqueCodeKind).Bold();
                                    c.Item().Text(e.UniqueCode).FontSize(7);
                                }
                                if (e.ValidatedAt is { } validado) c.Item().Text($"Validación DIAN: {validado.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", Co)}").FontSize(7);
                                if (!string.IsNullOrWhiteSpace(e.Legend)) c.Item().Text(e.Legend).Bold();
                            });
                        });
                    }
                });

                page.Footer().Column(pie =>
                {
                    if (!string.IsNullOrWhiteSpace(t.Header.SoftwareFooter)) pie.Item().AlignCenter().Text(t.Header.SoftwareFooter).FontSize(7);
                    pie.Item().AlignCenter().Text(x =>
                    {
                        x.Span($"{t.Document.ClassLabel} {numero} · página ").FontSize(7);
                        x.CurrentPageNumber().FontSize(7);
                        x.Span(" de ").FontSize(7);
                        x.TotalPages().FontSize(7);
                    });
                });
            });
        });
        return documento.GeneratePdf();
    }

    private static void Dato(ColumnDescriptor c, string rotulo, string? valor) =>
        c.Item().Text(x => { x.Span($"{rotulo}: ").SemiBold(); x.Span(valor ?? string.Empty); });

    private static string Sigla(string? codigo) => RepresentacionGraficaReport.SiglaDeIdentificacion(codigo);

    /// <summary>Los bytes de una imagen <c>data:image/…;base64,…</c>; nulo si no lo es o no se puede leer.</summary>
    private static byte[]? Imagen(string? dataUri)
    {
        if (string.IsNullOrWhiteSpace(dataUri) || !dataUri.StartsWith("data:image/", StringComparison.Ordinal)) return null;
        var coma = dataUri.IndexOf(',', StringComparison.Ordinal);
        if (coma < 0) return null;
        try { return Convert.FromBase64String(dataUri[(coma + 1)..]); }
        catch (FormatException) { return null; }
    }


    private static void Total(ColumnDescriptor c, string rotulo, decimal valor, bool negrita = false) =>
        c.Item().Row(r =>
        {
            var izquierda = r.RelativeItem().Text(rotulo);
            var derecha = r.ConstantItem(100).AlignRight().Text(Pesos(valor));
            if (negrita)
            {
                izquierda.Bold();
                derecha.Bold();
            }
        });

    private static string Pesos(decimal v) => v.ToString("N2", Co);
}

/// <summary><see cref="IRepresentacionDeVentaEnPdf"/> con QuestPDF: la carta y el correo de la entrega y la reimpresión (T607). (nuevo)</summary>
public sealed class SalesDocumentPdfRenderer : IRepresentacionDeVentaEnPdf
{
    public Task<byte[]> GenerarAsync(TicketDto modelo, CancellationToken ct) => Task.FromResult(SalesDocumentReport.Generate(modelo));
}
