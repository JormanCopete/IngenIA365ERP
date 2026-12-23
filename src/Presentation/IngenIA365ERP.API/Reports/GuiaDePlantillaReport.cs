using System.Globalization;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Domain.Common.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.Reports;

/// <summary>
/// La guía de una plantilla de importación en PDF (2026-12-04, feature 035, T021; pedido del dueño: «explicar los pasos con un archivo que se pueda visualizar o
/// descargar»). Imprime la <see cref="GuiaDePlantillaDto"/> que arma <see cref="GuiaDePlantilla.Armar"/> de la misma definición que el Excel y la revisión: los
/// pasos y, por hoja, sus columnas con si son obligatorias, el tipo, lo que admiten y un ejemplo. Carta vertical. No lee la base. (nuevo)
/// </summary>
public static class GuiaDePlantillaReport
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public static byte[] Generate(GuiaDePlantillaDto guia, DateTimeOffset generadoEn)
    {
        ArgumentNullException.ThrowIfNull(guia);
        var titulo = $"Guía de la plantilla «{guia.Name}»";
        return Document.Create(container => container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(9));
                page.Header().Column(col =>
                {
                    col.Item().Text(titulo).Bold().FontSize(13);
                    col.Item().Text($"Plantilla {guia.Key}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(4).PaddingBottom(4).LineHorizontal(1);
                });
                page.Content().PaddingVertical(4).Column(col =>
                {
                    if (guia.Steps.Count > 0)
                    {
                        col.Item().Text("Pasos").SemiBold().FontSize(11);
                        for (var i = 0; i < guia.Steps.Count; i++)
                        {
                            var n = i + 1;
                            var paso = guia.Steps[i];
                            col.Item().PaddingTop(3).Row(row =>
                            {
                                row.ConstantItem(18).Text($"{n}.").SemiBold();
                                row.RelativeItem().Text(paso);
                            });
                        }
                    }
                    foreach (var hoja in guia.Columns.GroupBy(c => c.Sheet))
                    {
                        col.Item().PaddingTop(12).Text($"Hoja «{hoja.Key}»").SemiBold().FontSize(11);
                        col.Item().PaddingTop(2).Text("La fila 1 lleva los encabezados tal como aparecen aquí y cada fila siguiente es un registro. Las columnas que no son "
                                                      + "obligatorias pueden quedar vacías.").FontSize(8).Italic();
                        col.Item().PaddingTop(4).Table(tabla =>
                        {
                            tabla.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(92);
                                c.ConstantColumn(54);
                                c.ConstantColumn(78);
                                c.RelativeColumn();
                                c.ConstantColumn(76);
                            });
                            tabla.Header(h =>
                            {
                                foreach (var t in new[] { "Columna", "¿Obligatoria?", "Tipo", "Qué admite", "Ejemplo" })
                                    h.Cell().Element(c => c.Background(Colors.Grey.Lighten3).Padding(3)).Text(t).SemiBold().FontSize(8);
                            });
                            foreach (var columna in hoja)
                            {
                                tabla.Cell().Element(Celda).Text(columna.Name).SemiBold();
                                tabla.Cell().Element(Celda).Text(columna.Required ? "Sí" : "No");
                                tabla.Cell().Element(Celda).Text(columna.Type);
                                tabla.Cell().Element(Celda).Text(string.IsNullOrEmpty(columna.Rules) ? "—" : columna.Rules);
                                tabla.Cell().Element(Celda).Text(string.IsNullOrEmpty(columna.Example) ? "—" : columna.Example);
                            }
                        });
                    }
                    col.Item().PaddingTop(10).Text(
                            "El archivo se revisa entero antes de guardar: con un solo error no se guarda nada, y la revisión dice la fila, la columna y el motivo de cada uno.")
                        .FontSize(8).Italic();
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
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = titulo,
                Subject = titulo,
                Creator = "IngenIA365ERP",
                Producer = "IngenIA365ERP",
                CreationDate = generadoEn,
                ModifiedDate = generadoEn,
            })
            .GeneratePdf();
    }

    /// <summary>El nombre del archivo: <c>guia-{clave con guiones}</c>.</summary>
    public static string NombreDelArchivo(GuiaDePlantillaDto guia) => $"guia-{guia.Key.Replace('.', '-')}";

    private static IContainer Celda(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).DefaultTextStyle(x => x.FontSize(8));
}
