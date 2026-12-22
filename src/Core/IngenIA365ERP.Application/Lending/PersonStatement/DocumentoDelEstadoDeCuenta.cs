using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Lending.PersonStatement;

namespace IngenIA365ERP.Application.Lending.PersonStatement;

/// <summary>
/// 2026-12-17 (pedido del dueño): el estado de cuenta como documento, con la estructura del informe diario de ventas: el membrete, los datos de la
/// persona frente a las cifras que importan (el total para cancelar, destacado), lo que debe por concepto, los créditos, los aportes y ahorros, y el
/// texto de quien lo emite. Lo pintan el PDF, el Word y el Excel, y por eso los tres dicen lo mismo. Los totales de cada tabla suman las filas que se
/// ven; los créditos como codeudor van aparte porque no entran a lo que la persona debe. (nuevo)
/// </summary>
public static class DocumentoDelEstadoDeCuenta
{
    public const int MaximoDelTexto = 500;
    public const string CodigoTextoLargo = "Lending.PersonStatement.NoteTooLong";

    /// <summary>Las columnas en pesos cuya suma significa algo.</summary>
    private static readonly HashSet<string> Sumables = new(StringComparer.Ordinal)
    {
        "saldo", "paraCancelar", "valorVencido", "interesCorriente", "interesDeMora", "seguro", "administracion", "reconocidoPorCausar", "anticipo", "disponible",
    };

    /// <summary>El texto sin espacios de sobra; nulo si queda vacío. Los saltos de línea se conservan.</summary>
    public static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Replace("\r\n", "\n").Trim();

    /// <summary>¿Cabe el texto? Cuenta los saltos de línea como un carácter, igual que la pantalla.</summary>
    public static bool TextoAdmitido(string? texto) => (Texto(texto)?.Length ?? 0) <= MaximoDelTexto;

    /// <param name="columnas">Los códigos que salen, ya escogidos (en papel, los que caben: <see cref="HojaDelEstadoDeCuenta.QueCaben"/>).</param>
    /// <param name="conClase">Si cada fila dice su clase, como en la pantalla (crédito, aportes, ahorro…): en el Excel.</param>
    public static TablaExportable Armar(EstadoDeCuentaDeLaPersonaDto e, IReadOnlyList<string> columnas, bool conClase, bool decimales, bool horizontal, string? texto,
        DateTimeOffset generadoEn)
    {
        ArgumentNullException.ThrowIfNull(e);
        var pesos = decimales ? TipoDeColumna.Importe : TipoDeColumna.Moneda;
        var creditos = e.Productos.Where(p => p.Clase == "Credito").OrderBy(p => p.Numero, StringComparer.Ordinal).ToList();
        var bloques = new List<TablaExportable>();
        if (Conceptos(e.Totales, pesos) is { } conceptos) bloques.Add(conceptos);
        Agregar("Créditos", creditos.Where(p => p.Rol == "Deudor"));
        Agregar("Créditos como codeudor", creditos.Where(p => p.Rol != "Deudor"), "No entran al total para cancelar de la persona: los debe el deudor principal.");
        Agregar("Aportes y ahorros", e.Productos.Where(p => p.Clase != "Credito").OrderBy(p => p.Numero, StringComparer.Ordinal));

        var notas = new List<string>();
        if (e.Productos.Count == 0) notas.Add("La persona no tiene créditos, aportes ni ahorros en el estado de cuenta.");
        notas.AddRange(e.Avisos);
        return new TablaExportable(TablaDelEstadoDeCuenta.Titulo, $"Corte al {e.Fecha:dd/MM/yyyy}", [], [], null, notas)
        {
            Encabezado = Resumen(e, pesos),
            Bloques = bloques,
            Membrete = e.Membrete is { } m ? new MembreteDeInforme(m.Cooperativa, m.Nit) { Logotipo = Imagen(m.LogoDataUri) } : null,
            GeneradoEl = generadoEn,
            Horizontal = horizontal,
            TextoFinal = Texto(texto),
        };

        void Agregar(string titulo, IEnumerable<ProductoDelEstadoDeCuentaDto> productos, string? nota = null)
        {
            var filas = productos.ToList();
            if (filas.Count > 0) bloques.Add(Tabla(titulo, filas, columnas, conClase, decimales, nota));
        }
    }

    private static TablaExportable Tabla(string titulo, List<ProductoDelEstadoDeCuentaDto> productos, IReadOnlyList<string> codigos, bool conClase, bool decimales, string? nota)
    {
        var nombres = ColumnasDelEstadoDeCuenta.Todas.ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);
        var definiciones = codigos.Select(c => (Codigo: c, Definicion: TablaDelEstadoDeCuenta.Definicion(c, codigos))).ToList();
        var columnas = definiciones.Select(d => new ColumnaExportable(nombres[d.Codigo],
            d.Definicion.Tipo == TipoDeColumna.Moneda && decimales ? TipoDeColumna.Importe : d.Definicion.Tipo, d.Codigo)
        { Ancho = HojaDelEstadoDeCuenta.Anchos[d.Codigo] }).ToList();
        var filas = productos.Select(p => new FilaExportable([.. definiciones.Select(d => d.Definicion.Valor(p))], Resaltada: p.ValorVencido is > 0m)).ToList();

        FilaExportable? totales = null;
        if (productos.Count > 1 && codigos.Any(Sumables.Contains))
        {
            var valores = definiciones.Select(d => Sumables.Contains(d.Codigo) ? (object?)productos.Sum(p => d.Definicion.Valor(p) as decimal? ?? 0m) : null).ToList();
            var rotulo = definiciones.FindIndex(d => d.Definicion.Tipo == TipoDeColumna.Texto);
            if (rotulo >= 0) valores[rotulo] = $"Total ({productos.Count})";
            totales = new FilaExportable(valores);
        }
        if (conClase)
        {
            columnas.Insert(0, new ColumnaExportable("Clase"));
            filas = filas.Select((f, i) => f with { Valores = [productos[i].Clase == "Credito" ? "Crédito" : productos[i].Naturaleza, .. f.Valores] }).ToList();
            if (totales is not null) totales = totales with { Valores = [null, .. totales.Valores] };
        }
        return new TablaExportable(titulo, string.Empty, columnas, filas, totales, nota is null ? [] : [nota]);
    }

    private static List<DatoDeEncabezado> Resumen(EstadoDeCuentaDeLaPersonaDto e, TipoDeColumna pesos)
    {
        var (p, t) = (e.Persona, e.Totales);
        var datos = new List<DatoDeEncabezado>
        {
            new("Nombre", p.Nombre), new("Documento", p.Documento), new("Vinculación", p.EsAsociado ? "Asociado" : "No asociado"),
        };
        if (!string.IsNullOrWhiteSpace(p.Celular)) datos.Add(new("Celular", p.Celular));
        if (!string.IsNullOrWhiteSpace(p.Correo)) datos.Add(new("Correo", p.Correo));
        datos.Add(new("Saldo de créditos", t.SaldoDeCreditos, pesos));
        datos.Add(new("Aportes", t.SaldoEnAportes, pesos));
        datos.Add(new("Ahorros", t.SaldoEnAhorros, pesos));
        if (t.CupoDisponible is { } cupo) datos.Add(new("Cupo disponible", cupo, pesos));
        datos.Add(new("Vencido", t.ValorVencido, pesos));
        datos.Add(new("Mora máxima (días)", t.DiasDeMoraMaximos, TipoDeColumna.Entero));
        datos.Add(new("Total para cancelar", t.ParaCancelar, pesos, Destacado: true));
        return datos;
    }

    private static TablaExportable? Conceptos(TotalesDelEstadoDeCuentaDto t, TipoDeColumna pesos)
    {
        var filas = new List<FilaExportable>();
        void Fila(string nombre, decimal? valor) { if (valor is { } v && v != 0m) filas.Add(new FilaExportable([nombre, v])); }
        Fila("Capital", t.ConceptoCapital);
        Fila("Interés corriente", t.ConceptoInteresCorriente);
        Fila("Interés de mora", t.ConceptoInteresDeMora);
        Fila("Seguro", t.ConceptoSeguro);
        Fila("Administración", t.ConceptoAdministracion);
        Fila("Otros", t.ConceptoOtros);
        Fila("Cuotas de aportes pendientes", t.AportesPendientes);
        if (filas.Count == 0) return null;
        return new TablaExportable("Lo que debe por concepto", string.Empty, [new("Concepto"), new("Valor", pesos)], filas,
            new FilaExportable(["Total", t.TotalDeConceptos]),
            t.TotalDeConceptos == t.ParaCancelar ? [] : ["El total para cancelar descuenta el anticipo de cada crédito y cobra el interés hasta la fecha de corte."]);
    }

    private static byte[]? Imagen(string? dataUri)
    {
        var coma = dataUri?.IndexOf(',') ?? -1;
        if (coma < 0) return null;
        try { return Convert.FromBase64String(dataUri![(coma + 1)..]); }
        catch (FormatException) { return null; }
    }
}
