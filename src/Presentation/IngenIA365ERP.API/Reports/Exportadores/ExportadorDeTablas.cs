using System.Globalization;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;
using IngenIA365ERP.Application.Common.Reports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports.Exportadores;

/// <summary>Un archivo listo para descargar.</summary>
public sealed record ArchivoExportado(byte[] Contenido, string TipoContenido, string NombreArchivo);

/// <summary>
/// Convierte una <see cref="TablaExportable"/> en Excel (ClosedXML), Word (OpenXML SDK, sin
/// Office) o PDF (QuestPDF). Los tres muestran lo mismo que la pantalla: mismas columnas,
/// mismas filas, mismos totales. Los números van como números (Excel suma; Word y PDF
/// formatean con la cultura es-CO).
/// </summary>
public static class ExportadorDeTablas
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-CO");

    public static ArchivoExportado Exportar(TablaExportable tabla, string formato, string nombreBase) => Exportar2(tabla.SinOcultas(), formato, nombreBase);

    private static ArchivoExportado Exportar2(TablaExportable tabla, string formato, string nombreBase) => formato.ToLowerInvariant() switch
    {
        "xlsx" => new(Excel(tabla), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombreBase + ".xlsx"),
        "docx" => new(Word(tabla), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", nombreBase + ".docx"),
        "pdf" => new(Pdf(tabla), "application/pdf", nombreBase + ".pdf"),
        _ => throw new ArgumentOutOfRangeException(nameof(formato), formato, "Formatos: xlsx, docx, pdf."),
    };

    public static string Texto(object? valor, TipoDeColumna tipo) => valor switch
    {
        null => string.Empty,
        decimal d when tipo == TipoDeColumna.Moneda => d.ToString("N0", Cultura),
        decimal d when tipo == TipoDeColumna.Decimal => d.ToString("0.##", Cultura),
        decimal d when tipo == TipoDeColumna.Porcentaje => d.ToString("N2", Cultura) + " %",
        decimal d when tipo == TipoDeColumna.Cantidad => d.ToString("N4", Cultura),
        decimal d when tipo == TipoDeColumna.Costo => d.ToString("N6", Cultura),
        decimal d => d.ToString("N2", Cultura),
        int i => i.ToString(Cultura),
        long l => l.ToString(Cultura),
        DateTime f => tipo == TipoDeColumna.Fecha ? f.ToString("dd/MM/yyyy", Cultura) : f.ToString("dd/MM/yyyy HH:mm", Cultura),
        DateOnly f => f.ToString("dd/MM/yyyy", Cultura),
        bool b => b ? "Sí" : "No",
        _ => valor.ToString() ?? string.Empty,
    };

    private static bool EsNumerica(TipoDeColumna t) => t is TipoDeColumna.Entero or TipoDeColumna.Moneda or TipoDeColumna.Decimal
        or TipoDeColumna.Porcentaje or TipoDeColumna.Cantidad or TipoDeColumna.Costo or TipoDeColumna.MonedaConCentavos;

    /// <summary>Una tabla con encabezado o bloques (2026-12-09, el informe diario de ventas) se pinta como un documento compuesto.</summary>
    private static bool EsCompuesta(TablaExportable tabla) => tabla.Encabezado.Count > 0 || tabla.Bloques.Count > 0;

    // ------------------------------------------------------------------ Excel --

    private static byte[] Excel(TablaExportable tabla)
    {
        if (EsCompuesta(tabla)) return ExcelCompuesto(tabla);
        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet(Recortar(tabla.Titulo, 31));
        hoja.Cell(1, 1).Value = tabla.Titulo;
        hoja.Cell(1, 1).Style.Font.Bold = true;
        hoja.Cell(1, 1).Style.Font.FontSize = 14;
        hoja.Cell(2, 1).Value = tabla.Subtitulo;
        hoja.Cell(2, 1).Style.Font.Italic = true;

        var fila = 4;
        var conSeccion = tabla.Filas.Any(f => f.Seccion is not null);
        var col = 1;
        if (conSeccion) hoja.Cell(fila, col++).Value = "Sección";
        foreach (var c in tabla.Columnas) hoja.Cell(fila, col++).Value = c.Nombre;
        var encabezado = hoja.Range(fila, 1, fila, col - 1);
        encabezado.Style.Font.Bold = true;
        encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2D8EA");
        fila++;

        foreach (var f in tabla.Filas)
        {
            col = 1;
            if (conSeccion) hoja.Cell(fila, col++).Value = f.Seccion ?? string.Empty;
            for (var i = 0; i < tabla.Columnas.Count; i++) Celda(hoja.Cell(fila, col++), f.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo);
            if (f.Resaltada) hoja.Range(fila, 1, fila, col - 1).Style.Font.Bold = true;
            fila++;
        }
        // 2026-11-16 (pedido del dueño): el encabezado queda fijo y con el filtro de Excel, sin los totales, para buscar y ordenar en el archivo.
        if (tabla.Filas.Count > 0)
        {
            hoja.Range(4, 1, fila - 1, (conSeccion ? 1 : 0) + tabla.Columnas.Count).SetAutoFilter();
            hoja.SheetView.FreezeRows(4);
        }
        if (tabla.Totales is { } t)
        {
            col = 1;
            if (conSeccion) hoja.Cell(fila, col++).Value = string.Empty;
            for (var i = 0; i < tabla.Columnas.Count; i++) Celda(hoja.Cell(fila, col++), t.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo);
            var rango = hoja.Range(fila, 1, fila, col - 1);
            rango.Style.Font.Bold = true;
            rango.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            fila++;
        }
        fila++;
        foreach (var nota in tabla.Notas) { hoja.Cell(fila++, 1).Value = nota; }
        hoja.Columns().AdjustToContents(4, Math.Max(5, fila));
        if (tabla.HojaPorSeccion) HojasPorSeccion(libro, tabla);
        using var ms = new MemoryStream();
        libro.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Una tabla con encabezado o bloques en una sola hoja (2026-12-09): título, subtítulo, los datos del encabezado (etiqueta y valor),
    /// la tabla principal si trae columnas, cada bloque con su título, sus columnas, sus filas, su total y sus notas, y al final las notas.
    /// Los números van como números, con el formato de su columna.
    /// </summary>
    private static byte[] ExcelCompuesto(TablaExportable tabla)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet(Recortar(tabla.Titulo, 31));
        hoja.Cell(1, 1).Value = tabla.Titulo;
        hoja.Cell(1, 1).Style.Font.Bold = true;
        hoja.Cell(1, 1).Style.Font.FontSize = 14;
        hoja.Cell(2, 1).Value = tabla.Subtitulo;
        hoja.Cell(2, 1).Style.Font.Italic = true;

        var fila = 4;
        foreach (var dato in tabla.Encabezado)
        {
            hoja.Cell(fila, 1).Value = dato.Etiqueta;
            hoja.Cell(fila, 1).Style.Font.Bold = true;
            Celda(hoja.Cell(fila, 2), dato.Valor, dato.Tipo);
            fila++;
        }
        if (tabla.Encabezado.Count > 0) fila++;
        if (tabla.Columnas.Count > 0) fila = BloqueExcel(hoja, fila, tabla, conTitulo: false);
        foreach (var bloque in tabla.Bloques) fila = BloqueExcel(hoja, fila, bloque, conTitulo: true);
        foreach (var nota in tabla.Notas) { hoja.Cell(fila++, 1).Value = nota; }
        hoja.Columns().AdjustToContents(4, Math.Max(5, fila));
        using var ms = new MemoryStream();
        libro.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Escribe un bloque desde <paramref name="fila"/> y devuelve la fila siguiente, con una en blanco de separación.</summary>
    private static int BloqueExcel(IXLWorksheet hoja, int fila, TablaExportable bloque, bool conTitulo)
    {
        if (conTitulo)
        {
            hoja.Cell(fila, 1).Value = bloque.Titulo;
            hoja.Cell(fila, 1).Style.Font.Bold = true;
            hoja.Cell(fila, 1).Style.Font.FontSize = 12;
            fila++;
        }
        for (var i = 0; i < bloque.Columnas.Count; i++) hoja.Cell(fila, i + 1).Value = bloque.Columnas[i].Nombre;
        if (bloque.Columnas.Count > 0)
        {
            var encabezado = hoja.Range(fila, 1, fila, bloque.Columnas.Count);
            encabezado.Style.Font.Bold = true;
            encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2D8EA");
        }
        fila++;
        foreach (var f in bloque.Filas)
        {
            for (var i = 0; i < bloque.Columnas.Count; i++) Celda(hoja.Cell(fila, i + 1), f.Valores.ElementAtOrDefault(i), bloque.Columnas[i].Tipo);
            if (f.Resaltada && bloque.Columnas.Count > 0) hoja.Range(fila, 1, fila, bloque.Columnas.Count).Style.Font.Bold = true;
            fila++;
        }
        if (bloque.Totales is { } t && bloque.Columnas.Count > 0)
        {
            for (var i = 0; i < bloque.Columnas.Count; i++) Celda(hoja.Cell(fila, i + 1), t.Valores.ElementAtOrDefault(i), bloque.Columnas[i].Tipo);
            var rango = hoja.Range(fila, 1, fila, bloque.Columnas.Count);
            rango.Style.Font.Bold = true;
            rango.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            fila++;
        }
        foreach (var nota in bloque.Notas)
        {
            hoja.Cell(fila, 1).Value = nota;
            hoja.Cell(fila++, 1).Style.Font.Italic = true;
        }
        return fila + 1;
    }

    /// <summary>
    /// Feature 010 (FR-012): una hoja más por sección —el fondo de cesantías— con el mismo
    /// encabezado, sólo sus filas y un subtotal de las columnas numéricas. El nombre de la hoja
    /// respeta el límite de 31 caracteres y los que Excel prohíbe; si dos secciones chocan, se numeran.
    /// </summary>
    private static void HojasPorSeccion(XLWorkbook libro, TablaExportable tabla)
    {
        var usados = new HashSet<string>(libro.Worksheets.Select(w => w.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var seccion in tabla.Filas.Where(f => f.Seccion is not null).Select(f => f.Seccion!).Distinct())
        {
            var hoja = libro.AddWorksheet(NombreDeHoja(seccion, usados));
            hoja.Cell(1, 1).Value = tabla.Titulo;
            hoja.Cell(1, 1).Style.Font.Bold = true;
            hoja.Cell(2, 1).Value = seccion;
            hoja.Cell(2, 1).Style.Font.Bold = true;
            hoja.Cell(2, 1).Style.Font.FontSize = 13;
            hoja.Cell(3, 1).Value = tabla.Subtitulo;
            hoja.Cell(3, 1).Style.Font.Italic = true;

            var fila = 5;
            for (var i = 0; i < tabla.Columnas.Count; i++) hoja.Cell(fila, i + 1).Value = tabla.Columnas[i].Nombre;
            var encabezado = hoja.Range(fila, 1, fila, tabla.Columnas.Count);
            encabezado.Style.Font.Bold = true;
            encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2D8EA");
            fila++;

            var filas = tabla.Filas.Where(f => f.Seccion == seccion).ToList();
            foreach (var f in filas)
            {
                for (var i = 0; i < tabla.Columnas.Count; i++) Celda(hoja.Cell(fila, i + 1), f.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo);
                if (f.Resaltada) hoja.Range(fila, 1, fila, tabla.Columnas.Count).Style.Font.Bold = true;
                fila++;
            }

            // Subtotal de la sección: suma de las columnas numéricas de los renglones de detalle (las
            // filas resaltadas son totales que la vista ya trae y no se vuelven a sumar).
            var detalle = filas.Where(f => !f.Resaltada).ToList();
            hoja.Cell(fila, 1).Value = $"Total {seccion}";
            for (var i = 1; i < tabla.Columnas.Count; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                if (tipo is not (TipoDeColumna.Moneda or TipoDeColumna.MonedaConCentavos or TipoDeColumna.Decimal or TipoDeColumna.Cantidad or TipoDeColumna.Costo)) continue;
                var suma = detalle.Select(f => f.Valores.ElementAtOrDefault(i)).OfType<decimal>().Sum();
                Celda(hoja.Cell(fila, i + 1), suma, tipo);
            }
            var total = hoja.Range(fila, 1, fila, tabla.Columnas.Count);
            total.Style.Font.Bold = true;
            total.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            hoja.Cell(fila + 1, 1).Value = $"{detalle.Count} renglón(es)";
            hoja.Columns().AdjustToContents(5, Math.Max(6, fila + 1));
        }
    }

    private static string NombreDeHoja(string seccion, HashSet<string> usados)
    {
        var limpio = new string(seccion.Select(c => @"\/?*[]:".Contains(c) ? ' ' : c).ToArray()).Trim();
        if (limpio.Length == 0) limpio = "Sección";
        var nombre = Recortar(limpio, 31);
        var n = 2;
        while (!usados.Add(nombre))
        {
            var sufijo = $" ({n++})";
            nombre = Recortar(limpio, 31 - sufijo.Length) + sufijo;
        }
        return nombre;
    }

    private static void Celda(IXLCell celda, object? valor, TipoDeColumna tipo)
    {
        switch (valor)
        {
            case null: celda.Value = Blank.Value; break;
            case decimal d:
                celda.Value = d;
                celda.Style.NumberFormat.Format = FormatoNumerico(tipo);
                break;
            case int i: celda.Value = i; break;
            case long l: celda.Value = l; break;
            case DateTime f:
                celda.Value = f;
                celda.Style.DateFormat.Format = tipo == TipoDeColumna.Fecha ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm";
                break;
            case DateOnly f:
                celda.Value = f.ToDateTime(TimeOnly.MinValue);
                celda.Style.DateFormat.Format = "dd/MM/yyyy";
                break;
            default: celda.Value = valor.ToString(); break;
        }
    }

    /// <summary>El formato de Excel de una celda numérica según su tipo (T157: cantidades a 4 decimales y costos a 6).</summary>
    public static string FormatoNumerico(TipoDeColumna tipo) => tipo switch
    {
        TipoDeColumna.Moneda => "#,##0",
        TipoDeColumna.MonedaConCentavos => "#,##0.00",
        TipoDeColumna.Porcentaje => @"#,##0.00 ""%""",
        TipoDeColumna.Cantidad => "#,##0.0000",
        TipoDeColumna.Costo => "#,##0.000000",
        _ => "#,##0.##",
    };

    private static string Recortar(string s, int max) => s.Length <= max ? s : s[..max];

    // ------------------------------------------------------------------- Word --

    private static byte[] Word(TablaExportable tabla)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new W.Document(new Body());
            var body = main.Document.Body!;
            body.Append(Parrafo(tabla.Titulo, negrita: true, tamano: 28));
            body.Append(Parrafo(tabla.Subtitulo, cursiva: true, tamano: 20));

            if (EsCompuesta(tabla))
            {
                if (tabla.Encabezado.Count > 0) body.Append(EncabezadoWord(tabla.Encabezado));
                if (tabla.Columnas.Count > 0) body.Append(TablaWord(tabla));
                foreach (var bloque in tabla.Bloques)
                {
                    body.Append(Parrafo(bloque.Titulo, negrita: true, tamano: 24));
                    body.Append(TablaWord(bloque));
                    foreach (var nota in bloque.Notas) body.Append(Parrafo(nota, cursiva: true, tamano: 16));
                }
            }
            else body.Append(TablaWord(tabla));
            foreach (var nota in tabla.Notas) body.Append(Parrafo(nota, tamano: 18));
            body.Append(new SectionProperties(new W.PageSize { Width = 15840, Height = 12240, Orient = PageOrientationValues.Landscape },
                new PageMargin { Top = 720, Bottom = 720, Left = 720, Right = 720 }));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    /// <summary>Los datos del encabezado como una tabla de dos columnas, etiqueta y valor, sin bordes.</summary>
    private static Table EncabezadoWord(IReadOnlyList<DatoDeEncabezado> datos)
    {
        var t = new Table(new TableProperties(new TableWidth { Type = TableWidthUnitValues.Pct, Width = "2500" }));
        foreach (var dato in datos)
            t.Append(new TableRow(CeldaWord(dato.Etiqueta, negrita: true), CeldaWord(Texto(dato.Valor, dato.Tipo), derecha: EsNumerica(dato.Tipo))));
        return t;
    }

    private static Table TablaWord(TablaExportable tabla)
    {
        var conSeccion = tabla.Filas.Any(f => f.Seccion is not null);
        var t = new Table();
        var props = new TableProperties(
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4 }, new BottomBorder { Val = BorderValues.Single, Size = 4 },
                new LeftBorder { Val = BorderValues.Single, Size = 4 }, new RightBorder { Val = BorderValues.Single, Size = 4 },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 2 }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 2 }),
            new TableWidth { Type = TableWidthUnitValues.Pct, Width = "5000" });
        t.AppendChild(props);

        var encabezado = new TableRow();
        if (conSeccion) encabezado.Append(CeldaWord("Sección", negrita: true, sombreado: true));
        foreach (var c in tabla.Columnas) encabezado.Append(CeldaWord(c.Nombre, negrita: true, sombreado: true, derecha: EsNumerica(c.Tipo)));
        t.Append(encabezado);

        foreach (var f in tabla.Filas)
        {
            var tr = new TableRow();
            if (conSeccion) tr.Append(CeldaWord(f.Seccion ?? string.Empty));
            for (var i = 0; i < tabla.Columnas.Count; i++)
                tr.Append(CeldaWord(Texto(f.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo), negrita: f.Resaltada, derecha: EsNumerica(tabla.Columnas[i].Tipo)));
            t.Append(tr);
        }
        if (tabla.Totales is { } tot)
        {
            var tr = new TableRow();
            if (conSeccion) tr.Append(CeldaWord(string.Empty, negrita: true));
            for (var i = 0; i < tabla.Columnas.Count; i++)
                tr.Append(CeldaWord(Texto(tot.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo), negrita: true, derecha: EsNumerica(tabla.Columnas[i].Tipo)));
            t.Append(tr);
        }
        return t;
    }

    private static Paragraph Parrafo(string texto, bool negrita = false, bool cursiva = false, int tamano = 22)
    {
        var rp = new RunProperties(new FontSize { Val = tamano.ToString() });
        if (negrita) rp.Append(new Bold());
        if (cursiva) rp.Append(new Italic());
        return new Paragraph(new Run(rp, new Text(texto) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static TableCell CeldaWord(string texto, bool negrita = false, bool sombreado = false, bool derecha = false)
    {
        var rp = new RunProperties(new FontSize { Val = "18" });
        if (negrita) rp.Append(new Bold());
        var pp = new ParagraphProperties(new Justification { Val = derecha ? JustificationValues.Right : JustificationValues.Left });
        var celda = new TableCell(new Paragraph(pp, new Run(rp, new Text(texto) { Space = SpaceProcessingModeValues.Preserve })));
        // tcPr va ANTES del párrafo: en otro orden Word declara el archivo dañado.
        if (sombreado) celda.InsertAt(new TableCellProperties(new Shading { Val = ShadingPatternValues.Clear, Fill = "E2D8EA" }), 0);
        return celda;
    }

    // -------------------------------------------------------------------- PDF --

    private static byte[] Pdf(TablaExportable tabla)
    {
        if (EsCompuesta(tabla)) return PdfCompuesto(tabla);
        var documento = QuestPDF.Fluent.Document.Create(c => c.Page(page =>
        {
            page.Size(tabla.Columnas.Count > 7 ? PageSizes.Letter.Landscape() : PageSizes.Letter);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(h =>
            {
                h.Item().Text(tabla.Titulo).FontSize(14).Bold();
                h.Item().Text(tabla.Subtitulo).FontSize(9).Italic();
                h.Item().PaddingBottom(6);
            });
            page.Content().Table(t => TablaPdf(t, tabla));
            page.Footer().Column(f =>
            {
                foreach (var nota in tabla.Notas) f.Item().Text(nota).FontSize(7);
                f.Item().AlignRight().Text(x => { x.Span("Página "); x.CurrentPageNumber(); x.Span(" de "); x.TotalPages(); });
            });
        }));
        return documento.GeneratePdf();
    }

    /// <summary>
    /// Una tabla con encabezado o bloques (2026-12-09, el informe diario de ventas): el encabezado en dos pares de etiqueta y valor por
    /// renglón, cada bloque con su título pegado a su tabla (<c>EnsureSpace</c>: un título no queda solo al pie de una página) y sus notas, y
    /// las notas generales al final del contenido, no en el pie: en el pie se repetirían en cada página. Horizontal si algún bloque pasa de
    /// ocho columnas.
    /// </summary>
    private static byte[] PdfCompuesto(TablaExportable tabla)
    {
        var horizontal = tabla.Bloques.Append(tabla).Any(b => b.Columnas.Count > 8);
        var documento = QuestPDF.Fluent.Document.Create(c => c.Page(page =>
        {
            page.Size(horizontal ? PageSizes.Letter.Landscape() : PageSizes.Letter);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(h =>
            {
                h.Item().Text(tabla.Titulo).FontSize(14).Bold();
                h.Item().Text(tabla.Subtitulo).FontSize(9).Italic();
                h.Item().PaddingBottom(6);
            });
            page.Content().Column(col =>
            {
                if (tabla.Encabezado.Count > 0)
                    col.Item().PaddingBottom(8).Table(t =>
                    {
                        t.ColumnsDefinition(cols => { cols.RelativeColumn(3); cols.RelativeColumn(3); cols.ConstantColumn(16); cols.RelativeColumn(3); cols.RelativeColumn(3); });
                        for (var i = 0; i < tabla.Encabezado.Count; i += 2)
                        {
                            DatoPdf(t, tabla.Encabezado[i]);
                            t.Cell();
                            if (i + 1 < tabla.Encabezado.Count) DatoPdf(t, tabla.Encabezado[i + 1]);
                            else { t.Cell(); t.Cell(); }
                        }
                    });
                if (tabla.Columnas.Count > 0) col.Item().Table(t => TablaPdf(t, tabla));
                foreach (var bloque in tabla.Bloques)
                {
                    col.Item().PaddingTop(10).EnsureSpace(70).Column(b =>
                    {
                        b.Item().PaddingBottom(3).Text(bloque.Titulo).FontSize(10).Bold();
                        b.Item().Table(t => TablaPdf(t, bloque));
                        foreach (var nota in bloque.Notas) b.Item().PaddingTop(2).Text(nota).FontSize(7).Italic();
                    });
                }
                if (tabla.Notas.Count > 0)
                    col.Item().PaddingTop(10).Column(n => { foreach (var nota in tabla.Notas) n.Item().Text(nota).FontSize(7); });
            });
            page.Footer().AlignRight().Text(x => { x.Span("Página "); x.CurrentPageNumber(); x.Span(" de "); x.TotalPages(); });
        }));
        return documento.GeneratePdf();
    }

    private static void DatoPdf(TableDescriptor t, DatoDeEncabezado dato)
    {
        t.Cell().PaddingVertical(1).Text(dato.Etiqueta).Bold();
        t.Cell().PaddingVertical(1).AlignRight(EsNumerica(dato.Tipo)).Text(Texto(dato.Valor, dato.Tipo));
    }

    /// <summary>Las columnas, el encabezado, las filas (con su sección) y el total de una tabla, dentro de un <c>Table</c> de QuestPDF.</summary>
    private static void TablaPdf(TableDescriptor t, TablaExportable tabla)
    {
        var conSeccion = tabla.Filas.Any(f => f.Seccion is not null);
        t.ColumnsDefinition(cols =>
        {
            if (conSeccion) cols.ConstantColumn(70);
            foreach (var col in tabla.Columnas) cols.RelativeColumn(EsNumerica(col.Tipo) ? 2 : col.Tipo == TipoDeColumna.Fecha ? 2 : 3);
        });
        t.Header(h =>
        {
            if (conSeccion) h.Cell().Element(Encabezado).Text("Sección");
            foreach (var col in tabla.Columnas)
                h.Cell().Element(Encabezado).AlignRight(EsNumerica(col.Tipo)).Text(col.Nombre).Bold();
        });
        string? seccionAnterior = null;
        foreach (var f in tabla.Filas)
        {
            if (conSeccion)
            {
                t.Cell().Element(CeldaPdf).Text(f.Seccion == seccionAnterior ? string.Empty : f.Seccion ?? string.Empty).Bold();
                seccionAnterior = f.Seccion;
            }
            for (var i = 0; i < tabla.Columnas.Count; i++)
            {
                var texto = Texto(f.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo);
                var celda = t.Cell().Element(CeldaPdf).AlignRight(EsNumerica(tabla.Columnas[i].Tipo));
                if (f.Resaltada) celda.Text(texto).Bold(); else celda.Text(texto);
            }
        }
        if (tabla.Totales is { } tot)
        {
            if (conSeccion) t.Cell().Element(CeldaTotal).Text(string.Empty);
            for (var i = 0; i < tabla.Columnas.Count; i++)
                t.Cell().Element(CeldaTotal).AlignRight(EsNumerica(tabla.Columnas[i].Tipo)).Text(Texto(tot.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo)).Bold();
        }
    }

    private static IContainer Encabezado(IContainer c) => c.Background("#E2D8EA").Padding(3).BorderBottom(1).BorderColor(Colors.Grey.Medium);
    private static IContainer CeldaPdf(IContainer c) => c.Padding(3).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2);
    private static IContainer CeldaTotal(IContainer c) => c.Padding(3).BorderTop(1).BorderColor(Colors.Grey.Medium);
    private static IContainer AlignRight(this IContainer c, bool derecha) => derecha ? c.AlignRight() : c;
}
