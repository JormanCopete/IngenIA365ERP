using System.Globalization;
using System.Text;
using System.Text.Json;
using IngenIA365ERP.Domain.Assistant;

namespace IngenIA365ERP.Application.Assistant.Lecturas;

/// <summary>
/// Convierte la tabla de un informe en un texto corto y sin identidades para el modelo (feature 041, FR-033 y FR-034). Una columna de texto
/// que no esté en la lista de las que no nombran a nadie se oculta: una columna nueva sale oculta hasta que alguien la declare.
/// </summary>
public static class ResumidorDeTablas
{
    private static readonly string[] NoSale = ["Empresa:", "Generado por", "Filtros:"];

    public const int MaximoDeFilas = 60;
    public const int MaximoDeCaracteres = 12_000;

    private static readonly Dictionary<string, TipoDeIdentidad> Identidades = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tercero"] = TipoDeIdentidad.Persona, ["Persona"] = TipoDeIdentidad.Persona, ["Nombre completo"] = TipoDeIdentidad.Persona, ["Deudor"] = TipoDeIdentidad.Persona,
        ["Titular"] = TipoDeIdentidad.Persona, ["Asociado"] = TipoDeIdentidad.Persona, ["Ahorrador"] = TipoDeIdentidad.Persona, ["Cliente"] = TipoDeIdentidad.Persona,
        ["Proveedor"] = TipoDeIdentidad.Persona, ["Empleado"] = TipoDeIdentidad.Persona, ["Beneficiario"] = TipoDeIdentidad.Persona, ["Propietario"] = TipoDeIdentidad.Persona,
        ["Conductor"] = TipoDeIdentidad.Persona, ["Pagador"] = TipoDeIdentidad.Persona, ["Girador"] = TipoDeIdentidad.Persona, ["Consignante"] = TipoDeIdentidad.Persona,
        ["Demandante"] = TipoDeIdentidad.Persona, ["Cotizante"] = TipoDeIdentidad.Persona, ["Razón social"] = TipoDeIdentidad.Persona, ["Apellidos y nombres"] = TipoDeIdentidad.Persona,
        ["Cajero"] = TipoDeIdentidad.Persona, ["Vendedor"] = TipoDeIdentidad.Persona, ["Asesor"] = TipoDeIdentidad.Persona, ["Gestor"] = TipoDeIdentidad.Persona,
        ["Usuario"] = TipoDeIdentidad.Persona, ["Registró"] = TipoDeIdentidad.Persona, ["Elaboró"] = TipoDeIdentidad.Persona, ["Aprobó"] = TipoDeIdentidad.Persona,
        ["Nombre"] = TipoDeIdentidad.Persona,
        ["Documento"] = TipoDeIdentidad.Documento, ["Identificación"] = TipoDeIdentidad.Documento, ["Documento del tercero"] = TipoDeIdentidad.Documento,
        ["Identificación del tercero"] = TipoDeIdentidad.Documento, ["Documento del propietario"] = TipoDeIdentidad.Documento, ["Documento de la persona"] = TipoDeIdentidad.Documento,
        ["Celular"] = TipoDeIdentidad.Telefono, ["Teléfono 1"] = TipoDeIdentidad.Telefono, ["Teléfono 2"] = TipoDeIdentidad.Telefono,
        ["Correo"] = TipoDeIdentidad.Correo, ["Dirección"] = TipoDeIdentidad.Direccion,
        ["Cuenta de origen"] = TipoDeIdentidad.Cuenta, ["Cuenta destino"] = TipoDeIdentidad.Cuenta,
    };

    /// <summary>Las columnas de texto que no nombran a nadie y pueden salir tal cual.</summary>
    private static readonly HashSet<string> Seguras = new(StringComparer.OrdinalIgnoreCase)
    {
        "Código", "Nombre de la cuenta", "Nombre cuenta", "Cuenta contable", "Cuentas contables", "Conjunto de cuentas", "Naturaleza", "Clase", "Concepto", "Tipo", "Estado",
        "Línea", "Nombre de la línea", "Oficina", "Sucursal", "Punto", "Caja", "Bodega", "Ubicación", "Producto", "Categoría", "Subcategoría", "Marca", "Unidad", "Unidad base",
        "Grupo contable", "Grupo", "Medio", "Medio o producto", "Clase de medio", "Forma", "Forma de pago", "Canal", "Período", "Periodo", "Mes", "Mes de desembolso", "Mes del cierre",
        "Modalidad", "Clase (modalidad)", "Sub-segmento", "Calificación", "Banda", "Rango", "Etapa", "Situación", "Severidad", "Módulo", "Origen", "Comprobante", "Centro de costo",
        "Tarifa de IVA", "Tratamiento", "Servicio", "Tipo de documento", "Tipo doc.", "Tipo de cuota", "Tipo de cuenta", "Periodicidad", "Tasa", "Plazo de emisión", "Resultado",
        "Sección", "Renglón", "Mecanismo", "Umbral superado", "Vigente", "Vinculación", "Banco", "Cierre", "Conciliación",
    };

    /// <summary>El resumen de la tabla. La identidad queda registrada en <paramref name="enmascarador"/>.</summary>
    public static string Resumir(LecturaDelAsistente lectura, IReadOnlyDictionary<string, string> filtros, JsonElement tabla, EnmascaradorDeIdentidades enmascarador)
    {
        var s = new StringBuilder();
        s.Append("Informe: ").AppendLine(lectura.Nombre);
        var visibles = filtros.Where(f => lectura.Filtros.Contains(f.Key, StringComparer.OrdinalIgnoreCase)).Select(f => $"{f.Key}={enmascarador.EnTexto(f.Value)}").ToList();
        var propios = filtros.Keys.Where(k => !lectura.Filtros.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (visibles.Count > 0) s.Append("Filtros: ").AppendLine(string.Join(", ", visibles));
        if (propios.Count > 0) s.Append("Además está filtrado por: ").AppendLine(string.Join(", ", propios));
        Escribir(s, lectura, tabla, enmascarador, MaximoDeFilas);
        if (tabla.TryGetProperty("bloques", out var bloques) && bloques.ValueKind == JsonValueKind.Array)
        {
            foreach (var bloque in bloques.EnumerateArray())
            {
                if (s.Length > MaximoDeCaracteres) break;
                s.AppendLine();
                if (lectura.SeccionesSeguras && Texto(bloque, "titulo") is { Length: > 0 } titulo) s.Append("Parte: ").AppendLine(titulo);
                Escribir(s, lectura, bloque, enmascarador, 20);
            }
        }
        if (s.Length > MaximoDeCaracteres)
        {
            s.Length = MaximoDeCaracteres;
            s.AppendLine().Append("[Recortado por tamaño: pida al usuario un filtro más estrecho.]");
        }
        return s.ToString();
    }

    private static void Escribir(StringBuilder s, LecturaDelAsistente lectura, JsonElement tabla, EnmascaradorDeIdentidades enmascarador, int maximo)
    {
        if (!tabla.TryGetProperty("columnas", out var cs) || cs.ValueKind != JsonValueKind.Array) return;
        var columnas = cs.EnumerateArray().Select((c, i) => new Columna(i, Texto(c, "nombre") ?? string.Empty, Texto(c, "tipo") ?? "Texto",
            Texto(c, "clave")?.StartsWith('_') == true || Texto(c, "nombre")?.StartsWith('_') == true)).Where(c => !c.Oculta).ToList();
        var filas = tabla.TryGetProperty("filas", out var fs) && fs.ValueKind == JsonValueKind.Array ? fs.EnumerateArray().ToList() : [];
        if (columnas.Count == 0) return;

        s.Append("Columnas: ").AppendLine(string.Join(" | ", columnas.Select(c => c.Nombre)));
        if (tabla.TryGetProperty("totales", out var totales) && totales.ValueKind == JsonValueKind.Object)
            s.Append("Totales: ").AppendLine(Fila(lectura, columnas, totales, enmascarador, esTotal: true));

        var elegidas = Elegir(filas, columnas, maximo);
        s.Append(elegidas.Count == filas.Count ? $"Filas ({filas.Count}):" : $"Filas ({elegidas.Count} de {filas.Count}: subtotales, las de mayor valor y las primeras; ES UN RESUMEN):").AppendLine();
        string? seccion = null;
        foreach (var i in elegidas)
        {
            if (s.Length > MaximoDeCaracteres) return;
            var actual = Texto(filas[i], "seccion");
            if (actual != seccion)
            {
                seccion = actual;
                if (!string.IsNullOrWhiteSpace(actual)) s.Append("## ").AppendLine(lectura.SeccionesSeguras ? actual : enmascarador.Marcar(TipoDeIdentidad.Dato, actual));
            }
            s.AppendLine(Fila(lectura, columnas, filas[i], enmascarador, esTotal: false));
        }
        if (lectura.SeccionesSeguras && tabla.TryGetProperty("notas", out var notas) && notas.ValueKind == JsonValueKind.Array)
            // Qué empresa es, quién lo generó y el tercero que nombren los filtros no salen: los filtros ya van arriba, por su clave.
            foreach (var nota in notas.EnumerateArray().Select(n => n.GetString() ?? "").Where(n => !NoSale.Any(x => n.StartsWith(x, StringComparison.OrdinalIgnoreCase))).Take(5))
                s.Append("Nota: ").AppendLine(enmascarador.EnTexto(nota));
    }

    /// <summary>Todas si caben; si no, los subtotales, las de mayor valor y las primeras, en su orden.</summary>
    private static List<int> Elegir(List<JsonElement> filas, List<Columna> columnas, int maximo)
    {
        if (filas.Count <= maximo) return Enumerable.Range(0, filas.Count).ToList();
        var elegidas = new SortedSet<int>();
        foreach (var i in Enumerable.Range(0, filas.Count).Where(i => EsSubtotal(filas[i])).Take(maximo / 2)) elegidas.Add(i);
        var montos = columnas.Where(c => c.EsMonto).Select(c => c.Indice).ToList();
        if (montos.Count > 0)
        {
            foreach (var i in Enumerable.Range(0, filas.Count).OrderByDescending(i => montos.Max(m => Math.Abs(Numero(filas[i], m)))))
            {
                if (elegidas.Count >= maximo - 10) break;
                elegidas.Add(i);
            }
        }
        for (var i = 0; i < filas.Count && elegidas.Count < maximo; i++) elegidas.Add(i);
        return [.. elegidas];
    }

    private static bool EsSubtotal(JsonElement fila) =>
        (fila.TryGetProperty("resaltada", out var r) && r.ValueKind == JsonValueKind.True) || Texto(fila, "clase") is "Grupo" or "Subtotal";

    private static string Fila(LecturaDelAsistente lectura, List<Columna> columnas, JsonElement fila, EnmascaradorDeIdentidades enmascarador, bool esTotal) =>
        string.Join(" | ", columnas.Select(c => Celda(lectura, c, Valor(fila, c.Indice), enmascarador, esTotal)));

    private static string Celda(LecturaDelAsistente lectura, Columna c, JsonElement? valor, EnmascaradorDeIdentidades enmascarador, bool esTotal)
    {
        if (valor is not { } v || v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return string.Empty;
        var nombreDeCatalogo = lectura.NombreEsDeCatalogo && c.Nombre == "Nombre";
        if (Identidades.TryGetValue(c.Nombre, out var identidad) && !nombreDeCatalogo)
            return esTotal && v.ValueKind == JsonValueKind.String ? "Total" : enmascarador.Marcar(identidad, v.ToString());
        if (v.ValueKind == JsonValueKind.Number) return c.Formatear(v.GetDecimal());
        if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean() ? "Sí" : "No";
        var texto = v.ToString();
        if (texto.Length == 0) return texto;
        if (c.Tipo == "Fecha") return texto.Length > 10 ? texto[..10] : texto;
        // Un importe que viaja como texto sigue siendo un importe; la columna «Cuenta» es contable salvo en las vistas de personas.
        if (c.Tipo != "Texto" && texto.All(x => char.IsDigit(x) || x is '.' or ',' or '-' or '%' or ' ' or '$')) return texto;
        if (nombreDeCatalogo || Seguras.Contains(c.Nombre) || (c.Nombre == "Cuenta" && lectura.NombreEsDeCatalogo)) return enmascarador.EnTexto(texto);
        if (esTotal) return "Total";
        return enmascarador.Marcar(c.Nombre == "Cuenta" ? TipoDeIdentidad.Cuenta : TipoDeIdentidad.Dato, texto);
    }

    private static JsonElement? Valor(JsonElement fila, int i) =>
        fila.TryGetProperty("valores", out var v) && v.ValueKind == JsonValueKind.Array && i < v.GetArrayLength() ? v[i] : null;

    private static decimal Numero(JsonElement fila, int i) => Valor(fila, i) is { ValueKind: JsonValueKind.Number } n && n.TryGetDecimal(out var d) ? d : 0m;

    private static string? Texto(JsonElement e, string propiedad) =>
        e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private sealed record Columna(int Indice, string Nombre, string Tipo, bool Oculta)
    {
        public bool EsMonto => Tipo is "Moneda" or "MonedaConCentavos" or "Importe" or "MontoContable" or "MontoSinCentavos";

        /// <summary>El formato del ERP: coma de miles y punto decimal, para que la respuesta copie la cifra como se ve en pantalla.</summary>
        public string Formatear(decimal v) => Tipo switch
        {
            "Entero" => v.ToString("0", CultureInfo.InvariantCulture),
            "Moneda" or "MontoSinCentavos" => v.ToString("#,##0", CultureInfo.InvariantCulture),
            "Porcentaje" or "PorcentajeContable" => v.ToString("0.00", CultureInfo.InvariantCulture) + " %",
            _ => v.ToString("#,##0.00####", CultureInfo.InvariantCulture),
        };
    }
}
