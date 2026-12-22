using System.Globalization;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.Adjustments;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// La nota de ajuste de cartera impresa (2026-12-10, pedido del dueño: «no veo la opción para imprimir la nota de ajuste»;
/// <c>GET /api/lending/adjustments/{id}/print</c>), con el molde del comprobante contable (<see cref="VoucherPrintReport"/>): carta vertical, membrete
/// con el nombre y el NIT de la empresa, recuadro con el número, la fecha valor y el estado, y debajo la oficina, el motivo, la descripción, el
/// comprobante contable que dejó y, si se anuló, cuándo y por qué.
/// <para>Las líneas van <b>por persona</b>, en el orden de la nota: un renglón con el documento y el nombre, sus líneas —producto, operación,
/// detalle (con tercero, documento cruce, centro y sucursal en letra pequeña), débito, crédito y el recibo sin caja que produjo— y su subtotal, que
/// cuadra porque cada persona cuadra. Al final, los totales y las firmas de quien elaboró, quien aprobó y quien revisó.</para>
/// <para>Se imprime en cualquier estado: la nota que no está aplicada lleva una marca de agua con su estado (borrador, por aprobar, anulada,
/// descartada). No calcula nada ni lee la base: todo sale de <see cref="NotaDeAjusteParaImprimir"/>. (nuevo)</para>
/// </summary>
public static class NotaDeAjusteReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;
    private const float AnchoValor = 74;
    private static readonly Color Linea = Colors.Grey.Lighten1;
    private static readonly Color Sombra = Colors.Grey.Lighten3;
    private static readonly Color Alterna = Colors.Grey.Lighten5;
    private static readonly Color Tenue = Colors.Grey.Darken1;

    /// <summary>El nombre del archivo, sin extensión.</summary>
    public static string NombreDelArchivo(AdjustmentNoteDto nota) => $"nota-de-ajuste-{nota?.Number}";

    /// <summary>El PDF de la nota; <paramref name="impresoEl"/> es la hora de Colombia que va al pie.</summary>
    public static byte[] Generate(NotaDeAjusteParaImprimir impresa, DateTimeOffset impresoEl)
    {
        ArgumentNullException.ThrowIfNull(impresa);
        var d = impresa.Nota;
        var empresa = impresa.Empresa;
        var marca = MarcaDeAgua(d.Status);
        var porPersona = PorPersona(d.Lines);
        var debitos = d.Lines.Where(EsDebito).Sum(l => l.Amount);
        var creditos = d.Lines.Where(l => !EsDebito(l)).Sum(l => l.Amount);

        var documento = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(8.5f));

                if (marca is not null)
                    page.Background().AlignCenter().AlignMiddle().Rotate(-30).Text(marca).FontSize(64).Bold().FontColor(Colors.Grey.Lighten3);

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().PaddingRight(12).Column(c =>
                        {
                            c.Item().Text(empresa.Name).Bold().FontSize(13);
                            if (!string.IsNullOrWhiteSpace(empresa.TaxId)) c.Item().Text($"NIT {empresa.TaxId}").FontSize(8.5f).FontColor(Tenue);
                            c.Item().PaddingTop(6).Text("NOTA DE AJUSTE DE CARTERA").SemiBold().FontSize(9).FontColor(Tenue);
                        });
                        row.ConstantItem(200).Border(1).BorderColor(Linea).Column(c =>
                        {
                            c.Item().Background(Sombra).PaddingVertical(3).PaddingHorizontal(6).AlignCenter().Text("Nota de ajuste").SemiBold().FontSize(9);
                            c.Item().PaddingVertical(4).AlignCenter().Text($"N.º {d.Number}").Bold().FontSize(14);
                            c.Item().BorderTop(1).BorderColor(Linea).Row(r =>
                            {
                                r.RelativeItem().BorderRight(1).BorderColor(Linea).Padding(3).Column(x =>
                                {
                                    x.Item().AlignCenter().Text("Fecha valor").FontSize(7).FontColor(Tenue);
                                    x.Item().AlignCenter().Text(d.ValueDate.ToString("dd/MM/yyyy", Co)).SemiBold();
                                });
                                r.RelativeItem().Padding(3).Column(x =>
                                {
                                    x.Item().AlignCenter().Text("Estado").FontSize(7).FontColor(Tenue);
                                    x.Item().AlignCenter().Text(Estado(d.Status)).SemiBold();
                                });
                            });
                        });
                    });

                    col.Item().PaddingTop(8).Border(1).BorderColor(Linea).Padding(6).Column(c =>
                    {
                        c.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Oficina: ").SemiBold();
                                t.Span(string.IsNullOrWhiteSpace(d.BranchName) ? "—" : d.BranchName);
                            });
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Motivo: ").SemiBold();
                                t.Span(Motivo(d));
                            });
                        });
                        c.Item().PaddingTop(2).Text(t =>
                        {
                            t.Span("Descripción: ").SemiBold();
                            t.Span(string.IsNullOrWhiteSpace(d.Description) ? "—" : d.Description);
                        });
                        if (d.VoucherNumber is not null || d.AppliedAt is not null)
                            c.Item().PaddingTop(2).Text(t =>
                            {
                                if (d.VoucherNumber is { } comprobante)
                                {
                                    t.Span("Comprobante contable: ").SemiBold();
                                    t.Span(comprobante);
                                }
                                if (d.AppliedAt is { } aplicada)
                                    t.Span($"{(d.VoucherNumber is null ? string.Empty : "   ")}Aplicada el {Colombia(aplicada)}").FontColor(Tenue);
                            });
                        if (d.VoidedAt is not null || d.VoidReason is not null)
                            c.Item().PaddingTop(2).Text(
                                    $"ANULADA{(d.VoidDate is { } fecha ? $" con fecha {fecha.ToString("dd/MM/yyyy", Co)}" : string.Empty)}. Motivo: {d.VoidReason ?? "—"}")
                                .FontSize(8).Bold().FontColor(Colors.Red.Darken2);
                        if (!string.IsNullOrWhiteSpace(d.RejectionReason) && d.Status == nameof(AdjustmentNoteStatus.Draft))
                            c.Item().PaddingTop(2).Text($"Devuelta sin aprobar. Motivo: {d.RejectionReason}").FontSize(8).Italic();
                    });
                    col.Item().Height(8);
                });

                page.Content().Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(22);         // #
                            cols.RelativeColumn(2.2f);       // producto
                            cols.RelativeColumn(1f);         // operación
                            cols.RelativeColumn(2.2f);       // detalle
                            cols.ConstantColumn(AnchoValor); // débito
                            cols.ConstantColumn(AnchoValor); // crédito
                            cols.ConstantColumn(58);         // recibo
                        });

                        table.Header(h =>
                        {
                            foreach (var (titulo, derecha) in new[]
                                     {
                                         ("#", false), ("Producto", false), ("Operación", false), ("Detalle", false), ("Débito", true), ("Crédito", true),
                                         ("Recibo", false),
                                     })
                            {
                                var celda = h.Cell().Background(Sombra).BorderBottom(1).BorderColor(Linea).PaddingVertical(4).PaddingHorizontal(3);
                                if (derecha) celda.AlignRight().Text(titulo).SemiBold(); else celda.Text(titulo).SemiBold();
                            }
                        });

                        foreach (var persona in porPersona)
                        {
                            var primera = persona[0];
                            table.Cell().ColumnSpan(7).BorderBottom(0.75f).BorderColor(Linea).PaddingTop(6).PaddingBottom(3).PaddingHorizontal(3)
                                .Text(t =>
                                {
                                    t.Span(primera.PersonDocument).SemiBold();
                                    t.Span($" · {primera.PersonName}").SemiBold();
                                });

                            var n = 0;
                            foreach (var l in persona)
                            {
                                // Filas alternas, salvo con marca de agua: el fondo la taparía.
                                var alterna = n++ % 2 == 1 && marca is null;
                                IContainer Celda()
                                {
                                    IContainer celda = table.Cell();
                                    if (alterna) celda = celda.Background(Alterna);
                                    return celda.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(3);
                                }

                                Celda().Text(l.Ordinal.ToString(Co)).FontColor(Tenue);
                                Celda().Column(c =>
                                {
                                    var (principal, secundario) = Producto(l);
                                    c.Item().Text(principal).SemiBold();
                                    if (!string.IsNullOrWhiteSpace(secundario)) c.Item().Text(secundario).FontSize(7.5f).FontColor(Tenue);
                                });
                                Celda().Text(Operacion(l));
                                Celda().Column(c =>
                                {
                                    if (!string.IsNullOrWhiteSpace(l.Detail)) c.Item().Text(l.Detail);
                                    var extra = Datos(l);
                                    if (extra.Length > 0) c.Item().Text(extra).FontSize(7).FontColor(Tenue);
                                });
                                Celda().AlignRight().Text(EsDebito(l) ? Pesos(l.Amount) : string.Empty);
                                Celda().AlignRight().Text(EsDebito(l) ? string.Empty : Pesos(l.Amount));
                                Celda().Text(l.ReceiptNumber ?? string.Empty).FontSize(7.5f);
                            }

                            var subDebito = persona.Where(EsDebito).Sum(l => l.Amount);
                            var subCredito = persona.Where(l => !EsDebito(l)).Sum(l => l.Amount);
                            table.Cell().ColumnSpan(4).PaddingVertical(3).PaddingHorizontal(3).AlignRight().Text("Subtotal").FontSize(8).SemiBold().FontColor(Tenue);
                            table.Cell().PaddingVertical(3).PaddingHorizontal(3).AlignRight().Text(Pesos(subDebito)).SemiBold();
                            table.Cell().PaddingVertical(3).PaddingHorizontal(3).AlignRight().Text(Pesos(subCredito)).SemiBold();
                            table.Cell().PaddingVertical(3).PaddingHorizontal(3).Text(subDebito == subCredito ? string.Empty : "Descuadra")
                                .FontSize(7.5f).Bold().FontColor(Colors.Red.Darken2);
                        }
                    });

                    col.Item().BorderTop(1.5f).BorderBottom(1.5f).BorderColor(Colors.Grey.Darken2).Background(Sombra).PaddingVertical(4).PaddingHorizontal(3).Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("TOTALES").Bold();
                            t.Span($"   {porPersona.Count} {(porPersona.Count == 1 ? "persona" : "personas")} · {d.Lines.Count} {(d.Lines.Count == 1 ? "línea" : "líneas")}")
                                .FontSize(7.5f).FontColor(Tenue);
                            if (debitos != creditos) t.Span($"   Descuadre: {Pesos(debitos - creditos)}").Bold().FontColor(Colors.Red.Darken2);
                        });
                        row.ConstantItem(AnchoValor).AlignRight().Text(Pesos(debitos)).Bold();
                        row.ConstantItem(AnchoValor).AlignRight().Text(Pesos(creditos)).Bold();
                        row.ConstantItem(58);
                    });

                    col.Item().PaddingTop(40).ShowEntire().Row(row =>
                    {
                        Firma(row, "Elaboró", impresa.ElaboradoPor, d.CreatedAt);
                        row.ConstantItem(24);
                        Firma(row, "Aprobó", impresa.AprobadoPor ?? string.Empty, d.AppliedAt);
                        row.ConstantItem(24);
                        Firma(row, "Revisó", string.Empty, null);
                    });
                });

                page.Footer().PaddingTop(6).BorderTop(0.5f).BorderColor(Linea).Row(row =>
                {
                    row.RelativeItem().Text($"Nota de ajuste {d.Number} · impresa el {impresoEl.ToString("dd/MM/yyyy HH:mm", Co)} (hora de Colombia)")
                        .FontSize(7).FontColor(Tenue);
                    row.ConstantItem(90).AlignRight().Text(x =>
                    {
                        x.Span("Página ").FontSize(7).FontColor(Tenue);
                        x.CurrentPageNumber().FontSize(7).FontColor(Tenue);
                        x.Span(" de ").FontSize(7).FontColor(Tenue);
                        x.TotalPages().FontSize(7).FontColor(Tenue);
                    });
                });
            });
        });

        return documento.WithMetadata(new DocumentMetadata
            {
                Title = $"Nota de ajuste {d.Number}",
                Author = empresa.Name,
                Subject = "Nota de ajuste de cartera",
                Creator = "IngenIA365ERP",
                Producer = "IngenIA365ERP",
            })
            .GeneratePdf();
    }

    /// <summary>Las líneas por persona, en el orden en que la persona aparece por primera vez en la nota y cada grupo en el orden de sus líneas.</summary>
    public static IReadOnlyList<IReadOnlyList<AdjustmentNoteLineDto>> PorPersona(IReadOnlyList<AdjustmentNoteLineDto> lineas) =>
        (lineas ?? []).OrderBy(l => l.Ordinal).GroupBy(l => l.PersonPublicId).Select(g => (IReadOnlyList<AdjustmentNoteLineDto>)g.ToList()).ToList();

    /// <summary>La marca de agua del estado; nula si la nota está aplicada.</summary>
    public static string? MarcaDeAgua(string status) => status switch
    {
        nameof(AdjustmentNoteStatus.Applied) => null,
        nameof(AdjustmentNoteStatus.Draft) => "BORRADOR",
        nameof(AdjustmentNoteStatus.PendingApproval) => "POR APROBAR",
        nameof(AdjustmentNoteStatus.Voided) => "ANULADA",
        nameof(AdjustmentNoteStatus.Discarded) => "DESCARTADA",
        _ => status?.ToUpper(Co),
    };

    /// <summary>Lo que identifica el producto de la línea (en negrilla) y, debajo, qué es.</summary>
    public static (string Principal, string? Secundario) Producto(AdjustmentNoteLineDto l)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (!Enum.TryParse<AdjustmentLineKind>(l.Kind, out var clase)) return (l.ProductNumber ?? l.Kind, null);
        var nombre = ContenidoDeLaNota.NombreDeClase(clase);
        return clase switch
        {
            AdjustmentLineKind.LedgerAccount => ($"{l.AccountCode}", l.AccountName),
            AdjustmentLineKind.CreditBalance => (nombre, null),
            AdjustmentLineKind.Advance or AdjustmentLineKind.MiscConcept =>
                (string.Join(" ", new[] { l.MiscConceptCode, l.MiscConceptName }.Where(p => !string.IsNullOrWhiteSpace(p))) is { Length: > 0 } concepto
                    ? concepto
                    : nombre, nombre),
            _ => (string.IsNullOrWhiteSpace(l.ProductNumber) ? nombre : l.ProductNumber!, nombre),
        };
    }

    private static string Operacion(AdjustmentNoteLineDto l) =>
        Enum.TryParse<AdjustmentLineKind>(l.Kind, out var clase) && Enum.TryParse<AdjustmentOperation>(l.Operation, out var operacion)
            ? ContenidoDeLaNota.NombreDeOperacion(clase, operacion)
            : l.Operation;

    private static bool EsDebito(AdjustmentNoteLineDto l) => string.Equals(l.Side, ContenidoDeLaNota.Debito, StringComparison.Ordinal);

    /// <summary>Lo secundario de la línea, en letra pequeña bajo el detalle: tercero, documento cruce, centro y sucursal.</summary>
    private static string Datos(AdjustmentNoteLineDto l)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(l.ThirdPartyName)) partes.Add($"Tercero {l.ThirdPartyName}");
        if (!string.IsNullOrWhiteSpace(l.CrossDocument)) partes.Add($"Doc. {l.CrossDocumentType} {l.CrossDocument}".Replace("  ", " ", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(l.CostCenterName)) partes.Add($"C. costo {l.CostCenterName}");
        if (!string.IsNullOrWhiteSpace(l.AccountBranchName)) partes.Add($"Suc. {l.AccountBranchName}");
        return string.Join(" · ", partes);
    }

    private static string Motivo(AdjustmentNoteDto d) =>
        string.Join(" · ", new[] { d.ReasonCode, d.ReasonName }.Where(p => !string.IsNullOrWhiteSpace(p))) is { Length: > 0 } m ? m : "—";

    private static void Firma(RowDescriptor row, string rotulo, string quien, DateTime? cuando) =>
        row.RelativeItem().Column(c =>
        {
            c.Item().Height(14).AlignCenter().AlignBottom().Text(quien).FontSize(8);
            c.Item().LineHorizontal(0.75f).LineColor(Colors.Grey.Darken1);
            c.Item().AlignCenter().Text(rotulo).FontSize(8).SemiBold();
            if (cuando is { } f) c.Item().AlignCenter().Text(Colombia(f)).FontSize(7).FontColor(Tenue);
        });

    /// <summary>Las marcas de tiempo de la nota se guardan en UTC; el papel las dice en hora de Colombia.</summary>
    private static string Colombia(DateTime utc) => utc.AddHours(-5).ToString("dd/MM/yyyy HH:mm", Co);

    public static string Estado(string status) => status switch
    {
        nameof(AdjustmentNoteStatus.Draft) => "Borrador",
        nameof(AdjustmentNoteStatus.PendingApproval) => "Por aprobar",
        nameof(AdjustmentNoteStatus.Applied) => "Aplicada",
        nameof(AdjustmentNoteStatus.Voided) => "Anulada",
        nameof(AdjustmentNoteStatus.Discarded) => "Descartada",
        _ => status,
    };

    private static string Pesos(decimal v) => v.ToString("N2", Co);
}
