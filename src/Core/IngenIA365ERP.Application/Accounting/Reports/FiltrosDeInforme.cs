using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Reports;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Reports;

/// <summary>
/// Los filtros combinables de toda consulta e informe contable (feature 009 E2, FR-043): rango de
/// fechas, cuenta o rama del plan, tercero, documento cruce, centro de costo, sucursal, tipo de
/// comprobante, módulo origen, usuario y nivel de detalle. Llegan por query string a
/// <c>/api/reports/accounting/{vista}</c> con estos mismos nombres (contracts/api.md §8) y se
/// aplican todos a la vez sobre la misma vista y sobre su exportación.
/// </summary>
public sealed record FiltrosDeInforme
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    /// <summary>
    /// Rango de códigos, inclusive en los dos extremos (<c>AccountTo</c> compara por prefijo: «1105» cubre 110505). Con sólo
    /// <c>AccountFrom</c> es esa cuenta y sus descendientes (prefijo), no «de ahí en adelante».
    /// </summary>
    public string? AccountFrom { get; init; }
    public string? AccountTo { get; init; }
    /// <summary>Rama del plan: la cuenta y todo lo que cuelga de ella (prefijo del código).</summary>
    public Guid? AccountPublicId { get; init; }
    /// <summary>
    /// Código de rubro NIIF (<c>FinancialStatementItem.Code</c>: «ESF-A-EFE», «ERI-ING»…): las
    /// cuentas del rubro y de todos sus descendientes por <c>ParentCode</c>. Es el puente entre
    /// los estados financieros, que se leen por rubro, y el libro auxiliar, que se recorre por
    /// cuenta: un clic en una fila del ESF o del ERI abre el libro con este filtro.
    /// </summary>
    public string? NiifItem { get; init; }
    public Guid? Person { get; init; }
    /// <summary>«TIPO|NÚMERO», o sólo «TIPO» para todos los documentos de ese tipo.</summary>
    public string? CrossDocument { get; init; }
    public Guid? CostCenter { get; init; }
    public Guid? Branch { get; init; }
    /// <summary>Código del tipo de comprobante (CG, NM…).</summary>
    public string? VoucherType { get; init; }
    /// <summary>Módulo origen del comprobante (<c>AccountingDocument.OriginModule</c>: CNT, NOM…).</summary>
    public string? Origin { get; init; }
    /// <summary>Quien registró o contabilizó (contiene, sin distinguir mayúsculas).</summary>
    public string? User { get; init; }
    /// <summary>Nivel de detalle del plan (1..6); nulo = el nivel de movimiento de la empresa.</summary>
    public int? Level { get; init; }
    public bool WithThirdParties { get; init; }
    /// <summary>Los comprobantes de cierre (<c>Kind = Closing</c>) sólo entran si se piden.</summary>
    public bool IncludeClosing { get; init; }
    /// <summary>
    /// 2026-11-15 (pedido del dueño), sólo en el libro auxiliar: en vez del árbol del plan, la lista plana de las cuentas de
    /// movimiento, y cada una se abre en sus líneas con saldo inicial y saldo corrido.
    /// </summary>
    public bool OnlyMovement { get; init; }
    /// <summary>
    /// Sólo en el libro auxiliar con <see cref="OnlyMovement"/>: las columnas opcionales de las líneas, códigos de
    /// <see cref="Domain.Accounting.ColumnasDelLibroAuxiliar"/> separados por coma; vacío = las de por defecto.
    /// </summary>
    public string? Columns { get; init; }
    /// <summary>
    /// 2026-12-20 (pedido del dueño), sólo en el libro auxiliar: «Mostrar movimientos de cada cuenta». La raíz trae, por cada cuenta
    /// de movimiento del filtro de cuentas (obligatorio), su saldo inicial, sus líneas con saldo corrido y su saldo final, agrupadas.
    /// Usa las mismas <see cref="Columns"/>.
    /// </summary>
    public bool ShowEntries { get; init; }
    /// <summary>
    /// 2026-11-29 (pedido del dueño), sólo en el balance de prueba: cómo se ven los saldos. <c>debit-credit</c> = saldo anterior y
    /// final en dos columnas cada uno (débito y crédito), con totales que prueban el cuadre; <c>nature</c> o vacío = una columna con
    /// signo según la naturaleza, como fue siempre (la API conserva ese defecto; la pantalla manda la preferencia del usuario).
    /// </summary>
    public string? Presentation { get; init; }
    /// <summary>2026-11-29, balance de prueba: sólo las filas cuyo saldo final va contra la naturaleza de la cuenta.</summary>
    public bool OnlyContrary { get; init; }
    /// <summary>2026-11-29, balance de prueba: también las cuentas del plan sin saldo ni movimiento.</summary>
    public bool IncludeZero { get; init; }
    /// <summary>
    /// 2026-12-21 (pedido del dueño), los cinco de la presentación, que resuelve <see cref="PresentedReportQuery"/>: los valores en pesos, miles o
    /// millones (<see cref="UnidadDeInforme"/>); acumulado desde enero del año de <see cref="To"/>; con qué se compara
    /// (<see cref="ComparacionDeInforme"/>) y, si es con otro período, sus fechas.
    /// </summary>
    public string? Unit { get; init; }
    /// <inheritdoc cref="Unit"/>
    public bool Accumulated { get; init; }
    /// <inheritdoc cref="Unit"/>
    public string? Compare { get; init; }
    /// <inheritdoc cref="Unit"/>
    public DateOnly? CompareFrom { get; init; }
    /// <inheritdoc cref="Unit"/>
    public DateOnly? CompareTo { get; init; }
    /// <summary>La pantalla lo pide con el mismo diseño del archivo (membrete, resumen y cifras clave). Un archivo lo lleva siempre.</summary>
    public bool Executive { get; init; }
    public string? Format { get; init; }

    /// <summary>El balance va con saldos débito y crédito separados.</summary>
    public bool SaldosSeparados => string.Equals(Presentation?.Trim(), PresentacionDeSaldos.DebitoCredito, StringComparison.OrdinalIgnoreCase);

    public DateOnly Hasta(DateOnly hoy) => To ?? hoy;
    public DateOnly Desde(DateOnly hoy) => From ?? new DateOnly(Hasta(hoy).Year, 1, 1);
    /// <summary>
    /// El formato con la regla única de <see cref="FormatosDeInforme"/> («json» si no vino; si no,
    /// sin espacios y en minúsculas). Es lo que se audita: la API decide con la misma regla si
    /// entrega archivo y si exige el permiso de exportar, así que los tres no pueden divergir.
    /// </summary>
    public string FormatoNormalizado => FormatosDeInforme.Normalizar(Format);
    public bool EsExportacion => FormatosDeInforme.EsExportacion(Format);

    /// <summary>Tipo y número del documento cruce, si vinieron.</summary>
    public (string? Tipo, string? Numero) Cruce()
    {
        if (string.IsNullOrWhiteSpace(CrossDocument)) return (null, null);
        var partes = CrossDocument.Split('|', 2, StringSplitOptions.TrimEntries);
        var tipo = string.IsNullOrWhiteSpace(partes[0]) ? null : partes[0].ToUpperInvariant();
        var numero = partes.Length > 1 && !string.IsNullOrWhiteSpace(partes[1]) ? partes[1] : null;
        return (tipo, numero);
    }
}

/// <summary>Las dos maneras de mostrar los saldos del balance de prueba (<see cref="FiltrosDeInforme.Presentation"/>).</summary>
public static class PresentacionDeSaldos
{
    public const string DebitoCredito = "debit-credit";
    public const string Naturaleza = "nature";

    public static bool EsValida(string? valor) =>
        string.IsNullOrWhiteSpace(valor)
        || string.Equals(valor.Trim(), DebitoCredito, StringComparison.OrdinalIgnoreCase)
        || string.Equals(valor.Trim(), Naturaleza, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// El encabezado obligatorio de todo informe (FR-045): empresa, NIT, filtros aplicados, período,
/// quién lo generó y cuándo. Va en <see cref="TablaExportable.Notas"/>, que la pantalla y los tres
/// exportadores ya pintan. La convención de signos también se dice aquí porque no es obvia.
/// </summary>
public static class EncabezadoDeInforme
{
    public const string NotaDeSignos = "Saldos con signo según la naturaleza de la cuenta: positivo cuando el saldo va con su naturaleza (débito en activos, costos y gastos; crédito en pasivos, patrimonio e ingresos).";

    public static async Task<IReadOnlyList<string>> NotasAsync(
        IApplicationDbContext db, ICurrentUserService user, IDateTimeService clock,
        FiltrosDeInforme filtros, string periodo, MovimientosContables.Contexto contexto, CancellationToken ct)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Name, Nit = c.TaxIdCheckDigit == null ? c.TaxId : c.TaxId + "-" + c.TaxIdCheckDigit })
            .FirstOrDefaultAsync(ct);
        var notas = new List<string>
        {
            empresa is null ? "Empresa: (sin datos de empresa)" : $"Empresa: {empresa.Name} · NIT {empresa.Nit}",
            $"Período: {periodo}",
            $"Filtros: {Filtros(filtros, contexto)}",
            $"Generado por {user.UserName ?? "(sin usuario)"} el {clock.UtcNow:dd/MM/yyyy HH:mm} UTC",
            NotaDeSignos,
        };
        return notas;
    }

    private static readonly string[] Datos = ["Empresa", "Período", "Filtros", "Generado por"];

    /// <summary>Separa los datos del encabezado que <see cref="NotasAsync"/> pone entre las notas (por su nombre) de las notas de verdad.</summary>
    public static (IReadOnlyDictionary<string, string> Datos, IReadOnlyList<string> Notas) Separar(IReadOnlyList<string> notas)
    {
        var dichos = new Dictionary<string, string>(StringComparer.Ordinal);
        var resto = new List<string>();
        foreach (var nota in notas)
        {
            var dato = Datos.FirstOrDefault(d => !dichos.ContainsKey(d) && nota.StartsWith(d == "Generado por" ? d + " " : d + ": ", StringComparison.Ordinal));
            if (dato is null) resto.Add(nota);
            else dichos[dato] = nota[(dato.Length + 1)..].Trim();
        }
        return (dichos, resto);
    }

    /// <summary>Los filtros aplicados en una frase legible; «ninguno» si sólo vino el rango.</summary>
    public static string Filtros(FiltrosDeInforme f, MovimientosContables.Contexto c)
    {
        var partes = new List<string>();
        if (c.Cuenta is { } cuenta) partes.Add($"rama {cuenta.Code} {cuenta.Name}");
        if (c.Rubro is { } rubro) partes.Add($"rubro {rubro.Code} {rubro.Name}");
        if (!string.IsNullOrWhiteSpace(f.AccountFrom) || !string.IsNullOrWhiteSpace(f.AccountTo)) partes.Add($"cuentas {f.AccountFrom ?? "…"} a {f.AccountTo ?? "…"}");
        if (c.Tercero is { } t) partes.Add($"tercero {t.Nombre} ({t.TaxId})");
        var (tipo, numero) = f.Cruce();
        if (tipo is not null) partes.Add(numero is null ? $"documento {tipo}" : $"documento {tipo} {numero}");
        if (c.CentroDeCosto is { } cc) partes.Add($"centro de costo {cc}");
        if (c.Sucursal is { } s) partes.Add($"sucursal {s}");
        if (!string.IsNullOrWhiteSpace(f.VoucherType)) partes.Add($"tipo de comprobante {f.VoucherType.ToUpperInvariant()}");
        if (!string.IsNullOrWhiteSpace(f.Origin)) partes.Add($"origen {f.Origin.ToUpperInvariant()}");
        if (!string.IsNullOrWhiteSpace(f.User)) partes.Add($"usuario «{f.User}»");
        if (f.Level is { } n) partes.Add($"nivel {n}");
        if (f.WithThirdParties) partes.Add("con terceros");
        if (f.IncludeClosing) partes.Add("incluye el cierre");
        if (f.OnlyMovement) partes.Add("sólo cuentas de movimiento");
        if (f.ShowEntries) partes.Add("con los movimientos de cada cuenta");
        if (f.OnlyContrary) partes.Add("sólo saldos contrarios a la naturaleza");
        if (f.IncludeZero) partes.Add("incluye cuentas sin saldo ni movimiento");
        if (c.Alcance.Restringido) partes.Add("sólo las sucursales asignadas a quien consulta");
        return partes.Count == 0 ? "ninguno" : string.Join("; ", partes);
    }
}
