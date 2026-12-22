using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Common.Text;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace IngenIA365ERP.API.Reports.Exportadores;

/// <summary>
/// 2026-12-17 (pedido del dueño): el Word de un informe con encabezado o bloques, con el mismo diseño del PDF (<see cref="DisenoDeInformeCompuesto"/>):
/// membrete con logotipo, el resumen entre dos líneas con el dato destacado, cada bloque con su banda de color, los renglones resaltados, los totales
/// sombreados, el texto de cierre y el pie con la página. Son tablas y párrafos normales: el documento se puede corregir a mano. (nuevo)
/// </summary>
internal static class DisenoDeInformeEnWord
{
    private static readonly CultureInfo Cultura = FormatoDelProducto.Cultura;
    private const string Blanco = "FFFFFF";

    // Todo en vigésimos de punto (1440 = una pulgada): la carta y las márgenes del PDF.
    private const int LadoCorto = 12240, LadoLargo = 15840, MargenLateral = 720, MargenVertical = 560;

    public static byte[] Generar(TablaExportable tabla)
    {
        var horizontal = DisenoDeInformeCompuesto.EsHorizontal(tabla);
        var ancho = (horizontal ? LadoLargo : LadoCorto) - 2 * MargenLateral;
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var principal = doc.AddMainDocumentPart();
            var cuerpo = new Body();
            principal.Document = new Document(cuerpo);
            // La letra de lo que no dice la suya (las marcas de párrafo vacías y los campos de página): pequeña, para que no abra los renglones.
            principal.AddNewPart<StyleDefinitionsPart>().Styles = new Styles(new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri" },
                    new FontSize { Val = "14" })),
                new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { Before = "0", After = "0" }))));

            Membrete(principal, cuerpo, tabla, ancho);
            if (tabla.Encabezado.Count > 0) cuerpo.Append(Resumen(tabla.Encabezado, ancho), Espacio());
            if (tabla.Columnas.Count > 0) cuerpo.Append(tabla.Gerencial ? TablaGerencial(tabla, ancho) : Tabla(tabla, ancho), Espacio());
            foreach (var bloque in tabla.Bloques)
            {
                cuerpo.Append(Parrafo(bloque.Titulo.ToUpper(Cultura), 21, negrita: true, color: DisenoDeInformeCompuesto.Morado, antes: 120, despues: 60,
                    conSiguiente: true));
                if (bloque.Columnas.Count > 0) cuerpo.Append(Tabla(bloque, bloque.Columnas.Count <= 4 ? ancho * 72 / 100 : ancho));
                foreach (var nota in bloque.Notas) cuerpo.Append(Nota(nota));
                cuerpo.Append(Espacio());
            }
            foreach (var nota in tabla.Notas) cuerpo.Append(Nota(nota));
            if (tabla.TextoFinal is { } texto) cuerpo.Append(Espacio(), TextoDeCierre(texto));

            var pie = principal.AddNewPart<FooterPart>();
            pie.Footer = new Footer(Pie(tabla, ancho));
            cuerpo.Append(new SectionProperties(
                new FooterReference { Type = HeaderFooterValues.Default, Id = principal.GetIdOfPart(pie) },
                horizontal
                    ? new PageSize { Width = LadoLargo, Height = LadoCorto, Orient = PageOrientationValues.Landscape }
                    : new PageSize { Width = LadoCorto, Height = LadoLargo },
                new PageMargin { Top = MargenVertical, Bottom = MargenVertical, Left = MargenLateral, Right = MargenLateral, Header = 360, Footer = 360, Gutter = 0 }));
            principal.Document.Save();
        }
        return ms.ToArray();
    }

    // -------------------------------------------------------------------------------------------------------- membrete --

    private static void Membrete(MainDocumentPart principal, Body cuerpo, TablaExportable tabla, int ancho)
    {
        var titulares = new List<Paragraph>();
        if (tabla.Membrete is { } m)
        {
            titulares.Add(Parrafo(m.Nombre.ToUpper(Cultura), 32, negrita: true, color: DisenoDeInformeCompuesto.Morado, centro: true));
            if (!string.IsNullOrWhiteSpace(m.Nit)) titulares.Add(Parrafo($"NIT {m.Nit}", 18, centro: true));
            titulares.Add(Parrafo(tabla.Titulo.ToUpper(Cultura), 21, negrita: true, centro: true, antes: 40));
        }
        else titulares.Add(Parrafo(tabla.Titulo.ToUpper(Cultura), 30, negrita: true, color: DisenoDeInformeCompuesto.Morado, centro: true));
        if (!string.IsNullOrWhiteSpace(tabla.Subtitulo)) titulares.Add(Parrafo(tabla.Subtitulo, 17, color: DisenoDeInformeCompuesto.TextoTenue, centro: true));

        if (LogotipoDeInforme.Leer(tabla.Membrete?.Logotipo) is not { } logo) cuerpo.Append(titulares);
        else
        {
            const int lado = 1920;
            var imagen = principal.AddImagePart(logo.EsPng ? ImagePartType.Png : ImagePartType.Jpeg);
            using (var s = new MemoryStream(logo.Bytes)) imagen.FeedData(s);
            var centro = new TableCell(Celda(ancho - 2 * lado));
            centro.Append(titulares);
            cuerpo.Append(new Table(Propiedades(ancho), new TableGrid(Columna(lado), Columna(ancho - 2 * lado), Columna(lado)),
                new TableRow(
                    new TableCell(Celda(lado), new Paragraph(new Run(Imagen(principal.GetIdOfPart(imagen), logo)))),
                    centro,
                    new TableCell(Celda(lado), new Paragraph()))));
        }
        cuerpo.Append(Espacio());
    }

    private static Drawing Imagen(string id, LogotipoDeInforme logo)
    {
        const long emuPorPunto = 12700;
        var (w, h) = logo.Encajar(88, 56);
        var (cx, cy) = (w * emuPorPunto, h * emuPorPunto);
        return new Drawing(new DW.Inline(
            new DW.Extent { Cx = cx, Cy = cy },
            new DW.DocProperties { Id = 1U, Name = "Logotipo", Description = "Logotipo de la cooperativa" },
            new A.Graphic(new A.GraphicData(new PIC.Picture(
                new PIC.NonVisualPictureProperties(new PIC.NonVisualDrawingProperties { Id = 1U, Name = "Logotipo" }, new PIC.NonVisualPictureDrawingProperties()),
                new PIC.BlipFill(new A.Blip { Embed = id }, new A.Stretch(new A.FillRectangle())),
                new PIC.ShapeProperties(new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = cx, Cy = cy }),
                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
            { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
        { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });
    }

    // --------------------------------------------------------------------------------------------------------- resumen --

    /// <summary>Los textos a la izquierda y las cifras a la derecha, entre dos líneas de color; el dato destacado, más grande.</summary>
    private static Table Resumen(IReadOnlyList<DatoDeEncabezado> datos, int ancho)
    {
        var (izquierda, derecha) = DisenoDeInformeCompuesto.DosColumnas(datos);
        int[] anchos = [ancho * 17 / 100, ancho * 32 / 100, ancho * 3 / 100, ancho * 28 / 100, ancho * 20 / 100];
        var linea = DisenoDeInformeCompuesto.Morado[1..];
        var t = new Table(
            Propiedades(anchos.Sum(), new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 12, Color = linea }, new BottomBorder { Val = BorderValues.Single, Size = 12, Color = linea })),
            new TableGrid(anchos.Select(Columna)));
        for (var i = 0; i < Math.Max(izquierda.Count, derecha.Count); i++)
        {
            var fila = new TableRow(new TableRowProperties(new CantSplit()));
            Par(fila, izquierda.ElementAtOrDefault(i), anchos[0], anchos[1]);
            fila.Append(new TableCell(Celda(anchos[2]), new Paragraph()));
            Par(fila, derecha.ElementAtOrDefault(i), anchos[3], anchos[4]);
            t.Append(fila);
        }
        return t;

        static void Par(TableRow fila, DatoDeEncabezado? dato, int etiqueta, int valor)
        {
            if (dato is null)
            {
                fila.Append(new TableCell(Celda(etiqueta), new Paragraph()), new TableCell(Celda(valor), new Paragraph()));
                return;
            }
            var fondo = dato.Destacado ? DisenoDeInformeCompuesto.FondoTotal : null;
            fila.Append(
                new TableCell(Celda(etiqueta, fondo), Parrafo(dato.Etiqueta, dato.Destacado ? 20 : 17, negrita: true, color: DisenoDeInformeCompuesto.Morado,
                    antes: 20, despues: 20)),
                new TableCell(Celda(valor, fondo), Parrafo(DisenoDeInformeCompuesto.Texto(dato.Valor, dato.Tipo), dato.Destacado ? 22 : 17, negrita: dato.Destacado,
                    derecha: ExportadorDeTablas.EsNumerica(dato.Tipo), antes: 20, despues: 20)));
        }
    }

    // ---------------------------------------------------------------------------------------------------------- tablas --

    private static Table Tabla(TablaExportable tabla, int ancho)
    {
        var conSeccion = tabla.Filas.Any(f => f.Seccion is not null);
        var pesos = tabla.Columnas.Select(DisenoDeInformeCompuesto.AnchoDe).ToList();
        if (conSeccion) pesos.Insert(0, 2);
        var anchos = pesos.Select(p => (int)(ancho * p / pesos.Sum())).ToArray();
        var linea = DisenoDeInformeCompuesto.Linea[1..];
        var t = new Table(
            Propiedades(ancho, new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = linea }, new LeftBorder { Val = BorderValues.Single, Size = 4, Color = linea },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = linea }, new RightBorder { Val = BorderValues.Single, Size = 4, Color = linea },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = linea },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = linea })),
            new TableGrid(anchos.Select(Columna)));

        // El encabezado se repite en cada hoja.
        var cabeza = new TableRow(new TableRowProperties(new CantSplit(), new TableHeader()));
        var titulos = tabla.Columnas.Select(c => (c.Nombre, Centro: ExportadorDeTablas.EsNumerica(c.Tipo))).ToList();
        if (conSeccion) titulos.Insert(0, ("Sección", false));
        for (var i = 0; i < titulos.Count; i++)
            cabeza.Append(new TableCell(Celda(anchos[i], DisenoDeInformeCompuesto.Morado),
                Parrafo(titulos[i].Nombre, 15, negrita: true, color: Blanco, centro: titulos[i].Centro, antes: 30, despues: 30,
                    conSiguiente: true)));
        t.Append(cabeza);

        // Feature 037: los grupos van sombreados y en negrita; el subtotal, en ámbar como un renglón resaltado.
        foreach (var f in tabla.Filas)
            t.Append(Fila(f, f.Seccion, f.Resaltada || f.Clase != ClaseDeFila.Detalle,
                f.Resaltada || f.Clase == ClaseDeFila.Subtotal ? DisenoDeInformeCompuesto.FondoResaltado
                : f.Clase == ClaseDeFila.Grupo ? (f.Nivel == 0 ? DisenoDeInformeCompuesto.FondoTotal : DisenoDeInformeCompuesto.FondoDeGrupo) : null));
        if (tabla.Totales is { } tot) t.Append(Fila(tot, string.Empty, true, DisenoDeInformeCompuesto.FondoTotal));
        return t;

        TableRow Fila(FilaExportable f, string? seccion, bool negrita, string? fondo)
        {
            var fila = new TableRow(new TableRowProperties(new CantSplit()));
            var desde = 0;
            if (conSeccion) fila.Append(new TableCell(Celda(anchos[desde++], fondo), Parrafo(seccion ?? string.Empty, 15, negrita: true, antes: 20, despues: 20)));
            for (var i = 0; i < tabla.Columnas.Count; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                var valor = DisenoDeInformeCompuesto.Texto(f.Valores.ElementAtOrDefault(i), tipo);
                if (i == 0 && f.Nivel > 0) valor = new string('\u00A0', 3 * f.Nivel) + valor;
                fila.Append(new TableCell(Celda(anchos[desde + i], fondo), Parrafo(valor, 15,
                    negrita: negrita, derecha: ExportadorDeTablas.EsNumerica(tipo), antes: 20, despues: 20)));
            }
            return fila;
        }
    }

    /// <summary>
    /// 2026-12-21, un informe contable: como en el PDF, cada sección es un título de grupo, sólo hay líneas horizontales y cada columna mide lo que lleva.
    /// </summary>
    private static Table TablaGerencial(TablaExportable tabla, int ancho)
    {
        var letras = DisenoDeInformeCompuesto.LetrasPorColumna(tabla);
        // En medios puntos; el ancho, de vigésimos a puntos.
        var letra = (int)Math.Round(DisenoDeInformeCompuesto.LetraQueCabe(letras, ancho / 20f) * 2);
        var anchos = letras.Select(l => (int)(ancho * l / letras.Sum())).ToArray();
        var linea = DisenoDeInformeCompuesto.Linea[1..];
        var t = new Table(
            Propiedades(ancho, new TableBorders(
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = linea },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = linea })),
            new TableGrid(anchos.Select(Columna)));
        var cabeza = new TableRow(new TableRowProperties(new CantSplit(), new TableHeader()));
        for (var i = 0; i < anchos.Length; i++)
            cabeza.Append(new TableCell(Celda(anchos[i], DisenoDeInformeCompuesto.Morado), Parrafo(tabla.Columnas[i].Nombre, letra, negrita: true, color: Blanco,
                derecha: ExportadorDeTablas.EsNumerica(tabla.Columnas[i].Tipo), antes: 30, despues: 30, conSiguiente: true)));
        t.Append(cabeza);

        string? seccion = null;
        foreach (var f in tabla.Filas)
        {
            if (f.Seccion is not null && f.Seccion != seccion)
            {
                var celda = new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Dxa, Width = anchos.Sum().ToString(CultureInfo.InvariantCulture) },
                    new GridSpan { Val = anchos.Length }, new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = DisenoDeInformeCompuesto.FondoDeGrupo[1..] });
                t.Append(new TableRow(new TableRowProperties(new CantSplit()), new TableCell(celda, Parrafo(f.Seccion, letra + 1, negrita: true,
                    color: DisenoDeInformeCompuesto.Morado, antes: 60, despues: 30, conSiguiente: true))));
            }
            seccion = f.Seccion;
            Renglon(f, f.Resaltada || f.Clase != ClaseDeFila.Detalle, DisenoDeInformeCompuesto.FondoGerencial(f));
        }
        if (tabla.Totales is { } tot) Renglon(tot, true, DisenoDeInformeCompuesto.FondoTotal);
        return t;

        void Renglon(FilaExportable f, bool negrita, string? fondo)
        {
            var fila = new TableRow(new TableRowProperties(new CantSplit()));
            for (var i = 0; i < anchos.Length; i++)
            {
                var tipo = tabla.Columnas[i].Tipo;
                var valor = DisenoDeInformeCompuesto.Texto(f.Valores.ElementAtOrDefault(i), tipo);
                if (i == 0 && f.Nivel > 0) valor = new string('\u00A0', 3 * f.Nivel) + valor;
                fila.Append(new TableCell(Celda(anchos[i], fondo), Parrafo(valor, letra, negrita: negrita, derecha: ExportadorDeTablas.EsNumerica(tipo), antes: 20, despues: 20)));
            }
            t.Append(fila);
        }
    }

    // ---------------------------------------------------------------------------------------------------------- piezas --

    private static Paragraph TextoDeCierre(string texto)
    {
        var corrida = new Run(Letra(18, false, false, null));
        var renglones = texto.Split('\n');
        for (var i = 0; i < renglones.Length; i++)
        {
            if (i > 0) corrida.Append(new Break());
            corrida.Append(new Text(Limpio(renglones[i])) { Space = SpaceProcessingModeValues.Preserve });
        }
        return new Paragraph(new ParagraphProperties(
            new ParagraphBorders(new LeftBorder { Val = BorderValues.Single, Size = 24, Space = 8, Color = DisenoDeInformeCompuesto.Morado[1..] }),
            new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = DisenoDeInformeCompuesto.FondoTexto[1..] },
            new SpacingBetweenLines { Before = "120", After = "0" }, new Indentation { Left = "200" }), corrida);
    }

    private static Paragraph Pie(TablaExportable tabla, int ancho)
    {
        var p = new Paragraph(new ParagraphProperties(
            new ParagraphBorders(new TopBorder { Val = BorderValues.Single, Size = 4, Space = 4, Color = DisenoDeInformeCompuesto.Linea[1..] }),
            new Tabs(new TabStop { Val = TabStopValues.Right, Position = ancho })));
        p.Append(Corrida(DisenoDeInformeCompuesto.PieIzquierdo(tabla)), new Run(Tenue(), new TabChar()), Corrida("Página "), Campo("PAGE"), Corrida(" de "),
            Campo("NUMPAGES"));
        if (tabla.GeneradoEl is { } generado) p.Append(Corrida($" · Generado el {generado.ToString("dd/MM/yyyy HH:mm", Cultura)}"));
        return p;

        static RunProperties Tenue() => Letra(14, false, false, DisenoDeInformeCompuesto.TextoTenue);
        static Run Corrida(string texto) => new(Tenue(), new Text(Limpio(texto)) { Space = SpaceProcessingModeValues.Preserve });
        static SimpleField Campo(string instruccion) => new(new Run(Tenue(), new Text("1"))) { Instruction = instruccion };
    }

    private static Paragraph Nota(string texto) => Parrafo(texto, 15, cursiva: true, color: DisenoDeInformeCompuesto.TextoTenue, antes: 30);

    private static Paragraph Espacio() => Parrafo(string.Empty, 8);

    private static Paragraph Parrafo(string texto, int tamano, bool negrita = false, bool cursiva = false, string? color = null, bool centro = false,
        bool derecha = false, int antes = 0, int despues = 0, bool conSiguiente = false)
    {
        // El orden de estos elementos lo fija el esquema: en otro, Word declara el archivo dañado.
        var propiedades = new ParagraphProperties();
        if (conSiguiente) propiedades.Append(new KeepNext());
        propiedades.Append(new SpacingBetweenLines { Before = antes.ToString(CultureInfo.InvariantCulture), After = despues.ToString(CultureInfo.InvariantCulture) });
        propiedades.Append(new Justification { Val = centro ? JustificationValues.Center : derecha ? JustificationValues.Right : JustificationValues.Left });
        return new Paragraph(propiedades, new Run(Letra(tamano, negrita, cursiva, color), new Text(Limpio(texto)) { Space = SpaceProcessingModeValues.Preserve }));
    }

    /// <summary>La letra de una corrida; <paramref name="tamano"/> en medios puntos.</summary>
    private static RunProperties Letra(int tamano, bool negrita, bool cursiva, string? color)
    {
        var rp = new RunProperties(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri" });
        if (negrita) rp.Append(new Bold());
        if (cursiva) rp.Append(new Italic());
        if (color is not null) rp.Append(new Color { Val = color.TrimStart('#') });
        rp.Append(new FontSize { Val = tamano.ToString(CultureInfo.InvariantCulture) });
        return rp;
    }

    private static TableProperties Propiedades(int ancho, TableBorders? bordes = null)
    {
        var p = new TableProperties(new TableWidth { Type = TableWidthUnitValues.Dxa, Width = ancho.ToString(CultureInfo.InvariantCulture) },
            new TableJustification { Val = TableRowAlignmentValues.Center });
        if (bordes is not null) p.Append(bordes);
        p.Append(new TableLayout { Type = TableLayoutValues.Fixed }, new TableCellMarginDefault(
            new TableCellLeftMargin { Width = 70, Type = TableWidthValues.Dxa }, new TableCellRightMargin { Width = 70, Type = TableWidthValues.Dxa }));
        return p;
    }

    private static TableCellProperties Celda(int ancho, string? fondo = null)
    {
        var p = new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Dxa, Width = ancho.ToString(CultureInfo.InvariantCulture) });
        if (fondo is not null) p.Append(new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = fondo.TrimStart('#') });
        p.Append(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
        return p;
    }

    private static GridColumn Columna(int ancho) => new() { Width = ancho.ToString(CultureInfo.InvariantCulture) };

    /// <summary>Sin los caracteres de control que el XML no admite (se cuelan al pegar un texto).</summary>
    private static string Limpio(string texto) => string.Concat(texto.Where(System.Xml.XmlConvert.IsXmlChar));
}
