using System.Globalization;
using IngenIA365ERP.Domain.Common.Text;

namespace IngenIA365ERP.Application.Common.Imports;

/// <summary>Una columna de la guía de una plantilla: su hoja, si es obligatoria, el tipo como lo lee quien llena el Excel, lo que admite y un ejemplo.</summary>
public sealed record ColumnaDeGuiaDto(string Sheet, string Name, bool Required, string Type, string Rules, string Example);

/// <summary>La guía de una plantilla: los pasos y las columnas de cada hoja. La muestra la ventana «Cargar desde plano» y la imprime el PDF de la guía.</summary>
public sealed record GuiaDePlantillaDto(string Key, string Name, IReadOnlyList<string> Steps, IReadOnlyList<ColumnaDeGuiaDto> Columns);

/// <summary>
/// La guía de una plantilla de importación (2026-12-04, feature 035, T021): sale de la misma <see cref="DefinicionDePlantilla"/> que arma el Excel y revisa el
/// archivo, así lo que la guía dice y lo que la revisión exige no se separan. (nuevo)
/// </summary>
public static class GuiaDePlantilla
{
    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public static GuiaDePlantillaDto Armar(DefinicionDePlantilla definicion, IReadOnlyList<string> pasos)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        ArgumentNullException.ThrowIfNull(pasos);
        return new GuiaDePlantillaDto(definicion.Clave, definicion.Nombre, pasos,
            definicion.Hojas.SelectMany(h => h.Columnas.Select(c => new ColumnaDeGuiaDto(h.Nombre, c.Nombre, c.Obligatoria, Tipo(c), Reglas(c),
                string.IsNullOrEmpty(c.Ejemplo) ? string.Empty : c.Ejemplo))).ToList());
    }

    /// <summary>El tipo de valor como lo lee quien llena el Excel.</summary>
    public static string Tipo(ColumnaDePlantilla columna)
    {
        ArgumentNullException.ThrowIfNull(columna);
        return columna.Tipo switch
        {
            TipoDeValor.Codigo => columna.Largo is { } l ? $"Código (hasta {l})" : "Código",
            TipoDeValor.Texto => columna.Largo is { } l ? $"Texto (hasta {l})" : "Texto",
            TipoDeValor.Entero => "Número entero",
            TipoDeValor.Monto => "Valor (hasta 2 decimales)",
            TipoDeValor.Cantidad => "Cantidad (hasta 4 decimales)",
            TipoDeValor.Costo => "Costo (hasta 6 decimales)",
            TipoDeValor.Porcentaje => "Porcentaje (19 = 19 %)",
            TipoDeValor.Fecha => "Fecha (AAAA-MM-DD)",
            TipoDeValor.Hora => "Hora (HH:MM)",
            TipoDeValor.SiNo => "Sí o No",
            TipoDeValor.SiNoIndiferente => "Sí, No o vacío",
            TipoDeValor.Lista => "Lista separada por comas",
            TipoDeValor.Enumeracion => "Uno de los valores",
            TipoDeValor.Persona => "Documento",
            TipoDeValor.Sucursal => "Agencia",
            TipoDeValor.CentroDeCosto => "Centro de costo",
            TipoDeValor.Banco => "Banco",
            TipoDeValor.CuentaContable => "Cuenta contable",
            _ => columna.Tipo.ToString(),
        };
    }

    /// <summary>Lo que admite la columna, como frase: con mayúscula inicial y punto final.</summary>
    public static string Reglas(ColumnaDePlantilla columna)
    {
        ArgumentNullException.ThrowIfNull(columna);
        var r = columna.Reglas?.Trim();
        if (string.IsNullOrEmpty(r)) return string.Empty;
        return char.ToUpper(r[0], Co) + r[1..] + (r.EndsWith('.') ? string.Empty : ".");
    }
}
