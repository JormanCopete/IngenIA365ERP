using System.Globalization;
using ClosedXML.Excel;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Common.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports.Exportadores;

/// <summary>
/// El PDF y el Excel (el Word, en <see cref="DisenoDeInformeEnWord"/>) de una tabla con encabezado o bloques (<see cref="TablaExportable.Encabezado"/>, <see cref="TablaExportable.Bloques"/>),
/// con el diseño que pidió el dueño el 2026-12-09 para el informe diario de ventas, en el morado de la marca:
/// <list type="bullet">
/// <item>el membrete de la cooperativa (nombre y NIT) y el título, centrados;</item>
/// <item>el resumen enmarcado entre dos líneas, los textos (fecha y filtros) a la izquierda y las cifras a la derecha, y el dato destacado (el
/// neto) en negrita;</item>
/// <item>cada bloque con su título en mayúsculas, el encabezado de la tabla en una banda de color con letra blanca, cuadrícula completa, los
/// renglones resaltados («Diferencia con…») en ámbar y los totales sombreados;</item>
/// <item>los pesos con «$», las tablas de pocas columnas más angostas y centradas, y en el pie la ubicación en el menú, la página y la hora
/// en que se generó.</item>
/// <item>desde el 2026-12-17, si el informe los trae: el logotipo al lado del membrete, el ancho de cada columna, la orientación de la hoja y un
/// texto de cierre en un recuadro (el estado de cuenta de una persona).</item>
/// <item>desde el 2026-12-21, con <see cref="TablaExportable.Gerencial"/> (los informes contables, tablas largas): cada sección como título de grupo,
/// los subtotales en el tono de la marca, sólo líneas horizontales, las columnas del ancho de lo que llevan y, en Excel, la tabla en su hoja
/// con filtro y encabezado fijo y el resumen en otra.</item>
/// </list>
/// Las tablas sin encabezado ni bloques no pasan por aquí: siguen con <see cref="ExportadorDeTablas"/> como siempre. (nuevo)
/// </summary>
internal static class DisenoDeInformeCompuesto
{
    private static readonly CultureInfo Cultura = FormatoDelProducto.Cultura;

    /// <summary>El color de marca (<c>--morado-700</c> en tokens.css).</summary>
    internal const string Morado = "#4A1C63";
    /// <summary>La fila de totales (<c>--morado-100</c>).</summary>
    internal const string FondoTotal = "#E2D8EA";
    /// <summary>Un renglón resaltado: algo que no cuadra y hay que revisar.</summary>
    internal const string FondoResaltado = "#FFF1D6";
    /// <summary>Feature 037: el fondo de un grupo interior de un informe agrupado (más claro que el de los totales).</summary>
    internal const string FondoDeGrupo = "#F3EEF6";
    internal const string Linea = "#C9BFD3";
    internal const string TextoTenue = "#5A5A5A";
    /// <summary>El recuadro del texto de cierre.</summary>
    internal const string FondoTexto = "#F6F2F9";

    /// <summary>Las tablas de hasta estas columnas van más angostas y centradas.</summary>
    private const int ColumnasDeTablaAngosta = 4;
    private const float Margen = 36;

    /// <summary>
    /// Reparte los datos del encabezado en dos columnas: los textos (fecha, filtros) a la izquierda y las cifras a la derecha. Si todos son de
    /// una sola clase, la mitad en cada una.
    /// </summary>
    internal static (IReadOnlyList<DatoDeEncabezado> Izquierda, IReadOnlyList<DatoDeEncabezado> Derecha) DosColumnas(IReadOnlyList<DatoDeEncabezado> datos)
    {
        var textos = datos.Where(d => !ExportadorDeTablas.EsNumerica(d.Tipo)).ToList();
        var cifras = datos.Where(d => ExportadorDeTablas.EsNumerica(d.Tipo)).ToList();
        if (textos.Count > 0 && cifras.Count > 0) return (textos, cifras);
        var mitad = (datos.Count + 1) / 2;
        return (datos.Take(mitad).ToList(), datos.Skip(mitad).ToList());
    }

    /// <summary>El texto de un valor como va en el PDF: el de siempre, con «$» delante en los pesos con centavos.</summary>
    internal static string Texto(object? valor, TipoDeColumna tipo) =>
        tipo == TipoDeColumna.MonedaConCentavos && valor is decimal ? "$ " + ExportadorDeTablas.Texto(valor, tipo) : ExportadorDeTablas.Texto(valor, tipo);

    /// <summary>«IngenIA365ERP · Ventas › Informes de ventas › Informe diario de ventas».</summary>
    internal static string PieIzquierdo(TablaExportable tabla) =>
        "IngenIA365ERP · " + (string.IsNullOrWhiteSpace(tabla.Ubicacion) ? tabla.Titulo : $"{tabla.Ubicacion} › {tabla.Titulo}");

    // ------------------------------------------------------------------------------------------------------------- PDF --

    /// <summary>La hoja pedida; si no se pidió, acostada cuando alguna tabla pasa de ocho columnas.</summary>
    internal static bool EsHorizontal(TablaExportable tabla) => tabla.Horizontal ?? tabla.Bloques.Append(tabla).Any(b => b.Columnas.Count > 8);

    public static byte[] Pdf(TablaExportable tabla)
    {
        var horizontal = EsHorizontal(tabla);
        var tamano = horizontal ? PageSizes.Letter.Landscape() : PageSizes.Letter;
        var ancho = tamano.Width - 2 * Margen;
        var documento = Document.Create(c => c.Page(page =>
        {
            page.Size(tamano);
            page.MarginHorizontal(Margen);
            page.MarginVertical(28);
            page.DefaultTextStyle(x => x.FontSize(8));

            page.Header().Column(h =>
            {
                h.Item().ShowOnce().PaddingBottom(8).Column(primera => MembretePdf(primera, tabla));
                h.Item().SkipOnce().PaddingBottom(8).BorderBottom(0.5f).BorderColor(Linea).PaddingBottom(3).Row(r =>
                {
                    r.RelativeItem().Text(x =>
                    {
                        if (tabla.Membrete is { } m) x.Span(m.Nombre + " · ").Bold().FontColor(Morado);
                        x.Span(tabla.Titulo).Bold();
                    });
                    r.AutoItem().Text(tabla.Subtitulo).FontColor(TextoTenue);
                });
            });

            page.Content().Column(col =>
            {
                if (tabla.Encabezado.Count > 0) col.Item().PaddingBottom(4).Element(e => ResumenPdf(e, tabla.Encabezado));
                if (tabla.Columnas.Count > 0) 
                {
                    if (tabla.Gerencial) TablaGerencialPdf(col.Item().PaddingTop(8), tabla, ancho);
                    else col.Item().PaddingTop(8).Table(t => TablaPdf(t, tabla));
                }
                foreach (var bloque in tabla.Bloques)
                {
                    col.Item().PaddingTop(12).EnsureSpace(80).Column(b =>
                    {
                        b.Item().PaddingBottom(4).Text(bloque.Titulo.ToUpper(Cultura)).FontSize(10.5f).Bold().FontColor(Morado);
                        var lugar = bloque.Columnas.Count <= ColumnasDeTablaAngosta ? b.Item().AlignCenter().MaxWidth(ancho * 0.72f) : b.Item();
                        // Con anchos propios la tabla va medida al milímetro: media letra menos, para que ningún valor se parta.
                        if (bloque.Columnas.Any(x => x.Ancho is not null)) lugar = lugar.DefaultTextStyle(x => x.FontSize(7.5f));
                        lugar.Table(t => TablaPdf(t, bloque));
                        foreach (var nota in bloque.Notas) b.Item().PaddingTop(2).Text(nota).FontSize(7.5f).Italic().FontColor(TextoTenue);
                    });
                }
                if (tabla.Notas.Count > 0)
                    col.Item().PaddingTop(12).Column(n =>
                    {
                        foreach (var nota in tabla.Notas) n.Item().Text(nota).FontSize(7.5f).Italic().FontColor(TextoTenue);
                    });
                if (tabla.TextoFinal is { } texto)
                    col.Item().PaddingTop(14).BorderLeft(3).BorderColor(Morado).Background(FondoTexto).PaddingVertical(7).PaddingHorizontal(10)
                        .Text(texto).FontSize(9);
            });

            page.Footer().PaddingTop(4).BorderTop(0.5f).BorderColor(Linea).PaddingTop(3).Row(r =>
            {
                r.RelativeItem().Text(PieIzquierdo(tabla)).FontSize(7).FontColor(TextoTenue);
                r.AutoItem().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontSize(7).FontColor(TextoTenue));
                    x.Span("Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                    if (tabla.GeneradoEl is { } generado) x.Span($" · Generado el {generado.ToString("dd/MM/yyyy HH:mm", Cultura)}");
                });
            });
        }));
        return documento.WithMetadata(new DocumentMetadata
        {
            Title = tabla.Titulo, Subject = tabla.Titulo, Author = tabla.Membrete?.Nombre ?? "IngenIA365ERP", Creator = "IngenIA365ERP", Producer = "IngenIA365ERP",
        }).GeneratePdf();
    }

    /// <summary>El nombre y el NIT de la cooperativa, el título en mayúsculas y el subtítulo, centrados. Sin membrete, el título hace de cabeza.</summary>
    private static void MembretePdf(ColumnDescriptor c, TablaExportable tabla)
    {
        if (LogotipoDeInforme.Leer(tabla.Membrete?.Logotipo) is not { } logo) { TitularesPdf(c, tabla); return; }
        // El logotipo a la izquierda y el mismo ancho vacío a la derecha: el nombre queda centrado en la hoja.
        c.Item().Row(r =>
        {
            r.ConstantItem(96).Height(56).AlignMiddle().Image(logo.Bytes).FitArea();
            r.RelativeItem().AlignMiddle().Column(t => TitularesPdf(t, tabla));
            r.ConstantItem(96);
        });
    }

    private static void TitularesPdf(ColumnDescriptor c, TablaExportable tabla)
    {
        if (tabla.Membrete is { } m)
        {
            c.Item().AlignCenter().Text(m.Nombre.ToUpper(Cultura)).FontSize(16).Bold().FontColor(Morado);
            if (!string.IsNullOrWhiteSpace(m.Nit)) c.Item().AlignCenter().Text($"NIT {m.Nit}").FontSize(9);
            c.Item().PaddingTop(2).AlignCenter().Text(tabla.Titulo.ToUpper(Cultura)).FontSize(10.5f).Bold();
        }
        else c.Item().AlignCenter().Text(tabla.Titulo.ToUpper(Cultura)).FontSize(15).Bold().FontColor(Morado);
        if (!string.IsNullOrWhiteSpace(tabla.Subtitulo)) c.Item().AlignCenter().Text(tabla.Subtitulo).FontSize(8.5f).FontColor(TextoTenue);
    }

    /// <summary>El resumen entre dos líneas de color: textos a la izquierda, cifras a la derecha.</summary>
    private static void ResumenPdf(IContainer contenedor, IReadOnlyList<DatoDeEncabezado> datos)
    {
        var (izquierda, derecha) = DosColumnas(datos);
        // Un nombre o un correo largo pide más lugar que su etiqueta.
        var conValorLargo = izquierda.Any(d => d.Valor is string { Length: > 24 });
        contenedor.BorderTop(1).BorderBottom(1).BorderColor(Morado).PaddingVertical(4).Row(r =>
        {
            r.RelativeItem().Column(c => { foreach (var d in izquierda) DatoPdf(c.Item(), d, conValorLargo); });
            r.ConstantItem(28);
            r.RelativeItem().Column(c => { foreach (var d in derecha) DatoPdf(c.Item(), d, conValorLargo: false); });
        });
    }

    private static void DatoPdf(IContainer item, DatoDeEncabezado dato, bool conValorLargo)
    {
        var numerico = ExportadorDeTablas.EsNumerica(dato.Tipo);
        var renglon = dato.Destacado ? item.PaddingTop(2).BorderTop(0.5f).BorderColor(Linea).PaddingTop(2) : item.PaddingVertical(1.2f);
        renglon.Row(r =>
        {
            var etiqueta = r.RelativeItem(conValorLargo ? 1.6f : 5).Text(dato.Etiqueta).Bold().FontColor(Morado);
            var valor = (numerico ? r.RelativeItem(4).AlignRight() : r.RelativeItem(4)).Text(Texto(dato.Valor, dato.Tipo));
            if (dato.Destacado)
            {
                etiqueta.FontSize(9.5f);
                valor.FontSize(10).Bold();
            }
            else valor.FontSize(8.5f);
        });
    }

    /// <summary>El ancho relativo de una columna: el que trae o, sin él, el que le toca por su tipo.</summary>
    internal static float AnchoDe(ColumnaExportable col) =>
        col.Ancho ?? (col.Tipo == TipoDeColumna.MontoContable ? 3 : ExportadorDeTablas.EsNumerica(col.Tipo) || col.Tipo == TipoDeColumna.Fecha ? 2 : 3);

    /// <summary>Una tabla: encabezado en banda de color, cuadrícula completa, renglones resaltados en ámbar y totales sombreados.</summary>
    private static void TablaPdf(TableDescriptor t, TablaExportable tabla)
    {
        var conSeccion = tabla.Filas.Any(f => f.Seccion is not null);
        t.ColumnsDefinition(cols =>
        {
            if (conSeccion) cols.RelativeColumn(2);
            foreach (var col in tabla.Columnas) cols.RelativeColumn(AnchoDe(col));
        });
        t.Header(h =>
        {
            if (conSeccion) h.Cell().Element(CeldaDeEncabezado).Text("Sección").Bold().FontColor(Colors.White);
            foreach (var col in tabla.Columnas)
            {
                var celda = h.Cell().Element(CeldaDeEncabezado);
                (ExportadorDeTablas.EsNumerica(col.Tipo) ? celda.AlignCenter() : celda).Text(col.Nombre).Bold().FontColor(Colors.White);
            }
        });
        string? seccionAnterior = null;
        foreach (var f in tabla.Filas)
        {
            if (conSeccion)
            {
                t.Cell().Element(f.Resaltada ? CeldaResaltada : Celda).Text(f.Seccion == seccionAnterior ? string.Empty : f.Seccion ?? string.Empty).Bold();
                seccionAnterior = f.Seccion;
            }
            // Feature 037: un grupo va sombreado y en negrita, y la primera columna se sangra según el nivel de la fila.
            var negrita = f.Resaltada || f.Clase != ClaseDeFila.Detalle;
            Func<IContainer, IContainer> estilo = f.Resaltada || f.Clase == ClaseDeFila.Subtotal ? CeldaResaltada
                : f.Clase == ClaseDeFila.Grupo ? (f.Nivel == 0 ? CeldaTotal : CeldaDeGrupo) : Celda;
            for (var i = 0; i < tabla.Columnas.Count; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                var celda = t.Cell().Element(estilo);
                if (i == 0 && f.Nivel > 0) celda = celda.PaddingLeft(8 * f.Nivel);
                var texto = (ExportadorDeTablas.EsNumerica(tipo) ? celda.AlignRight() : celda).Text(Texto(f.Valores.ElementAtOrDefault(i), tipo));
                if (negrita) texto.Bold();
            }
        }
        if (tabla.Totales is { } tot)
        {
            if (conSeccion) t.Cell().Element(CeldaTotal).Text(string.Empty);
            for (var i = 0; i < tabla.Columnas.Count; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                var celda = t.Cell().Element(CeldaTotal);
                (ExportadorDeTablas.EsNumerica(tipo) ? celda.AlignRight() : celda).Text(Texto(tot.Valores.ElementAtOrDefault(i), tipo)).Bold();
            }
        }
    }

    /// <summary>
    /// Cuántas letras ocupa cada columna de un informe gerencial: un número o una fecha nunca se parte; un texto largo pasa al renglón de abajo.
    /// Con esto el PDF y el Word reparten el ancho de la hoja.
    /// </summary>
    internal static float[] LetrasPorColumna(TablaExportable tabla) => tabla.Columnas.Select((c, i) =>
    {
        var largo = tabla.Filas.Select(f => f.Valores.ElementAtOrDefault(i)).Append(tabla.Totales?.Valores.ElementAtOrDefault(i))
            .Max(v => (int?)Texto(v, c.Tipo).Length) ?? 0;
        var titulo = c.Nombre.Split(' ').Max(p => p.Length);
        var deUnRenglon = ExportadorDeTablas.EsNumerica(c.Tipo) || c.Tipo == TipoDeColumna.Fecha;
        return (float)Math.Max(titulo + 1, deUnRenglon ? largo : Math.Clamp(largo, 4, 34)) + 2;
    }).ToArray();

    /// <summary>La letra (en puntos) con que caben esas columnas en ese ancho: entre 5,5 y 8.</summary>
    internal static float LetraQueCabe(float[] letras, float ancho) => Math.Clamp(ancho / (letras.Sum() * 0.56f), 5.5f, 8f);

    /// <summary>El fondo de un renglón de un informe gerencial: los subtotales en el tono de la marca; un «algo no cuadra» no se resalta así.</summary>
    internal static string? FondoGerencial(FilaExportable f) =>
        f.Resaltada || f.Clase == ClaseDeFila.Subtotal || (f.Clase == ClaseDeFila.Grupo && f.Nivel == 0) ? FondoTotal : f.Clase == ClaseDeFila.Grupo ? FondoDeGrupo : null;

    private static void TablaGerencialPdf(IContainer lugar, TablaExportable tabla, float ancho)
    {
        var letras = LetrasPorColumna(tabla);
        var n = (uint)letras.Length;
        lugar.DefaultTextStyle(x => x.FontSize(LetraQueCabe(letras, ancho))).Table(t =>
        {
            t.ColumnsDefinition(cols => { foreach (var l in letras) cols.RelativeColumn(l); });
            t.Header(h =>
            {
                foreach (var col in tabla.Columnas)
                {
                    var celda = h.Cell().Element(CeldaDeEncabezado);
                    (ExportadorDeTablas.EsNumerica(col.Tipo) ? celda.AlignRight() : celda).Text(col.Nombre).Bold().FontColor(Colors.White);
                }
            });
            string? seccion = null;
            foreach (var f in tabla.Filas)
            {
                if (f.Seccion is not null && f.Seccion != seccion)
                    t.Cell().ColumnSpan(n).Background(FondoDeGrupo).BorderBottom(0.75f).BorderColor(Morado).PaddingTop(5).PaddingBottom(2.5f).PaddingHorizontal(4)
                        .Text(f.Seccion).Bold().FontColor(Morado);
                seccion = f.Seccion;
                Renglon(t, f, f.Resaltada || f.Clase != ClaseDeFila.Detalle, FondoGerencial(f));
            }
            if (tabla.Totales is { } tot) Renglon(t, tot, true, FondoTotal);
        });

        void Renglon(TableDescriptor t, FilaExportable f, bool negrita, string? fondo)
        {
            for (var i = 0; i < letras.Length; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                IContainer celda = t.Cell();
                if (fondo is not null) celda = celda.Background(fondo);
                celda = celda.BorderBottom(0.5f).BorderColor(Linea).PaddingVertical(2.5f).PaddingLeft(4 + (i == 0 ? 8 * f.Nivel : 0)).PaddingRight(4).AlignMiddle();
                var texto = (ExportadorDeTablas.EsNumerica(tipo) ? celda.AlignRight() : celda).Text(Texto(f.Valores.ElementAtOrDefault(i), tipo));
                if (negrita) texto.Bold();
            }
        }
    }

    private static IContainer CeldaDeEncabezado(IContainer c) =>
        c.Background(Morado).Border(0.5f).BorderColor(Morado).PaddingVertical(3).PaddingHorizontal(4).AlignMiddle();

    private static IContainer Celda(IContainer c) => c.Border(0.5f).BorderColor(Linea).PaddingVertical(2.5f).PaddingHorizontal(4).AlignMiddle();

    private static IContainer CeldaResaltada(IContainer c) => Celda(c.Background(FondoResaltado));

    private static IContainer CeldaTotal(IContainer c) => Celda(c.Background(FondoTotal));

    /// <summary>Feature 037: el grupo de un nivel interior, más claro que el de arriba.</summary>
    private static IContainer CeldaDeGrupo(IContainer c) => Celda(c.Background(FondoDeGrupo));

    // ----------------------------------------------------------------------------------------------------------- Excel --

    /// <summary>
    /// Una sola hoja con el mismo diseño: el membrete y el título centrados sobre el ancho de las tablas, el resumen (etiqueta en color y
    /// valor), y cada bloque con su título, el encabezado en banda de color, la cuadrícula, los renglones resaltados y los totales sombreados.
    /// Los números van como números, con el formato de su columna (los pesos con «$»).
    /// </summary>
    public static byte[] Excel(TablaExportable tabla)
    {
        using var libro = new XLWorkbook();
        if (tabla.Gerencial && tabla.Columnas.Count > 0)
        {
            TablaGerencialExcel(libro.AddWorksheet(NombreDeHoja(tabla.Titulo)), tabla);
            HojaCompuesta(libro.AddWorksheet("Resumen"), tabla with { Columnas = [], Filas = [], Totales = null });
        }
        else HojaCompuesta(libro.AddWorksheet(ExportadorDeTablas.Recortar(tabla.Titulo, 31)), tabla);
        using var ms = new MemoryStream();
        libro.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>El título sin lo que Excel no admite en el nombre de una hoja.</summary>
    private static string NombreDeHoja(string titulo)
    {
        var limpio = new string(titulo.Select(c => @"\/?*[]:".Contains(c) ? ' ' : c).ToArray()).Trim().Trim('\'');
        return limpio.Length == 0 || limpio.Equals("Resumen", StringComparison.OrdinalIgnoreCase) ? "Informe" : ExportadorDeTablas.Recortar(limpio, 31).Trim();
    }

    /// <summary>
    /// 2026-12-21: la tabla larga en su propia hoja, lista para trabajar: arriba el membrete y el título, el encabezado fijo al bajar y con filtro, la
    /// sección como una columna más (un título de grupo rompería el filtro) y los totales por fuera del filtro.
    /// </summary>
    private static void TablaGerencialExcel(IXLWorksheet hoja, TablaExportable tabla)
    {
        hoja.ShowGridLines = false;
        var corre = tabla.Filas.Any(f => f.Seccion is not null) ? 1 : 0;
        var n = tabla.Columnas.Count + corre;
        var fila = 1;
        void Arriba(string? texto, double tamano, bool negrita, string? color)
        {
            if (string.IsNullOrWhiteSpace(texto)) return;
            var celda = hoja.Cell(fila++, 1);
            celda.SetValue(texto);
            celda.Style.Font.FontSize = tamano;
            celda.Style.Font.Bold = negrita;
            if (color is not null) celda.Style.Font.FontColor = XLColor.FromHtml(color);
        }
        if (tabla.Membrete is { } m) Arriba(m.Nombre.ToUpper(Cultura) + (string.IsNullOrWhiteSpace(m.Nit) ? string.Empty : $" · NIT {m.Nit}"), 13, true, Morado);
        Arriba(tabla.Titulo.ToUpper(Cultura), 12, true, null);
        Arriba(tabla.Subtitulo, 10, false, TextoTenue);
        fila++;

        var primera = fila;
        if (corre == 1) hoja.Cell(fila, 1).Value = "Sección";
        for (var i = 0; i < tabla.Columnas.Count; i++)
        {
            var celda = hoja.Cell(fila, i + 1 + corre);
            celda.SetValue(tabla.Columnas[i].Nombre);
            if (ExportadorDeTablas.EsNumerica(tabla.Columnas[i].Tipo)) celda.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }
        var encabezado = hoja.Range(fila, 1, fila, n);
        encabezado.Style.Font.Bold = true;
        encabezado.Style.Font.FontColor = XLColor.White;
        encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml(Morado);
        hoja.SheetView.FreezeRows(fila++);

        void Renglon(FilaExportable f, bool negrita, string? fondo)
        {
            if (corre == 1 && f.Seccion is { } s) hoja.Cell(fila, 1).SetValue(s);
            for (var i = 0; i < tabla.Columnas.Count; i++) ExportadorDeTablas.Celda(hoja.Cell(fila, i + 1 + corre), f.Valores.ElementAtOrDefault(i), tabla.Columnas[i].Tipo);
            if (f.Nivel > 0) hoja.Cell(fila, 1 + corre).Style.Alignment.Indent = Math.Min(f.Nivel * 2, 15);
            if (negrita || fondo is not null)
            {
                var renglon = hoja.Range(fila, 1, fila, n);
                renglon.Style.Font.Bold = negrita;
                if (fondo is not null) renglon.Style.Fill.BackgroundColor = XLColor.FromHtml(fondo);
            }
            fila++;
        }
        foreach (var f in tabla.Filas) Renglon(f, f.Resaltada || f.Clase != ClaseDeFila.Detalle, FondoGerencial(f));
        if (tabla.Filas.Count > 0) hoja.Range(primera, 1, fila - 1, n).SetAutoFilter();
        if (tabla.Totales is { } tot) Renglon(tot, true, FondoTotal);

        var entera = hoja.Range(primera, 1, fila - 1, n);
        entera.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        entera.Style.Border.InsideBorderColor = XLColor.FromHtml(Linea);
        entera.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        entera.Style.Border.OutsideBorderColor = XLColor.FromHtml(Linea);

        hoja.Columns(1, n).AdjustToContents(primera, fila - 1);
        foreach (var columna in hoja.Columns(1, n)) columna.Width = Math.Clamp(columna.Width + 2, 9, 60);
        hoja.PageSetup.PaperSize = XLPaperSize.LetterPaper;
        hoja.PageSetup.PageOrientation = EsHorizontal(tabla) ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        hoja.PageSetup.FitToPages(1, 0);
        hoja.PageSetup.SetRowsToRepeatAtTop(primera, primera);
    }

    private static void HojaCompuesta(IXLWorksheet hoja, TablaExportable tabla)
    {
        hoja.ShowGridLines = false;
        var columnas = Math.Max(2, tabla.Bloques.Append(tabla).Max(b => b.Columnas.Count));

        var fila = 1;
        if (tabla.Membrete is { } m)
        {
            Titular(hoja, fila++, columnas, m.Nombre.ToUpper(Cultura), 14, negrita: true, color: Morado);
            if (!string.IsNullOrWhiteSpace(m.Nit)) Titular(hoja, fila++, columnas, $"NIT {m.Nit}", 10);
        }
        Titular(hoja, fila++, columnas, tabla.Titulo.ToUpper(Cultura), tabla.Membrete is null ? 14 : 12, negrita: true,
            color: tabla.Membrete is null ? Morado : null);
        if (!string.IsNullOrWhiteSpace(tabla.Subtitulo)) Titular(hoja, fila++, columnas, tabla.Subtitulo, 10, color: TextoTenue);
        fila++;

        if (tabla.Encabezado.Count > 0)
        {
            var primera = fila;
            foreach (var dato in tabla.Encabezado)
            {
                var etiqueta = hoja.Cell(fila, 1);
                etiqueta.Value = dato.Etiqueta;
                etiqueta.Style.Font.Bold = true;
                etiqueta.Style.Font.FontColor = XLColor.FromHtml(Morado);
                var valor = hoja.Cell(fila, 2);
                ExportadorDeTablas.Celda(valor, dato.Valor, dato.Tipo);
                if (ExportadorDeTablas.EsNumerica(dato.Tipo)) valor.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                if (dato.Destacado)
                {
                    hoja.Range(fila, 1, fila, 2).Style.Font.Bold = true;
                    hoja.Range(fila, 1, fila, 2).Style.Font.FontSize = 12;
                }
                fila++;
            }
            var resumen = hoja.Range(primera, 1, fila - 1, 2);
            resumen.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            resumen.Style.Border.TopBorderColor = XLColor.FromHtml(Morado);
            resumen.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            resumen.Style.Border.BottomBorderColor = XLColor.FromHtml(Morado);
            hoja.Range(primera + 1, 1, fila - 1, 2).Style.Border.TopBorder = XLBorderStyleValues.None;
            hoja.Range(primera, 1, fila - 2, 2).Style.Border.BottomBorder = XLBorderStyleValues.None;
            fila++;
        }

        if (tabla.Columnas.Count > 0) fila = BloqueExcel(hoja, fila, tabla, conTitulo: false);
        foreach (var bloque in tabla.Bloques) fila = BloqueExcel(hoja, fila, bloque, conTitulo: true);
        foreach (var nota in tabla.Notas) Nota(hoja, fila++, columnas, nota);

        hoja.Columns(1, columnas).AdjustToContents();
        foreach (var columna in hoja.Columns(1, columnas)) columna.Width = Math.Clamp(columna.Width, 12, 45);
        if (tabla.TextoFinal is { } texto) TextoDeCierre(hoja, fila + 1, columnas, texto);
        if (LogotipoDeInforme.Leer(tabla.Membrete?.Logotipo) is { } logo) LogotipoExcel(hoja, logo);
        hoja.PageSetup.PaperSize = XLPaperSize.LetterPaper;
        hoja.PageSetup.PageOrientation = columnas > 8 ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        hoja.PageSetup.FitToPages(1, 0);
    }

    /// <summary>
    /// Una nota en cursiva, combinada sobre el ancho de su tabla: ClosedXML no mide las celdas combinadas al ajustar el ancho, así una nota
    /// larga no ensancha la primera columna.
    /// </summary>
    private static void Nota(IXLWorksheet hoja, int fila, int columnas, string texto)
    {
        hoja.Range(fila, 1, fila, Math.Max(2, columnas)).Merge();
        var celda = hoja.Cell(fila, 1);
        celda.Value = texto;
        celda.Style.Font.Italic = true;
        celda.Style.Font.FontColor = XLColor.FromHtml(TextoTenue);
    }

    /// <summary>El texto de cierre, combinado sobre el ancho de las tablas. Excel no ajusta el alto de una celda combinada: se calcula aquí.</summary>
    private static void TextoDeCierre(IXLWorksheet hoja, int fila, int columnas, string texto)
    {
        var rango = hoja.Range(fila, 1, fila, columnas);
        rango.Merge();
        rango.Style.Fill.BackgroundColor = XLColor.FromHtml(FondoTexto);
        rango.Style.Alignment.WrapText = true;
        rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        rango.Style.Border.LeftBorder = XLBorderStyleValues.Thick;
        rango.Style.Border.LeftBorderColor = XLColor.FromHtml(Morado);
        // Como texto: un «=…» escrito por el usuario no es una fórmula.
        hoja.Cell(fila, 1).SetValue(texto);
        var ancho = Math.Max(20d, hoja.Columns(1, columnas).Sum(c => c.Width) * 0.95);
        var renglones = texto.Split('\n').Sum(r => Math.Max(1, (int)Math.Ceiling(r.Length / ancho)));
        hoja.Row(fila).Height = Math.Min(400, 15.5 * renglones + 4);
    }

    /// <summary>El logotipo arriba a la izquierda, dentro del alto de los renglones del membrete.</summary>
    private static void LogotipoExcel(IXLWorksheet hoja, LogotipoDeInforme logo)
    {
        using var imagen = new MemoryStream(logo.Bytes);
        var (ancho, alto) = logo.Encajar(110, 60);
        hoja.AddPicture(imagen).MoveTo(hoja.Cell(1, 1), 4, 4).WithSize(ancho, alto);
    }

    /// <summary>Un renglón de título centrado sobre el ancho de las tablas.</summary>
    private static void Titular(IXLWorksheet hoja, int fila, int columnas, string texto, double tamano, bool negrita = false, string? color = null)
    {
        var rango = hoja.Range(fila, 1, fila, columnas);
        rango.Merge();
        var celda = hoja.Cell(fila, 1);
        celda.Value = texto;
        celda.Style.Font.FontSize = tamano;
        celda.Style.Font.Bold = negrita;
        if (color is not null) celda.Style.Font.FontColor = XLColor.FromHtml(color);
        rango.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }

    /// <summary>Escribe un bloque desde <paramref name="fila"/> y devuelve la fila siguiente, con una en blanco de separación.</summary>
    private static int BloqueExcel(IXLWorksheet hoja, int fila, TablaExportable bloque, bool conTitulo)
    {
        if (conTitulo)
        {
            hoja.Range(fila, 1, fila, Math.Max(2, bloque.Columnas.Count)).Merge();
            var titulo = hoja.Cell(fila++, 1);
            titulo.Value = bloque.Titulo.ToUpper(Cultura);
            titulo.Style.Font.Bold = true;
            titulo.Style.Font.FontSize = 12;
            titulo.Style.Font.FontColor = XLColor.FromHtml(Morado);
        }
        var n = bloque.Columnas.Count;
        if (n == 0) return fila + 1;

        var primera = fila;
        for (var i = 0; i < n; i++)
        {
            var celda = hoja.Cell(fila, i + 1);
            celda.Value = bloque.Columnas[i].Nombre;
            celda.Style.Alignment.Horizontal = ExportadorDeTablas.EsNumerica(bloque.Columnas[i].Tipo)
                ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left;
        }
        var encabezado = hoja.Range(fila, 1, fila, n);
        encabezado.Style.Font.Bold = true;
        encabezado.Style.Font.FontColor = XLColor.White;
        encabezado.Style.Fill.BackgroundColor = XLColor.FromHtml(Morado);
        fila++;

        // Feature 037: con niveles, las filas quedan plegables (el grupo arriba de lo suyo), sangradas y los grupos sombreados.
        var conNiveles = bloque.Filas.Any(f => f.Nivel > 0 || f.Clase != ClaseDeFila.Detalle);
        if (conNiveles) hoja.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
        foreach (var f in bloque.Filas)
        {
            for (var i = 0; i < n; i++) ExportadorDeTablas.Celda(hoja.Cell(fila, i + 1), f.Valores.ElementAtOrDefault(i), bloque.Columnas[i].Tipo);
            if (f.Resaltada || f.Clase == ClaseDeFila.Subtotal)
            {
                var resaltada = hoja.Range(fila, 1, fila, n);
                resaltada.Style.Font.Bold = true;
                resaltada.Style.Fill.BackgroundColor = XLColor.FromHtml(FondoResaltado);
            }
            else if (f.Clase == ClaseDeFila.Grupo)
            {
                var grupo = hoja.Range(fila, 1, fila, n);
                grupo.Style.Font.Bold = true;
                grupo.Style.Fill.BackgroundColor = XLColor.FromHtml(f.Nivel == 0 ? FondoTotal : FondoDeGrupo);
            }
            if (conNiveles)
            {
                if (f.Nivel > 0) hoja.Cell(fila, 1).Style.Alignment.Indent = Math.Min(f.Nivel * 2, 15);
                var nivel = Math.Min(f.Nivel, 7);
                if (nivel > 0) hoja.Row(fila).OutlineLevel = nivel;
            }
            fila++;
        }
        if (bloque.Totales is { } t)
        {
            for (var i = 0; i < n; i++) ExportadorDeTablas.Celda(hoja.Cell(fila, i + 1), t.Valores.ElementAtOrDefault(i), bloque.Columnas[i].Tipo);
            var total = hoja.Range(fila, 1, fila, n);
            total.Style.Font.Bold = true;
            total.Style.Fill.BackgroundColor = XLColor.FromHtml(FondoTotal);
            fila++;
        }

        var tablaEntera = hoja.Range(primera, 1, fila - 1, n);
        tablaEntera.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tablaEntera.Style.Border.OutsideBorderColor = XLColor.FromHtml(Linea);
        tablaEntera.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tablaEntera.Style.Border.InsideBorderColor = XLColor.FromHtml(Linea);

        foreach (var nota in bloque.Notas) Nota(hoja, fila++, n, nota);
        return fila + 1;
    }
}
