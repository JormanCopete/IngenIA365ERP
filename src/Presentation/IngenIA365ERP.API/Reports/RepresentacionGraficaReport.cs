using System.Globalization;
using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.ElectronicInvoicing;
using IngenIA365ERP.Application.Treasury.Checkbooks;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// La representación gráfica de un documento electrónico (feature 012, I4, T750; contracts/dian.md §13.1): <b>una sola plantilla del ERP</b>
/// para todos los canales y para el modo propio —cambiar de proveedor no cambia documentos (FR-064)—, en carta (factura, notas y documento
/// soporte) y en tirilla de 80 mm (documento equivalente POS y su nota de ajuste). Todo sale del canónico, así que la contraparte es la de la
/// copia fiscal con que se numeró, nunca el maestro de hoy (FR-011). El QR es el <c>QrContent</c> que devolvió el canal, tal cual; sin él no
/// se pinta (un documento de papel en contingencia 03 no lo tiene). Las leyendas por estado (tipo 04 pendiente de validación, papel 03,
/// «SIN VALIDEZ FISCAL» en pruebas) las decide <see cref="LeyendasDeRepresentacion"/> y aquí sólo se pintan, arriba y bien visibles.
/// (nuevo)
/// </summary>
public static class RepresentacionGraficaReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    /// <summary>El ancho de la tirilla del POS, en milímetros.</summary>
    private const float AnchoDeTirillaMm = 80f;

    public static byte[] Generate(SolicitudDeRepresentacion solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(solicitud.Canonico);
        var qr = Qr(solicitud.QrContent);
        return solicitud.Formato == FormatoDeRepresentacion.Tirilla80mm ? Tirilla(solicitud, qr) : Carta(solicitud, qr);
    }

    // ---------------------------------------------------------------------------------------------------------- carta --

    /// <summary>
    /// La carta. 2026-12-03 (pedido del dueño, con la factura de otro proveedor como referencia): logotipo opcional, membrete con la condición
    /// tributaria, municipio, teléfono y correo; autorización de numeración completa; fechas de generación, expedición, vencimiento y
    /// validación; forma y medio de pago; el comprador con su teléfono, dirección y correo; por línea la unidad, el descuento en % y la tarifa
    /// de IVA; subtotal, descuento, base, impuestos por tarifa y total; el valor en letras, el total de ítems y el fabricante del software.
    /// </summary>
    private static byte[] Carta(SolicitudDeRepresentacion s, byte[]? qr)
    {
        var c = s.Canonico;
        var m = s.Membrete;
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(8.5f));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        if (m?.Logotipo is { Length: > 0 } logo) row.ConstantItem(90).Height(60).AlignMiddle().Image(logo).FitArea();
                        row.RelativeItem().PaddingLeft(m?.Logotipo is { Length: > 0 } ? 8 : 0).Column(emisor =>
                        {
                            emisor.Item().Text(c.Issuer.Name).Bold().FontSize(12);
                            emisor.Item().Text(Identificacion(c.Issuer)).SemiBold();
                            foreach (var condicion in m?.CondicionTributaria ?? []) emisor.Item().Text(condicion).FontSize(7.5f);
                            if (!string.IsNullOrWhiteSpace(c.Issuer.Address.Line)) emisor.Item().Text(c.Issuer.Address.Line);
                            if (MunicipioDelEmisor(c, m) is { } municipio) emisor.Item().Text(municipio);
                            if (m?.Telefono is { } telefono) emisor.Item().Text($"Tel. {telefono}");
                            if (!string.IsNullOrWhiteSpace(c.Issuer.Email)) emisor.Item().Text($"Correo: {c.Issuer.Email}");
                        });
                        row.ConstantItem(200).Border(1).Padding(6).Column(doc =>
                        {
                            doc.Item().AlignCenter().Text(LeyendasDeRepresentacion.Nombre(c.Kind).ToUpper(Co)).Bold().FontSize(10.5f);
                            doc.Item().AlignCenter().Text(c.Number.Full).Bold().FontSize(14);
                        });
                    });
                    foreach (var leyenda in s.Leyendas)
                        col.Item().PaddingTop(4).AlignCenter().Text(leyenda).Bold().FontSize(11);
                    if (Resolucion(c) is { } resolucion) col.Item().PaddingTop(4).Text(resolucion).FontSize(7);
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Border(0.5f).Padding(4).Column(cli =>
                        {
                            cli.Item().Text(t => { t.Span($"{Rol(c)}: ").SemiBold(); t.Span(c.Counterparty.Name); });
                            cli.Item().Text(t => { t.Span($"{SiglaDeIdentificacion(c.Counterparty.IdTypeCode)}: ").SemiBold(); t.Span(NumeroDeIdentificacion(c.Counterparty)); });
                            if (!string.IsNullOrWhiteSpace(c.Counterparty.Address.Line))
                                cli.Item().Text(t => { t.Span("Dirección: ").SemiBold(); t.Span(c.Counterparty.Address.Line); });
                            if (MunicipioDe(c.Counterparty) is { } ciudad) cli.Item().Text(t => { t.Span("Ciudad: ").SemiBold(); t.Span(ciudad); });
                            if (!string.IsNullOrWhiteSpace(c.Counterparty.Phone)) cli.Item().Text(t => { t.Span("Teléfono: ").SemiBold(); t.Span(c.Counterparty.Phone); });
                            if (!string.IsNullOrWhiteSpace(c.Counterparty.ReceptionEmail))
                                cli.Item().Text(t => { t.Span("Correo: ").SemiBold(); t.Span(c.Counterparty.ReceptionEmail); });
                            foreach (var renglon in s.Atencion ?? []) cli.Item().Text(renglon);
                            if (!string.IsNullOrWhiteSpace(c.References.Order)) cli.Item().Text(t => { t.Span("Orden: ").SemiBold(); t.Span(c.References.Order); });
                        });
                        row.ConstantItem(200).PaddingLeft(6).Border(0.5f).Padding(4).Column(doc =>
                        {
                            Dato(doc, "Fecha de generación", Fecha(c.IssuedAt));
                            Dato(doc, "Fecha de expedición", Fecha(c.IssuedAt));
                            if (c.DueDate is { } vence) Dato(doc, "Fecha de vencimiento", vence.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                            Dato(doc, "Forma de pago", FormaDePago(c.PaymentForm));
                            if (c.Payments.Count > 0)
                                Dato(doc, "Medio de pago", string.Join(", ", Enumerable.Range(0, c.Payments.Count).Select(i => NombreDelMedio(s, i)).Distinct()));
                            if (s.ValidadoEn is { } validado) Dato(doc, "Validación DIAN", FechaLocal(validado));
                        });
                    });
                    if (c.References.Corrected is { } corregido)
                        col.Item().PaddingTop(2).Text($"Corrige el documento {corregido.Number} del {corregido.IssueDate:yyyy-MM-dd}"
                                                      + (string.IsNullOrWhiteSpace(corregido.UniqueCode) ? string.Empty : $" · {corregido.UniqueCode}"));
                    col.Item().PaddingTop(4);
                });

                page.Content().Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(d =>
                        {
                            d.ConstantColumn(22);
                            d.ConstantColumn(58);
                            d.RelativeColumn(3);
                            d.ConstantColumn(34);
                            d.ConstantColumn(44);
                            d.ConstantColumn(66);
                            d.ConstantColumn(34);
                            d.ConstantColumn(30);
                            d.ConstantColumn(72);
                        });
                        table.Header(h =>
                        {
                            foreach (var (titulo, derecha) in new[]
                                     {
                                         ("Ítem", false), ("Código", false), ("Descripción", false), ("Und", false), ("Cant.", true),
                                         ("Vr. unitario", true), ("Dto. %", true), ("IVA %", true), ("Subtotal", true),
                                     })
                            {
                                var celda = h.Cell().Background(Colors.Grey.Lighten3).BorderBottom(1).Padding(2);
                                if (derecha) celda.AlignRight().Text(titulo).Bold(); else celda.Text(titulo).Bold();
                            }
                        });
                        foreach (var l in c.Lines)
                        {
                            var descuento = l.Allowances.Sum(a => a.Amount);
                            var porcentaje = l.Allowances.Select(a => a.Percent).FirstOrDefault(p => p is not null)
                                             ?? (descuento != 0m && l.LineExtension != 0m ? descuento / l.LineExtension : null);
                            var iva = l.Taxes.FirstOrDefault(t => t.DianTaxCode == CodigoIva)?.Rate;
                            table.Cell().BorderBottom(0.25f).Padding(2).Text(l.LineNumber.ToString(CultureInfo.InvariantCulture));
                            table.Cell().BorderBottom(0.25f).Padding(2).Text(l.ProductCode);
                            table.Cell().BorderBottom(0.25f).Padding(2).Text(l.Description);
                            table.Cell().BorderBottom(0.25f).Padding(2).Text(Unidad(l.UnitCode));
                            table.Cell().BorderBottom(0.25f).Padding(2).AlignRight().Text(l.Quantity.ToString("#,##0.####", Co));
                            table.Cell().BorderBottom(0.25f).Padding(2).AlignRight().Text(Pesos(l.UnitPrice));
                            table.Cell().BorderBottom(0.25f).Padding(2).AlignRight().Text(Porcentaje(porcentaje ?? 0m));
                            table.Cell().BorderBottom(0.25f).Padding(2).AlignRight().Text(Porcentaje(iva ?? 0m));
                            table.Cell().BorderBottom(0.25f).Padding(2).AlignRight().Text(Pesos(l.LineExtension - descuento));
                        }
                    });

                    col.Item().PaddingTop(8).Row(row =>
                    {
                        row.RelativeItem().PaddingRight(10).Column(izq =>
                        {
                            izq.Item().Text(t =>
                            {
                                t.Span("SON: ").Bold();
                                t.Span(ValorEnLetras.Pesos(c.Totals.AmountDue).ToUpper(Co));
                            });
                            izq.Item().PaddingTop(2).Text($"TOTAL ÍTEMS: {c.Lines.Count}").SemiBold();
                            Impuestos(izq, c);
                            Retenciones(izq, c);
                            Pagos(izq, s);
                            foreach (var nota in c.Notes) izq.Item().PaddingTop(4).Text(nota).FontSize(8);
                        });
                        row.ConstantItem(200).Border(0.5f).Padding(4).Column(der => Totales(der, c));
                    });

                    col.Item().PaddingTop(10).Row(row =>
                    {
                        if (qr is not null) row.ConstantItem(96).Image(qr);
                        row.RelativeItem().PaddingLeft(qr is null ? 0 : 8).Column(pie =>
                        {
                            CodigoYContingencia(pie, s);
                            if (s.ValidadoEn is { } validado) pie.Item().Text($"Fecha y hora de validación: {FechaLocal(validado)}").FontSize(7);
                        });
                    });
                });

                page.Footer().Column(pie =>
                {
                    if (m?.PieDelSoftware is { } software) pie.Item().AlignCenter().Text(software).FontSize(7);
                    pie.Item().AlignCenter().Text(x =>
                    {
                        x.Span($"{LeyendasDeRepresentacion.Nombre(c.Kind)} {c.Number.Full} · página ").FontSize(7);
                        x.CurrentPageNumber().FontSize(7);
                        x.Span(" de ").FontSize(7);
                        x.TotalPages().FontSize(7);
                    });
                });
            });
        }).GeneratePdf();
    }

    // -------------------------------------------------------------------------------------------------------- tirilla --

    /// <summary>La tirilla de 80 mm. 2026-12-03: los mismos datos que la carta, en el orden de las tirillas que conocen los clientes.</summary>
    private static byte[] Tirilla(SolicitudDeRepresentacion s, byte[]? qr)
    {
        var c = s.Canonico;
        var m = s.Membrete;
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(AnchoDeTirillaMm, Unit.Millimetre);
                page.Margin(6);
                page.DefaultTextStyle(x => x.FontSize(7));

                page.Content().Column(col =>
                {
                    if (m?.Logotipo is { Length: > 0 } logo) col.Item().AlignCenter().Height(48).Image(logo).FitArea();
                    col.Item().AlignCenter().Text(c.Issuer.Name).Bold().FontSize(9);
                    col.Item().AlignCenter().Text(Identificacion(c.Issuer));
                    foreach (var condicion in m?.CondicionTributaria ?? []) col.Item().AlignCenter().Text(condicion).FontSize(6.5f);
                    if (!string.IsNullOrWhiteSpace(c.Issuer.Address.Line)) col.Item().AlignCenter().Text(c.Issuer.Address.Line);
                    if (MunicipioDelEmisor(c, m) is { } municipio) col.Item().AlignCenter().Text(municipio);
                    if (m?.Telefono is { } telefono) col.Item().AlignCenter().Text($"Tel. {telefono}");
                    if (!string.IsNullOrWhiteSpace(c.Issuer.Email)) col.Item().AlignCenter().Text(c.Issuer.Email);
                    if (Resolucion(c) is { } resolucion) col.Item().PaddingTop(2).AlignCenter().Text(resolucion).FontSize(6);
                    col.Item().PaddingTop(3).AlignCenter().Text(LeyendasDeRepresentacion.Nombre(c.Kind)).SemiBold();
                    col.Item().AlignCenter().Text($"No. {c.Number.Full}").Bold().FontSize(9);
                    col.Item().AlignCenter().Text(Fecha(c.IssuedAt));
                    if (c.Pos is { } pos)
                    {
                        if (!string.IsNullOrWhiteSpace(pos.CashRegisterPlate)) col.Item().AlignCenter().Text($"Caja {pos.CashRegisterPlate}");
                        if (!string.IsNullOrWhiteSpace(pos.CashierName)) col.Item().AlignCenter().Text($"Cajero {pos.CashierName}");
                    }
                    foreach (var renglon in s.Atencion ?? []) col.Item().AlignCenter().Text(renglon);
                    foreach (var leyenda in s.Leyendas) col.Item().PaddingTop(2).AlignCenter().Text(leyenda).Bold();
                    col.Item().PaddingTop(3).Text($"{Rol(c)}: {c.Counterparty.Name}");
                    col.Item().Text($"{SiglaDeIdentificacion(c.Counterparty.IdTypeCode)} {NumeroDeIdentificacion(c.Counterparty)}");
                    if (!string.IsNullOrWhiteSpace(c.Counterparty.Phone)) col.Item().Text($"Tel. {c.Counterparty.Phone}");
                    col.Item().Text($"Forma de pago: {FormaDePago(c.PaymentForm)}{(c.DueDate is { } vence ? $" · vence {vence:yyyy-MM-dd}" : string.Empty)}");
                    if (c.References.Corrected is { } corregido) col.Item().Text($"Corrige {corregido.Number} del {corregido.IssueDate:yyyy-MM-dd}");
                    col.Item().PaddingVertical(2).LineHorizontal(0.5f);

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("Descripción / Cant. UM x P.Unit.").SemiBold();
                        r.ConstantItem(60).AlignRight().Text("Total").SemiBold();
                    });
                    foreach (var l in c.Lines)
                    {
                        var iva = l.Taxes.FirstOrDefault(t => t.DianTaxCode == CodigoIva)?.Rate;
                        col.Item().Text($"{l.ProductCode} {l.Description}{(iva is { } tarifa && tarifa != 0m ? $" IVA{Porcentaje(tarifa)}" : string.Empty)}");
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"{l.Quantity.ToString("0.####", Co)} {Unidad(l.UnitCode)} × {Pesos(l.UnitPrice)}");
                            r.ConstantItem(60).AlignRight().Text(Pesos(l.LineExtension - l.Allowances.Sum(a => a.Amount)));
                        });
                    }
                    col.Item().PaddingVertical(2).LineHorizontal(0.5f);
                    Totales(col, c);
                    Impuestos(col, c);
                    Retenciones(col, c);
                    Pagos(col, s);
                    col.Item().PaddingTop(2).Text($"Total ítems: {c.Lines.Count}");
                    foreach (var nota in c.Notes) col.Item().PaddingTop(2).Text(nota);
                    col.Item().PaddingTop(4).Column(pie => CodigoYContingencia(pie, s));
                    if (s.ValidadoEn is { } validado) col.Item().Text($"Validado DIAN {FechaLocal(validado)}");
                    if (qr is not null) col.Item().PaddingTop(4).AlignCenter().Width(90).Image(qr);
                    if (m?.PieDelSoftware is { } software) col.Item().PaddingTop(3).AlignCenter().Text(software).FontSize(6);
                    else if (c.Pos?.Software is { } posSoftware)
                        col.Item().PaddingTop(3).AlignCenter().Text($"Software {posSoftware.Name} · {posSoftware.ManufacturerName} NIT {posSoftware.ManufacturerTaxId}").FontSize(6);
                });
            });
        }).GeneratePdf();
    }

    // ------------------------------------------------------------------------------------------------------- bloques --

    private static void Totales(ColumnDescriptor col, DocumentoElectronicoCanonico c)
    {
        Total(col, "Subtotal", c.Totals.LineExtension);
        Total(col, "Descuento", c.Totals.Allowances);
        Total(col, "Base gravable", c.Lines.SelectMany(l => l.Taxes).Where(t => t.Amount != 0m).Sum(t => t.Base));
        foreach (var g in c.Lines.SelectMany(l => l.Taxes).GroupBy(t => (t.DianTaxCode, t.Rate)).Where(g => g.Sum(t => t.Amount) != 0m))
            Total(col, g.Key.Rate is { } tarifa ? $"{NombreDelTributo(g.Key.DianTaxCode)} {Porcentaje(tarifa)}%" : NombreDelTributo(g.Key.DianTaxCode), g.Sum(t => t.Amount));
        if (c.Totals.Charges != 0m) Total(col, "Cargos", c.Totals.Charges);
        if (c.Totals.Rounding != 0m) Total(col, "Redondeo", c.Totals.Rounding);
        Total(col, "TOTAL", c.Totals.Payable, negrita: true);
        if (c.Totals.Withholdings != 0m) Total(col, "Retenciones", c.Totals.Withholdings);
        if (c.Totals.AmountDue != c.Totals.Payable) Total(col, "A pagar", c.Totals.AmountDue, negrita: true);
    }

    /// <summary>La información tributaria: por tributo y tarifa, la base y el valor.</summary>
    private static void Impuestos(ColumnDescriptor col, DocumentoElectronicoCanonico c)
    {
        var impuestos = c.Lines.SelectMany(l => l.Taxes)
            .GroupBy(t => (t.DianTaxCode, t.Rate, t.AmountPerUnit))
            .Select(g => (g.Key.DianTaxCode, g.Key.Rate, g.Key.AmountPerUnit, Base: g.Sum(t => t.Base), Valor: g.Sum(t => t.Amount)))
            .ToList();
        if (impuestos.Count == 0) return;
        col.Item().PaddingTop(4).Text("Información tributaria").Bold();
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                d.RelativeColumn(2);
                d.RelativeColumn(2);
                d.RelativeColumn(2);
            });
            t.Cell().BorderBottom(0.5f).Text("Tributo").SemiBold();
            t.Cell().BorderBottom(0.5f).AlignRight().Text("Base").SemiBold();
            t.Cell().BorderBottom(0.5f).AlignRight().Text("Valor").SemiBold();
            foreach (var i in impuestos)
            {
                t.Cell().Text(Tarifa(i.DianTaxCode, i.Rate, i.AmountPerUnit));
                t.Cell().AlignRight().Text(Pesos(i.Base));
                t.Cell().AlignRight().Text(Pesos(i.Valor));
            }
        });
    }

    private static void Retenciones(ColumnDescriptor col, DocumentoElectronicoCanonico c)
    {
        if (c.Withholdings.Count == 0) return;
        col.Item().PaddingTop(4).Text("Retenciones").Bold();
        foreach (var r in c.Withholdings)
            col.Item().Text($"{Tarifa(r.DianTaxCode, r.Rate, null)}: base {Pesos(r.Base)} · valor {Pesos(r.Amount)}");
    }

    /// <summary>
    /// 2026-11-30 (pedido del dueño): el medio sale con su nombre, como en la tirilla («Efectivo», «Nequi»), no con el código DIAN. El nombre es
    /// el del medio de la cooperativa; sin él, el del anexo DIAN; sin ninguno, el código.
    /// </summary>
    private static void Pagos(ColumnDescriptor col, SolicitudDeRepresentacion s)
    {
        var c = s.Canonico;
        if (c.Payments.Count == 0) return;
        col.Item().PaddingTop(4).Text("Medios de pago").Bold();
        for (var i = 0; i < c.Payments.Count; i++)
        {
            var p = c.Payments[i];
            col.Item().Text($"{NombreDelMedio(s, i)}{(string.IsNullOrWhiteSpace(p.Reference) ? string.Empty : $" · {p.Reference}")}: {Pesos(p.Amount)}");
        }
    }

    internal static string NombreDelMedio(SolicitudDeRepresentacion s, int indice)
    {
        if (s.NombresDeMedios is { } nombres && indice < nombres.Count && !string.IsNullOrWhiteSpace(nombres[indice])) return nombres[indice];
        var codigo = s.Canonico.Payments[indice].DianPaymentMeansCode;
        return Application.ElectronicInvoicing.Catalogs.CatalogoDian.Embebido
            .MedioDePago(codigo, DateOnly.FromDateTime(s.Canonico.IssuedAt.Date))?.Nombre ?? $"Medio {codigo}";
    }

    private static void CodigoYContingencia(ColumnDescriptor col, SolicitudDeRepresentacion s)
    {
        if (!string.IsNullOrWhiteSpace(s.UniqueCode))
        {
            col.Item().Text(NombreDelCodigo(s.Canonico.Kind)).Bold();
            col.Item().Text(s.UniqueCode).FontSize(7);
        }
        if (s.Canonico.Contingency is { } contingencia)
            col.Item().PaddingTop(2).Text($"Expedido en contingencia: papel {contingencia.PaperNumber} del {Fecha(contingencia.PaperIssuedAt)}");
        col.Item().PaddingTop(2).Text($"Estado ante la DIAN: {Estado(s.Estado)}").FontSize(7);
    }

    private static void Total(ColumnDescriptor c, string rotulo, decimal valor, bool negrita = false) =>
        c.Item().Row(r =>
        {
            var izquierda = r.RelativeItem().Text(rotulo);
            var derecha = r.ConstantItem(90).AlignRight().Text(Pesos(valor));
            if (negrita)
            {
                izquierda.Bold();
                derecha.Bold();
            }
        });

    // ------------------------------------------------------------------------------------------------------- textos --

    /// <summary>El código DIAN del IVA.</summary>
    private const string CodigoIva = "01";

    private static void Dato(ColumnDescriptor col, string rotulo, string valor) =>
        col.Item().Text(t => { t.Span($"{rotulo}: ").SemiBold(); t.Span(valor); });

    private static string NumeroDeIdentificacion(ParteCanonica p) =>
        string.IsNullOrWhiteSpace(p.CheckDigit) ? p.TaxId : $"{p.TaxId}-{p.CheckDigit}";

    /// <summary>La sigla del tipo de identificación DIAN (13 → CC); un código que no conoce lo deja como viene.</summary>
    internal static string SiglaDeIdentificacion(string? codigo) => codigo switch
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
        _ => string.IsNullOrWhiteSpace(codigo) ? "Identificación" : codigo,
    };

    /// <summary>El nombre de un tributo DIAN (01 → IVA); uno que no conoce, «Tributo» y su código.</summary>
    internal static string NombreDelTributo(string codigo) => codigo switch
    {
        "01" => "IVA",
        "02" => "IC",
        "03" => "ICA",
        "04" => "INC",
        "05" => "ReteIVA",
        "06" => "ReteFuente",
        "07" => "ReteICA",
        "22" => "INC bolsas",
        "ZZ" => "No aplica",
        _ => $"Tributo {codigo}",
    };

    /// <summary>La unidad: «Unidad» para las de unidad de la DIAN (94, NIU, EA), el código para las demás.</summary>
    private static string Unidad(string codigo) => codigo switch
    {
        "94" or "NIU" or "EA" or "C62" => "Und",
        "KGM" => "Kg",
        "LTR" => "Lt",
        "MTR" => "Mt",
        "HUR" => "Hora",
        "DAY" => "Día",
        "MON" => "Mes",
        _ => codigo,
    };

    private static string? MunicipioDelEmisor(DocumentoElectronicoCanonico c, DatosDelMembrete? m) =>
        MunicipioDe(c.Issuer) ?? m?.Municipio;

    private static string? MunicipioDe(ParteCanonica p) =>
        string.Join(" - ", new[] { p.Address.CityName, p.Address.DepartmentName }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } m ? m : null;

    private static string Porcentaje(decimal fraccion) => (fraccion * 100m).ToString("0.##", Co);

    private static string FechaLocal(DateTime momento) =>
        (momento.Kind == DateTimeKind.Utc ? TimeZoneInfo.ConvertTimeFromUtc(momento, Colombia) : momento).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static readonly TimeZoneInfo Colombia = TimeZoneInfo.CreateCustomTimeZone("COT", TimeSpan.FromHours(-5), "Colombia", "Colombia");

    private static string Identificacion(ParteCanonica p) =>
        string.IsNullOrWhiteSpace(p.CheckDigit) ? $"Identificación {p.TaxId}" : $"NIT {p.TaxId}-{p.CheckDigit}";

    private static string? Resolucion(DocumentoElectronicoCanonico c) =>
        c.Resolution is not { } r
            ? null
            : $"Autorización de numeración de facturación DIAN No. {r.Number} del {r.Date:yyyy-MM-dd}, prefijo {c.Number.Prefix} " +
              $"del {r.RangeFrom} al {r.RangeTo}, vigencia del {r.ValidFrom:yyyy-MM-dd} al {r.ValidTo:yyyy-MM-dd}";

    private static string Rol(DocumentoElectronicoCanonico c) =>
        c.Kind is ElectronicDocumentKind.SupportDocument or ElectronicDocumentKind.SupportDocumentAdjustmentNote ? "Vendedor" : "Adquirente";

    private static string NombreDelCodigo(ElectronicDocumentKind tipo) => tipo switch
    {
        ElectronicDocumentKind.Invoice => "CUFE",
        ElectronicDocumentKind.SupportDocument or ElectronicDocumentKind.SupportDocumentAdjustmentNote => "CUDS",
        _ => "CUDE",
    };

    private static string FormaDePago(string forma) => forma switch
    {
        "Credit" => "Crédito",
        "Cash" => "Contado",
        _ => forma,
    };

    private static string Estado(ElectronicDocumentStatus estado) => estado switch
    {
        ElectronicDocumentStatus.Pending => "pendiente de envío",
        ElectronicDocumentStatus.Sent => "enviado, sin respuesta",
        ElectronicDocumentStatus.Validated => "validado",
        ElectronicDocumentStatus.ValidatedWithNotices => "validado con notificaciones",
        ElectronicDocumentStatus.Rejected => "rechazado",
        ElectronicDocumentStatus.IssuerContingency => "expedido en contingencia del facturador",
        ElectronicDocumentStatus.DianContingency => "pendiente de validación de la DIAN",
        ElectronicDocumentStatus.CancelledWithoutReplacement => "anulado sin reemplazo",
        _ => estado.ToString(),
    };

    private static string Tarifa(string codigo, decimal? tarifa, decimal? porUnidad) =>
        tarifa is { } t ? $"{NombreDelTributo(codigo)} {(t * 100m).ToString("0.##", Co)} %"
        : porUnidad is { } u ? $"{NombreDelTributo(codigo)} de {Pesos(u)} por unidad"
        : NombreDelTributo(codigo);

    private static string Fecha(DateTimeOffset momento) => momento.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Pesos(decimal v) => v.ToString("N2", Co);

    /// <summary>El PNG del QR; sin contenido, ninguno (el papel 03 no lleva QR hasta transmitirse).</summary>
    private static byte[]? Qr(string? contenido)
    {
        if (string.IsNullOrWhiteSpace(contenido)) return null;
        using var generador = new QRCodeGenerator();
        using var datos = generador.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(datos).GetGraphic(8);
    }
}

/// <summary><see cref="IRepresentacionGraficaRenderer"/> con QuestPDF y QRCoder (T750). (nuevo)</summary>
public sealed class RepresentacionGraficaRenderer : IRepresentacionGraficaRenderer
{
    public byte[] Renderizar(SolicitudDeRepresentacion solicitud) => RepresentacionGraficaReport.Generate(solicitud);
}

/// <summary><see cref="IGeneradorDeQr"/> con QRCoder: el QR de la tirilla HTML del POS (2026-12-03). (nuevo)</summary>
public sealed class GeneradorDeQr : IGeneradorDeQr
{
    public byte[] Png(string contenido)
    {
        using var generador = new QRCodeGenerator();
        using var datos = generador.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(datos).GetGraphic(6);
    }
}
