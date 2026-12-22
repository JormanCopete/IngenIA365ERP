using System.Globalization;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.Inventory;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// La orden de compra en PDF (feature 012, I5, T790; FR-048; contracts/api.md §14.9, §17.1) y, desde el 2026-11-30, cualquier documento de
/// compra (recepción, factura del proveedor, soporte, notas, devoluciones) con su título, el número del proveedor, las retenciones y el neto
/// a pagar; sin precios (una recepción sin orden), sólo las cantidades. En el molde de
/// <see cref="VoucherPrintReport"/>: encabezado de la cooperativa, el proveedor de su copia fiscal, la bodega de entrega, la entrega
/// esperada, las condiciones, las líneas con precio pactado y descuento, los impuestos estimados a la fecha de la orden y los totales.
/// Un borrador o una orden en aprobación llevan la marca «BORRADOR» o «EN APROBACIÓN» y no tienen número; una anulada, «ANULADA». La sirve
/// <c>GET /purchases/orders/{id}/pdf</c> y la adjunta el envío al proveedor (<see cref="SendPurchaseOrderCommand"/>). (nuevo)
/// </summary>
public static class PurchaseOrderReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public static byte[] Generate(OrdenDeCompraImprimible o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var esOrden = o.Class == DocumentClass.PurchaseOrder;
        var conPrecios = o.Lineas.Any(l => l.UnitPrice != 0m || l.NetAmount != 0m);
        var marca = o.Status switch
        {
            DocumentStatus.Draft => "BORRADOR — sin número",
            DocumentStatus.PendingApproval => "EN APROBACIÓN — sin número",
            DocumentStatus.Voided => $"ANULADA — {o.DisplayNumber}",
            DocumentStatus.Discarded => "DESCARTADA",
            _ => $"Número {o.DisplayNumber}",
        };

        var documento = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(o.Cooperativa.Name).Bold().FontSize(13);
                            if (!string.IsNullOrWhiteSpace(o.Cooperativa.TaxId)) c.Item().Text($"NIT {o.Cooperativa.TaxId}");
                            if (!string.IsNullOrWhiteSpace(o.Cooperativa.Address)) c.Item().Text(o.Cooperativa.Address);
                            var contacto = string.Join(" · ", new[] { o.Cooperativa.City, o.Cooperativa.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
                            if (contacto.Length > 0) c.Item().Text(contacto).FontSize(8);
                        });
                        row.ConstantItem(220).AlignRight().Column(c =>
                        {
                            c.Item().Text(o.Titulo).Bold().FontSize(13);
                            c.Item().Text(o.DocumentTypeName).FontSize(8);
                            c.Item().Text(marca).Bold().FontSize(11);
                            c.Item().Text($"Fecha {o.OperationDate.ToString("dd/MM/yyyy", Co)}");
                            if (esOrden && o.ExpectedDate is { } entrega) c.Item().Text($"Entrega esperada {entrega.ToString("dd/MM/yyyy", Co)}").SemiBold();
                            if (!string.IsNullOrWhiteSpace(o.SupplierDocument)) c.Item().Text($"Documento del proveedor {o.SupplierDocument}").SemiBold();
                            if (!esOrden && !string.IsNullOrWhiteSpace(o.FormaDePago)) c.Item().Text($"Forma de pago {o.FormaDePago}");
                            if (!esOrden && o.DueDate is { } vence) c.Item().Text($"Vence {vence.ToString("dd/MM/yyyy", Co)}");
                        });
                    });
                    col.Item().PaddingTop(4).PaddingBottom(4).LineHorizontal(1);
                });

                page.Content().PaddingVertical(4).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Proveedor").Bold();
                            c.Item().Text(o.Proveedor.Name);
                            if (!string.IsNullOrWhiteSpace(o.Proveedor.TaxId))
                                c.Item().Text($"NIT {o.Proveedor.TaxId}{(string.IsNullOrWhiteSpace(o.Proveedor.CheckDigit) ? string.Empty : $"-{o.Proveedor.CheckDigit}")}");
                            if (!string.IsNullOrWhiteSpace(o.Proveedor.Address)) c.Item().Text(o.Proveedor.Address);
                            var contacto = string.Join(" · ", new[] { o.Proveedor.Email, o.Proveedor.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
                            if (contacto.Length > 0) c.Item().Text(contacto).FontSize(8);
                        });
                        row.ConstantItem(20);
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(esOrden ? "Entregar en" : "Bodega").Bold();
                            if (o.Bodega is { } b)
                            {
                                c.Item().Text($"{b.Name} ({b.Code})");
                                if (!string.IsNullOrWhiteSpace(b.Address)) c.Item().Text(b.Address);
                            }
                            if (!string.IsNullOrWhiteSpace(o.PaymentTerms))
                            {
                                c.Item().PaddingTop(4).Text(esOrden ? "Condiciones" : "Notas").Bold();
                                c.Item().Text(o.PaymentTerms);
                            }
                        });
                    });

                    if (o.Vinculados.Count > 0)
                        col.Item().PaddingTop(4).Text(t =>
                        {
                            t.Span("Documentos relacionados: ").Bold();
                            t.Span(string.Join(" · ", o.Vinculados));
                        });

                    if (!conPrecios) col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(20);
                            cols.ConstantColumn(70);
                            cols.RelativeColumn(4);
                            cols.ConstantColumn(50);
                            cols.ConstantColumn(70);
                        });
                        table.Header(h =>
                        {
                            foreach (var (titulo, derecha) in new[] { ("#", false), ("Código", false), ("Producto", false), ("Unidad", false), ("Cantidad", true) })
                            {
                                var celda = h.Cell().BorderBottom(1).Padding(2);
                                if (derecha) celda.AlignRight().Text(titulo).Bold(); else celda.Text(titulo).Bold();
                            }
                        });
                        foreach (var l in o.Lineas)
                        {
                            table.Cell().Padding(2).Text(l.LineNumber.ToString(Co));
                            table.Cell().Padding(2).Text(l.ProductCode);
                            table.Cell().Padding(2).Text(l.ProductName);
                            table.Cell().Padding(2).Text(l.UnitCode);
                            table.Cell().Padding(2).AlignRight().Text(l.Quantity.ToString("0.####", Co));
                        }
                    });

                    // 2026-12-09: el porcentaje de descuento y el IVA de cada línea (pedido del dueño), en letra 8 para que quepa el nombre.
                    var conIva = o.Lineas.Any(l => l.Iva is not null);
                    if (conPrecios) col.Item().PaddingTop(8).DefaultTextStyle(x => x.FontSize(8)).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(18);   // #
                            cols.ConstantColumn(52);   // código
                            cols.RelativeColumn(3);    // producto
                            cols.ConstantColumn(34);   // unidad
                            cols.ConstantColumn(44);   // cantidad
                            cols.ConstantColumn(62);   // precio
                            cols.ConstantColumn(56);   // descuento
                            cols.ConstantColumn(34);   // % descuento
                            if (conIva) cols.ConstantColumn(40);   // IVA
                            cols.ConstantColumn(68);   // neto
                        });
                        table.Header(h =>
                        {
                            var titulos = new List<(string, bool)> { ("#", false), ("Código", false), ("Producto", false), ("Unidad", false),
                                ("Cantidad", true), ("Precio", true), ("Descuento", true), ("% Desc.", true) };
                            if (conIva) titulos.Add(("IVA", true));
                            titulos.Add(("Valor", true));
                            foreach (var (titulo, derecha) in titulos)
                            {
                                var celda = h.Cell().BorderBottom(1).Padding(2);
                                if (derecha) celda.AlignRight().Text(titulo).Bold(); else celda.Text(titulo).Bold();
                            }
                        });
                        foreach (var l in o.Lineas)
                        {
                            table.Cell().Padding(2).Text(l.LineNumber.ToString(Co));
                            table.Cell().Padding(2).Text(l.ProductCode);
                            table.Cell().Padding(2).Text(l.ProductName);
                            table.Cell().Padding(2).Text(l.UnitCode);
                            table.Cell().Padding(2).AlignRight().Text(l.Quantity.ToString("0.####", Co));
                            table.Cell().Padding(2).AlignRight().Text(Pesos(l.UnitPrice));
                            table.Cell().Padding(2).AlignRight().Text(l.DiscountAmount > 0m ? Pesos(l.DiscountAmount) : string.Empty);
                            table.Cell().Padding(2).AlignRight().Text(l.DiscountRate is { } d ? $"{(d * 100m).ToString("0.##", Co)} %" : string.Empty);
                            if (conIva) table.Cell().Padding(2).AlignRight().Text(l.Iva ?? string.Empty);
                            table.Cell().Padding(2).AlignRight().Text(Pesos(l.NetAmount));
                        }
                    });

                    if (o.Lineas.Count > 0)
                        col.Item().PaddingTop(2).Text($"{o.Lineas.Count.ToString(Co)} líneas · cantidad total {o.Lineas.Sum(l => l.Quantity).ToString("0.####", Co)}").FontSize(8);

                    if (conPrecios) col.Item().PaddingTop(6).AlignRight().Width(320).Column(c =>
                    {
                        Total(c, "Subtotal", o.Subtotal, false);
                        if (o.DiscountTotal > 0m) Total(c, "Descuentos", -o.DiscountTotal, false);
                        foreach (var i in o.Impuestos)
                        {
                            var tarifa = i.Rate is { } r ? $" {(r * 100m).ToString("0.##", Co)} %" : string.Empty;
                            Total(c, $"{i.Kind}{tarifa} sobre {Pesos(i.Base)}", i.Amount, false);
                        }
                        if (o.Impuestos.Count == 0 && o.TaxTotal != 0m) Total(c, "Impuestos", o.TaxTotal, false);
                        Total(c, "Total", o.Total, true);
                        if (esOrden)
                        {
                            c.Item().PaddingTop(2).Text("Impuestos estimados a la fecha de la orden; las retenciones las liquida la factura.").FontSize(7).Italic();
                        }
                        else
                        {
                            foreach (var i in o.Retenciones)
                            {
                                var tarifa = i.Rate is { } r ? $" {(r * 100m).ToString("0.###", Co)} %" : string.Empty;
                                Total(c, $"{i.Kind}{tarifa} sobre {Pesos(i.Base)}", -i.Amount, false);
                            }
                            if (o.Retenciones.Count == 0 && o.WithholdingTotal != 0m) Total(c, "Retenciones", -o.WithholdingTotal, false);
                            Total(c, "Neto a pagar", o.AmountDue, true);
                        }
                        if (!string.IsNullOrWhiteSpace(o.NotaDeImpuestos)) c.Item().PaddingTop(2).Text(o.NotaDeImpuestos).FontSize(7).Italic();
                    });

                    if (!string.IsNullOrWhiteSpace(o.Cufe)) col.Item().PaddingTop(6).Text($"CUFE/CUDE {o.Cufe}").FontSize(7);

                    if (!string.IsNullOrWhiteSpace(o.ConfirmadaPor)) col.Item().PaddingTop(6).Text($"Confirmó {o.ConfirmadaPor}").FontSize(8);

                    col.Item().PaddingTop(30).Row(row =>
                    {
                        Firma(row, "Elaboró", o.ElaboradaPor ?? string.Empty);
                        row.ConstantItem(30);
                        Firma(row, esOrden ? "Aprobó" : "Revisó", string.Empty);
                        row.ConstantItem(30);
                        Firma(row, esOrden ? "Proveedor (recibido)" : o.Class == DocumentClass.PurchaseReceipt ? "Recibió" : "Aprobó", string.Empty);
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span($"{o.Titulo.ToLower(Co)} {o.DisplayNumber ?? "(borrador)"} · impresa el {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC · página ").FontSize(7);
                    x.CurrentPageNumber().FontSize(7);
                    x.Span(" de ").FontSize(7);
                    x.TotalPages().FontSize(7);
                });
            });
        });

        return documento.GeneratePdf();
    }

    private static void Total(ColumnDescriptor c, string rotulo, decimal valor, bool resaltado) =>
        c.Item().Row(r =>
        {
            var texto = r.RelativeItem().Text(rotulo);
            var monto = r.ConstantItem(90).AlignRight().Text(Pesos(valor));
            if (resaltado)
            {
                texto.Bold();
                monto.Bold();
            }
        });

    private static void Firma(RowDescriptor row, string rotulo, string quien) =>
        row.RelativeItem().Column(c =>
        {
            c.Item().LineHorizontal(0.5f);
            c.Item().AlignCenter().Text(rotulo).FontSize(8).Bold();
            c.Item().AlignCenter().Text(quien).FontSize(8);
        });

    private static string Pesos(decimal v) => v.ToString("N2", Co);
}

/// <summary><see cref="IOrdenDeCompraEnPdf"/> con QuestPDF. Registrado en la API, la única capa que conoce la librería. (nuevo)</summary>
public sealed class PurchaseOrderPdfRenderer : IOrdenDeCompraEnPdf
{
    public byte[] Generar(OrdenDeCompraImprimible orden) => PurchaseOrderReport.Generate(orden);
}
