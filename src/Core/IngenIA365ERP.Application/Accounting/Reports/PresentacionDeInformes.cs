using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Inventory.Reports;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Reports;

/// <summary>
/// 2026-12-21 (pedido del dueño): la presentación de cualquier informe contable, en un solo sitio. La consulta de cada informe sigue dando sus
/// cifras en pesos; aquí se decide de qué fechas (<see cref="FiltrosDeInforme.Accumulated"/>), con qué se compara
/// (<see cref="FiltrosDeInforme.Compare"/>), en qué unidad se lee (<see cref="FiltrosDeInforme.Unit"/>) y se viste con el diseño del informe
/// diario de ventas: membrete, resumen, cifras clave y pie. <paramref name="Consulta"/> arma la consulta del informe con los filtros ya resueltos;
/// para comparar se llama dos veces. (nuevo)
/// </summary>
public sealed record PresentedReportQuery(VistaContable Vista, FiltrosDeInforme Filtros, Func<FiltrosDeInforme, IRequest<Result<TablaExportable>>> Consulta)
    : IRequest<Result<TablaExportable>>;

public sealed class PresentedReportQueryValidator : AbstractValidator<PresentedReportQuery>
{
    public PresentedReportQueryValidator()
    {
        RuleFor(x => x.Filtros).NotNull();
        RuleFor(x => x.Filtros.Unit).Must(UnidadDeInforme.EsValida).WithMessage("Los valores van en pesos («units»), miles («thousands») o millones («millions»).");
        RuleFor(x => x.Filtros.Compare).Must(ComparacionDeInforme.EsValida)
            .WithMessage("La comparación debe ser «none», «previous-year», «previous-period» o «custom».");
        RuleFor(x => x.Filtros.CompareTo).NotNull().When(x => ComparacionDeInforme.Es(x.Filtros.Compare, ComparacionDeInforme.Otro))
            .WithMessage("Para comparar con otro período escriba hasta qué fecha.");
    }
}

/// <summary>En qué se leen los valores de un informe. El archivo de Excel guarda el valor exacto; lo que cambia es cómo se ve.</summary>
public static class UnidadDeInforme
{
    public const string Pesos = "units";
    public const string Miles = "thousands";
    public const string Millones = "millions";

    public static bool EsValida(string? v) => string.IsNullOrWhiteSpace(v) || Normalizar(v) is Pesos or Miles or Millones;
    public static string Normalizar(string? v) => string.IsNullOrWhiteSpace(v) ? Pesos : v.Trim().ToLowerInvariant();
    public static decimal Divisor(string? v) => Normalizar(v) switch { Miles => 1_000m, Millones => 1_000_000m, _ => 1m };
    public static string Texto(string? v) => Normalizar(v) switch { Miles => "Miles de pesos", Millones => "Millones de pesos", _ => "Pesos" };
}

/// <summary>Con qué se compara un informe.</summary>
public static class ComparacionDeInforme
{
    public const string Ninguna = "none";
    public const string AnioAnterior = "previous-year";
    public const string PeriodoAnterior = "previous-period";
    public const string Otro = "custom";

    public static bool EsValida(string? v) => string.IsNullOrWhiteSpace(v) || v.Trim().ToLowerInvariant() is Ninguna or AnioAnterior or PeriodoAnterior or Otro;
    public static bool Es(string? v, string cual) => string.Equals(v?.Trim(), cual, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// El rango con que se compara, o nulo si no se compara. El fin de mes se conserva (28/02/2025 contra 29/02/2024). El período anterior de unos
    /// meses completos son los mismos meses justo antes; el de un acumulado del año o de un informe a una fecha, el corte un mes atrás; el de
    /// cualquier otro rango, los mismos días justo antes.
    /// </summary>
    public static (DateOnly Desde, DateOnly Hasta)? Rango(FiltrosDeInforme f, DateOnly desde, DateOnly hasta, bool aLaFecha)
    {
        if (Es(f.Compare, Otro) && f.CompareTo is { } otro) return (f.CompareFrom ?? new DateOnly(otro.Year, 1, 1), otro);
        if (Es(f.Compare, AnioAnterior)) return (desde.AddYears(-1), Correr(hasta, -12));
        if (!Es(f.Compare, PeriodoAnterior)) return null;
        if (f.Accumulated || aLaFecha)
        {
            var corte = Correr(hasta, -1);
            return (new DateOnly(corte.Year, 1, 1), corte);
        }
        if (desde.Day == 1 && EsFinDeMes(hasta))
        {
            var meses = (hasta.Year - desde.Year) * 12 + hasta.Month - desde.Month + 1;
            return (desde.AddMonths(-meses), desde.AddDays(-1));
        }
        var dias = hasta.DayNumber - desde.DayNumber + 1;
        return (desde.AddDays(-dias), desde.AddDays(-1));
    }

    private static bool EsFinDeMes(DateOnly d) => d.AddDays(1).Day == 1;

    private static DateOnly Correr(DateOnly fecha, int meses)
    {
        var otra = fecha.AddMonths(meses);
        return EsFinDeMes(fecha) ? new DateOnly(otra.Year, otra.Month, DateTime.DaysInMonth(otra.Year, otra.Month)) : otra;
    }

    private static readonly string[] Meses = ["ene.", "feb.", "mar.", "abr.", "may.", "jun.", "jul.", "ago.", "sep.", "oct.", "nov.", "dic."];

    /// <summary>El nombre corto de un período para el título de su columna: «2026», «nov. 2026», «ene.–nov. 2026» o las fechas.</summary>
    public static string Etiqueta(DateOnly desde, DateOnly hasta, bool aLaFecha)
    {
        if (aLaFecha) return $"{hasta:dd/MM/yyyy}";
        if (desde.Year == hasta.Year && desde.Day == 1 && EsFinDeMes(hasta))
        {
            if (desde.Month == 1 && hasta.Month == 12) return $"{hasta.Year}";
            return desde.Month == hasta.Month ? $"{Meses[hasta.Month - 1]} {hasta.Year}" : $"{Meses[desde.Month - 1]}–{Meses[hasta.Month - 1]} {hasta.Year}";
        }
        return $"{desde:dd/MM/yy}–{hasta:dd/MM/yy}";
    }
}

/// <summary>Cómo se compara un informe.</summary>
public enum ModoDeComparacion
{
    /// <summary>No se compara (un inventario a hoy, una consulta de un tercero).</summary>
    No,
    /// <summary>El estado financiero ya trae sus columnas de comparación.</summary>
    Propia,
    /// <summary>Renglón por renglón, por su clave.</summary>
    PorFila,
    /// <summary>Los renglones de un período no se corresponden con los de otro (un libro de comprobantes): se comparan los totales.</summary>
    Totales,
}

/// <summary>Lo que la presentación necesita saber de cada informe contable. (nuevo)</summary>
public sealed record VistaContable(string Ubicacion, ModoDeComparacion Comparacion = ModoDeComparacion.No)
{
    private const string Estados = "Contabilidad › Estados financieros";
    private const string Informes = "Contabilidad › Informes contables";

    /// <summary>Un informe a una fecha de corte: ya es acumulado, el «desde» no cuenta.</summary>
    public bool ALaFecha { get; init; }
    /// <summary>Tiene fechas y por tanto se puede acumular desde enero.</summary>
    public bool Acumulable { get; init; } = true;
    /// <summary>Con <see cref="ModoDeComparacion.PorFila"/>: la columna que se compara.</summary>
    public string Medida { get; init; } = "Saldo final";
    /// <summary>Con <see cref="ModoDeComparacion.PorFila"/>: las columnas (por clave o por nombre) que identifican un renglón; vacío = su posición.</summary>
    public IReadOnlyList<string> Identidad { get; init; } = [LibrosQueries.ClaveNodo];
    /// <summary>Las secciones van como título de grupo; sin esto se quitan, porque repiten la cuenta que ya está en el renglón.</summary>
    public bool ConSecciones { get; init; }
    /// <summary>Los renglones cuyas cifras van arriba, por rubro o por nombre; el último, destacado.</summary>
    public IReadOnlyList<string> RenglonesClave { get; init; } = [];
    /// <summary>La nota de los signos según la naturaleza sólo sirve donde hay saldos de cuentas.</summary>
    public bool ConNotaDeSignos { get; init; } = true;

    public static readonly VistaContable SituacionFinanciera = new(Estados, ModoDeComparacion.Propia)
        { ALaFecha = true, Acumulable = false, ConSecciones = true, ConNotaDeSignos = false, RenglonesClave = ["ESF-P", "ESF-PT", "ESF-A"] };
    public static readonly VistaContable Resultados = new(Estados, ModoDeComparacion.Propia)
        { ConSecciones = true, ConNotaDeSignos = false, RenglonesClave = ["ERI-ING", "Utilidad bruta", "Resultado operacional", "Resultado del ejercicio"] };
    public static readonly VistaContable CambiosEnElPatrimonio = new(Estados, ModoDeComparacion.Propia) { ConSecciones = true, ConNotaDeSignos = false };
    public static readonly VistaContable FlujoDeEfectivo = new(Estados, ModoDeComparacion.Propia)
        { ConSecciones = true, ConNotaDeSignos = false, RenglonesClave = ["Efectivo y equivalentes al inicio", "Efectivo y equivalentes al final"] };

    public static readonly VistaContable Balance = new(Informes, ModoDeComparacion.PorFila);
    public static readonly VistaContable BalanceDetallado = new(Informes, ModoDeComparacion.PorFila) { Identidad = [LibrosQueries.ClaveNodo, "Centro de costo"] };
    public static readonly VistaContable LibroMayor = new(Informes, ModoDeComparacion.PorFila) { Medida = "Nuevo saldo" };
    public static readonly VistaContable LibroDiario = new(Informes, ModoDeComparacion.Totales) { ConSecciones = true, ConNotaDeSignos = false };
    public static readonly VistaContable RelacionDeComprobantes = new(Informes, ModoDeComparacion.Totales) { ConNotaDeSignos = false };
    public static readonly VistaContable DocumentosPendientes = new(Informes, ModoDeComparacion.PorFila) { ALaFecha = true, Acumulable = false, Medida = "Saldo", ConSecciones = true };
    public static readonly VistaContable SaldoDiario = new(Informes, ModoDeComparacion.PorFila) { Medida = "Saldo", Identidad = [] };
    public static readonly VistaContable Impuestos = new(Informes, ModoDeComparacion.PorFila)
        { Medida = "Neto", Identidad = [LibrosQueries.ClaveCuenta, "Identificación", "Tercero"], ConNotaDeSignos = false };
    public static readonly VistaContable Formulario = new(Informes, ModoDeComparacion.PorFila) { Medida = "Valor", Identidad = ["Renglón"], ConNotaDeSignos = false };
    public static readonly VistaContable Activos = new(Informes) { Acumulable = false, ConSecciones = true, ConNotaDeSignos = false };

    public static readonly VistaContable LibroAuxiliar = new("Contabilidad › Libro auxiliar") { Acumulable = false };
    public static readonly VistaContable Tercero = new("Contabilidad › Estado de cuenta de un tercero") { Acumulable = false, ConSecciones = true };
    public static readonly VistaContable Presupuesto = new("Contabilidad › Presupuesto") { Acumulable = false };
}

public sealed class PresentedReportQueryHandler(ISender sender, IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user)
    : IRequestHandler<PresentedReportQuery, Result<TablaExportable>>
{
    /// <summary>Notas que explican el armado por códigos de rubro: sirven a quien parametriza, no a quien lee el estado.</summary>
    private static readonly string[] NotasTecnicas = ["Mapeo desde el ESF", "Cada rubro se alimenta de su rubro"];

    public async Task<Result<TablaExportable>> Handle(PresentedReportQuery request, CancellationToken ct)
    {
        var vista = request.Vista;
        var f = request.Filtros;
        var hoy = clock.HoyLocal;
        if (vista.Acumulable && f.Accumulated) f = f with { From = new DateOnly(f.Hasta(hoy).Year, 1, 1) };
        var (desde, hasta) = (f.Desde(hoy), f.Hasta(hoy));

        // Los estados financieros comparan con el año anterior si no se dice otra cosa; los demás informes, sólo si se pide.
        if (vista.Comparacion == ModoDeComparacion.No) f = f with { Compare = ComparacionDeInforme.Ninguna };
        else if (string.IsNullOrWhiteSpace(f.Compare))
            f = f with { Compare = vista.Comparacion == ModoDeComparacion.Propia ? ComparacionDeInforme.AnioAnterior : ComparacionDeInforme.Ninguna };

        var otro = ComparacionDeInforme.Rango(f, desde, hasta, vista.ALaFecha);
        if (otro is { } r)
        {
            if (r.Desde < MovimientosContables.FechaMinima && !ComparacionDeInforme.Es(f.Compare, ComparacionDeInforme.Otro)) otro = null;
            else if (Revisar(r, hoy) is { } error) return Result.Failure<TablaExportable>(error);
        }
        f = otro is { } rango
            ? f with { CompareFrom = rango.Desde, CompareTo = rango.Hasta }
            : f with { Compare = ComparacionDeInforme.Ninguna, CompareFrom = null, CompareTo = null };
        // Con los saldos en dos columnas no hay una sola cifra que comparar: la comparación va por naturaleza.
        if (otro is not null && vista.Comparacion == ModoDeComparacion.PorFila) f = f with { Presentation = PresentacionDeSaldos.Naturaleza };

        var resultado = await sender.Send(request.Consulta(f), ct);
        if (resultado.IsFailure) return resultado;
        var tabla = resultado.Value;
        var vestir = f.Executive || f.EsExportacion;
        var (a, b) = (ComparacionDeInforme.Etiqueta(desde, hasta, vista.ALaFecha), otro is { } x ? ComparacionDeInforme.Etiqueta(x.Desde, x.Hasta, vista.ALaFecha) : null);

        if (vista.Comparacion == ModoDeComparacion.Propia)
            tabla = ComparadorDeInformes.EstadoFinanciero(tabla, a, b, vestir);
        else if (otro is { } periodo)
        {
            // La exportación ya quedó auditada con la primera; «sólo contrarios» no se aplica a la segunda, o una cuenta que antes no era contraria
            // saldría comparada con cero.
            var segunda = await sender.Send(request.Consulta(f with
            {
                From = periodo.Desde, To = periodo.Hasta, Compare = ComparacionDeInforme.Ninguna, CompareFrom = null, CompareTo = null, Format = null, OnlyContrary = false,
            }), ct);
            if (segunda.IsFailure) return segunda;
            tabla = vista.Comparacion == ModoDeComparacion.PorFila
                ? ComparadorDeInformes.PorFila(tabla, segunda.Value, vista, a, b!, soloLosDeLaPrimera: f.OnlyContrary)
                : ComparadorDeInformes.PorTotales(tabla, segunda.Value, a, b!);
        }

        if (vestir) tabla = await VestirAsync(tabla, vista, f, desde, hasta, otro, ct);
        return Result.Success(ComparadorDeInformes.EnUnidad(tabla, f.Unit));
    }

    private static Error? Revisar((DateOnly Desde, DateOnly Hasta) r, DateOnly hoy)
    {
        if (r.Hasta < r.Desde) return MovimientosContables.RangoInvalido;
        if (r.Desde < MovimientosContables.FechaMinima || r.Hasta > MovimientosContables.FechaMaxima(hoy)) return MovimientosContables.FechaFueraDeDominio;
        return r.Hasta >= r.Desde.AddYears(MovimientosContables.RangoMaximoEnAnios) ? MovimientosContables.RangoDemasiadoLargo(MovimientosContables.RangoMaximoEnAnios) : null;
    }

    private async Task<TablaExportable> VestirAsync(TablaExportable tabla, VistaContable vista, FiltrosDeInforme f, DateOnly desde, DateOnly hasta,
        (DateOnly Desde, DateOnly Hasta)? otro, CancellationToken ct)
    {
        var (dichas, notas) = EncabezadoDeInforme.Separar(tabla.Notas);
        string Fechas((DateOnly Desde, DateOnly Hasta) r) => vista.ALaFecha ? $"{r.Hasta:dd/MM/yyyy}" : $"{r.Desde:dd/MM/yyyy} – {r.Hasta:dd/MM/yyyy}";

        var datos = new List<DatoDeEncabezado>();
        if (vista.ALaFecha || vista.Acumulable) datos.Add(new(vista.ALaFecha ? "Fecha de corte" : f.Accumulated ? "Acumulado del año" : "Período", Fechas((desde, hasta))));
        else if (dichas.TryGetValue("Período", out var periodo)) datos.Add(new("Período", periodo));
        if (otro is { } r) datos.Add(new("Comparado con", Fechas(r)));
        datos.Add(new("Valores en", UnidadDeInforme.Texto(f.Unit)));
        if (dichas.TryGetValue("Filtros", out var filtros) && filtros != "ninguno") datos.Add(new("Filtros", filtros));
        if (!string.IsNullOrWhiteSpace(user.UserName)) datos.Add(new("Generado por", user.UserName));
        datos.AddRange(tabla.Resumen.Count > 0 ? tabla.Resumen : ComparadorDeInformes.CifrasClave(tabla, vista));

        var visibles = tabla.Columnas.Count(c => !c.EsOculta);
        return tabla with
        {
            Filas = vista.ConSecciones ? tabla.Filas : tabla.Filas.Select(x => x.Seccion is null ? x : x with { Seccion = null }).ToList(),
            Notas = notas.Where(n => (vista.ConNotaDeSignos || n != EncabezadoDeInforme.NotaDeSignos) && !NotasTecnicas.Any(t => n.StartsWith(t, StringComparison.Ordinal))).ToList(),
            Encabezado = datos,
            Membrete = await MembreteAsync(ct),
            Ubicacion = vista.Ubicacion,
            GeneradoEl = clock.AhoraLocal,
            Horizontal = visibles > 6,
            Gerencial = true,
        };
    }

    private async Task<MembreteDeInforme?> MembreteAsync(CancellationToken ct)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id)
            .Select(c => new { c.Name, c.TaxId, c.TaxIdCheckDigit }).FirstOrDefaultAsync(ct);
        return empresa is null || string.IsNullOrWhiteSpace(empresa.Name) ? null
            : new MembreteDeInforme(empresa.Name.Trim(), DailySalesReportQueryHandler.NitConPuntos(empresa.TaxId, empresa.TaxIdCheckDigit));
    }
}
