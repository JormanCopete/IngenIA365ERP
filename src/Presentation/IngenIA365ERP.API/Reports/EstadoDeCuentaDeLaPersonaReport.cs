using System.Globalization;
using IngenIA365ERP.API.Reports.Exportadores;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Lending.Documents;
using IngenIA365ERP.Application.Lending.PersonStatement;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Lending.Parameters;
using IngenIA365ERP.Domain.Lending.PersonStatement;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// El estado de cuenta de una persona y su simulación de cancelación (2026-11-16, pedido del dueño; molde del encabezado:
/// <see cref="DocumentosDeCarteraReport"/>). Desde el 2026-12-17 el estado de cuenta se arma en <see cref="DocumentoDelEstadoDeCuenta"/> y sale en PDF,
/// Word o Excel con el diseño del informe diario de ventas; la simulación conserva su PDF con membrete, los datos de la persona y la tabla de créditos.
/// <para>Los valores van sin símbolo de moneda: sin centavos (<c>N0</c>) o con ellos (<c>N2</c>) según <c>decimales</c>. No lee la base: todo sale de
/// los DTO de Application. (nuevo)</para>
/// </summary>
public static class EstadoDeCuentaDeLaPersonaReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public const string Pdf = "pdf";
    public const string Excel = "xlsx";
    public const string Word = "docx";

    /// <summary>
    /// 2026-12-17 (pedido del dueño): el estado de cuenta en PDF, Word o Excel con el diseño de <see cref="DisenoDeInformeCompuesto"/>. El Excel lleva las
    /// columnas pedidas; el PDF y el Word, las que caben en la hoja (<see cref="HojaDelEstadoDeCuenta"/>). <paramref name="texto"/> cierra el documento.
    /// </summary>
    public static ArchivoExportado Exportar(EstadoDeCuentaDeLaPersonaDto e, string formato, IEnumerable<string>? columnas, bool horizontal, bool decimales,
        string? texto, DateTimeOffset generadoEn)
    {
        ArgumentNullException.ThrowIfNull(e);
        var enHoja = formato != Excel;
        var elegidas = enHoja ? HojaDelEstadoDeCuenta.QueCaben(columnas, horizontal) : ColumnasDelEstadoDeCuenta.Normalizar(columnas);
        var tabla = DocumentoDelEstadoDeCuenta.Armar(e, elegidas, conClase: !enHoja, decimales, horizontal, texto, generadoEn);
        return ExportadorDeTablas.Exportar(tabla, formato, $"estado-de-cuenta-{e.Persona.Documento}-{e.Fecha:yyyyMMdd}");
    }

    /// <summary>La simulación de cancelación en PDF, con el mismo membrete.</summary>
    public static byte[] GenerateSimulacion(SimulacionDeCancelacionDto s, bool decimales, DateTimeOffset generadoEn)
    {
        ArgumentNullException.ThrowIfNull(s);
        const string titulo = "Simulación de cancelación";
        var logotipo = Logotipo(s.Membrete?.LogoDataUri);
        return Document.Create(container => container.Page(page =>
            {
                Hoja(page, apaisado: false, s.Membrete, logotipo, titulo, $"Pago el {Fecha(s.Fecha)}", generadoEn);
                page.Content().PaddingVertical(4).Column(col =>
                {
                    DatosDeLaPersona(col, s.Persona, "Fecha de pago", s.Fecha);
                    CreditosSimulados(col, s, decimales);
                    col.Item().PaddingTop(8).Text(TextoDelModo(s.ModoDeIntereses)).FontSize(8);
                    col.Item().PaddingTop(2).Text(
                            $"Valores calculados a la fecha de pago sin los pagos ni los movimientos que ocurran antes de ella. Es una simulación: no es una "
                            + "orden de pago y puede cambiar.")
                        .FontSize(8).Italic();
                    Avisos(col, s.Creditos.SelectMany(c => c.Avisos.Select(a => $"{c.Numero}: {a}")).Distinct().ToList());
                });
            }))
            .WithMetadata(Metadatos(s.Membrete, titulo, generadoEn))
            .GeneratePdf();
    }

    /// <summary>Cómo se cobró el interés de la cuota en curso, en palabras.</summary>
    public static string TextoDelModo(string modo) => modo switch
    {
        ParametrosDeCartera.InteresesDeLaCuotaCompleta =>
            "Intereses: se cobra el interés completo de la cuota en curso aunque se pague antes de su vencimiento.",
        ParametrosDeCartera.InteresesCorridos => "Intereses: se cobra el interés causado día a día hasta la fecha de pago.",
        _ => "Intereses: según cada crédito (su línea y el tope legal del prepago), el causado hasta la fecha de pago o el completo de la cuota en curso.",
    };

    // ------------------------------------------------------------------------------------------------------------ hoja --

    internal static void Hoja(PageDescriptor page, bool apaisado, MembreteDto? m, Image? logotipo, string titulo, string subtitulo, DateTimeOffset generadoEn)
    {
        page.Size(apaisado ? PageSizes.Letter.Landscape() : PageSizes.Letter);
        page.Margin(32);
        page.DefaultTextStyle(x => x.FontSize(9));

        page.Header().Column(col =>
        {
            col.Item().Row(row =>
            {
                if (logotipo is not null) row.ConstantItem(90).Height(54).Image(logotipo).FitArea();
                row.RelativeItem().PaddingLeft(logotipo is not null ? 8 : 0).Column(membrete =>
                {
                    membrete.Item().Text(m?.Cooperativa ?? MembreteDeCartera.CooperativaSinNombre).Bold().FontSize(13);
                    if (!string.IsNullOrWhiteSpace(m?.Nit)) membrete.Item().Text($"NIT {m.Nit}");
                });
                row.ConstantItem(220).AlignRight().Column(doc =>
                {
                    doc.Item().AlignRight().Text(titulo.ToUpper(Co)).SemiBold().FontSize(12);
                    doc.Item().AlignRight().Text(subtitulo);
                });
            });
            col.Item().PaddingTop(4).PaddingBottom(4).LineHorizontal(1);
        });

        page.Footer().Row(row =>
        {
            row.RelativeItem().Text($"Generado el {generadoEn.ToString("dd/MM/yyyy HH:mm", Co)}").FontSize(7);
            row.RelativeItem().AlignRight().Text(x =>
            {
                x.Span("Página ").FontSize(7);
                x.CurrentPageNumber().FontSize(7);
                x.Span(" de ").FontSize(7);
                x.TotalPages().FontSize(7);
            });
        });
    }

    internal static DocumentMetadata Metadatos(MembreteDto? m, string titulo, DateTimeOffset generadoEn) => new()
    {
        Title = titulo,
        Author = m?.Cooperativa ?? MembreteDeCartera.CooperativaSinNombre,
        Subject = titulo,
        Creator = "IngenIA365ERP",
        Producer = "IngenIA365ERP",
        CreationDate = generadoEn,
        ModifiedDate = generadoEn,
    };

    // ------------------------------------------------------------------------------------------------------- bloques --

    internal static void DatosDeLaPersona(ColumnDescriptor col, PersonaDelEstadoDeCuentaDto p, string etiquetaDeFecha, DateOnly fecha)
    {
        col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(6).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(70);
                c.RelativeColumn(3);
                c.ConstantColumn(70);
                c.RelativeColumn(2);
            });
            void Par(string etiqueta, string? valor)
            {
                table.Cell().PaddingVertical(1).Text(etiqueta).SemiBold().FontSize(8);
                table.Cell().PaddingVertical(1).Text(string.IsNullOrWhiteSpace(valor) ? "—" : valor).FontSize(8);
            }
            Par("Nombre", p.Nombre);
            Par("Documento", p.Documento);
            Par("Asociado", p.EsAsociado ? "Sí" : "No");
            Par("Celular", p.Celular);
            Par("Correo", p.Correo);
            Par(etiquetaDeFecha, Fecha(fecha));
        });
    }

    private static void CreditosSimulados(ColumnDescriptor col, SimulacionDeCancelacionDto s, bool decimales)
    {
        // 2026-11-16 (pedido del dueño; feature 024, fase 2): la administración, aparte, si algún crédito la debe.
        var conAdministracion = s.Creditos.Any(c => c.Administracion != 0m);
        string[] titulos = conAdministracion
            ? ["Crédito", "Línea", "Capital", "Interés corriente", "Interés de mora", "Seguro", "Administración", "Otros", "Anticipo", "Total"]
            : ["Crédito", "Línea", "Capital", "Interés corriente", "Interés de mora", "Seguro", "Otros", "Anticipo", "Total"];
        col.Item().PaddingTop(10).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);
                c.RelativeColumn(3);
                for (var i = 2; i < titulos.Length; i++) c.RelativeColumn(2);
            });
            table.Header(h =>
            {
                for (var i = 0; i < titulos.Length; i++)
                {
                    var celda = h.Cell().Element(c => EncabezadoDeTabla(c, 7.5f));
                    (i >= 2 ? celda.AlignRight() : celda).Text(titulos[i]);
                }
            });
            foreach (var c in s.Creditos)
            {
                table.Cell().Element(x => Celda(x, 7.5f)).Text(c.Numero);
                table.Cell().Element(x => Celda(x, 7.5f)).Text(c.Linea);
                decimal[] valores = conAdministracion
                    ? [c.Capital, c.InteresCorriente, c.InteresDeMora, c.Seguro, c.Administracion, c.Otros, c.Anticipo, c.Total]
                    : [c.Capital, c.InteresCorriente, c.InteresDeMora, c.Seguro, c.Otros, c.Anticipo, c.Total];
                foreach (var v in valores)
                    table.Cell().Element(x => Celda(x, 7.5f)).AlignRight().Text(Valor(v, decimales));
            }
            table.Cell().ColumnSpan(2).Element(x => EncabezadoDeTabla(x, 7.5f)).Text("Total");
            var totales = new List<decimal>
            {
                s.Creditos.Sum(c => c.Capital), s.Creditos.Sum(c => c.InteresCorriente), s.Creditos.Sum(c => c.InteresDeMora), s.Creditos.Sum(c => c.Seguro),
            };
            if (conAdministracion) totales.Add(s.Creditos.Sum(c => c.Administracion));
            totales.AddRange([s.Creditos.Sum(c => c.Otros), s.Creditos.Sum(c => c.Anticipo), s.Total]);
            foreach (var v in totales)
                table.Cell().Element(x => EncabezadoDeTabla(x, 7.5f)).AlignRight().Text(Valor(v, decimales));
        });
        if (s.Creditos.Any(c => c.InteresNoCausadoDeLaCuotaEnCurso is > 0m))
            col.Item().PaddingTop(2).Text("El interés corriente incluye lo que falta por causar de la cuota en curso.").FontSize(7)
                .FontColor(Colors.Grey.Darken1);
    }

    internal static void Avisos(ColumnDescriptor col, IReadOnlyList<string> avisos)
    {
        if (avisos.Count == 0) return;
        col.Item().PaddingTop(10).Text("Avisos").SemiBold().FontSize(10);
        foreach (var aviso in avisos) col.Item().PaddingTop(1).Text($"• {aviso}").FontSize(8);
    }

    // -------------------------------------------------------------------------------------------------------- piezas --

    /// <summary>El logotipo del data URI, o nulo si no hay o no es una imagen que el PDF pueda pintar (un logotipo malo no impide imprimir).</summary>
    internal static Image? Logotipo(string? dataUri)
    {
        if (string.IsNullOrWhiteSpace(dataUri)) return null;
        var coma = dataUri.IndexOf(',');
        if (coma < 0) return null;
        try
        {
            return Image.FromBinaryData(Convert.FromBase64String(dataUri[(coma + 1)..]));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Un base64 roto o un formato que QuestPDF no lee (SVG, por ejemplo): el estado de cuenta sale sin logotipo.
            return null;
        }
    }

    private static bool Numerica(TipoDeColumna tipo) => tipo is TipoDeColumna.Entero or TipoDeColumna.Moneda or TipoDeColumna.Decimal
        or TipoDeColumna.Porcentaje or TipoDeColumna.Cantidad or TipoDeColumna.Costo;

    /// <summary>Un valor de la tabla: los de moneda con o sin centavos y sin símbolo; los demás como los pinta el exportador de tablas.</summary>
    private static string Texto(object? valor, TipoDeColumna tipo, bool decimales) => valor switch
    {
        null => "—",
        decimal d when tipo == TipoDeColumna.Moneda => Valor(d, decimales),
        _ => ExportadorDeTablas.Texto(valor, tipo),
    };

    /// <summary>Un valor en pesos sin símbolo: <c>1.234.567</c> o <c>1.234.567,89</c>.</summary>
    public static string Valor(decimal valor, bool decimales) => valor.ToString(decimales ? "N2" : "N0", Co);

    internal static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", Co);

    internal static IContainer EncabezadoDeTabla(IContainer c, float letra) =>
        c.Background(Colors.Grey.Lighten3).Padding(3).DefaultTextStyle(x => x.SemiBold().FontSize(letra));

    internal static IContainer Celda(IContainer c, float letra) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).DefaultTextStyle(x => x.FontSize(letra));
}
