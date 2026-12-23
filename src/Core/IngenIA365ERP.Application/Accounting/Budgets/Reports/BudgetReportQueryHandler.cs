using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;
using O = IngenIA365ERP.Application.Accounting.Budgets.Reports.OpcionesDelInforme;
using V = IngenIA365ERP.Application.Accounting.Budgets.Reports.VistasDePresupuesto;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

/// <summary>
/// Los ocho informes del presupuesto (feature 042, plan §6). Cada uno arma las cifras por cuenta de movimiento con <see cref="BaseDelInforme"/>; de ahí en
/// adelante es igual para todos: suben por el plan, se eligen los renglones y se arma la tabla. (nuevo)
/// </summary>
public sealed class BudgetReportQueryHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user,
    ConfiguracionDePresupuesto configuracion, AccountingAuditEmitter audit) : IRequestHandler<BudgetReportQuery, Result<TablaExportable>>
{
    /// <summary>Más columnas que éstas no caben en una hoja: las de menor valor se juntan en «Otras».</summary>
    private const int MaximoDeColumnas = 12;
    private const int NivelDelDocumento = 3;

    /// <summary>Lo que un informe entrega para pintarse.</summary>
    private sealed record Armado(string Subtitulo, Dictionary<int, CifrasDeCuenta> PorCuenta, IReadOnlyList<ColumnaDePresupuesto> Columnas, PeriodoDelInforme Periodo)
    {
        public int Otras { get; init; }
        public string? Titulo { get; init; }
        public List<string> Notas { get; init; } = [];
        public IReadOnlyDictionary<int, string> Explicaciones { get; init; } = new Dictionary<int, string>();
        public IReadOnlyList<TablaExportable> Bloques { get; init; } = [];
        public int? Nivel { get; init; }
        /// <summary>Sólo estas cuentas, de mayor a menor diferencia y sin sus superiores (desviaciones).</summary>
        public Func<RenglonDePresupuesto, bool>? SoloHojas { get; init; }
    }

    public async Task<Result<TablaExportable>> Handle(BudgetReportQuery request, CancellationToken ct)
    {
        var (o, hoy) = (request.Opciones, clock.HoyLocal);
        var (desde, hasta) = (request.Filtros.Desde(hoy), request.Filtros.Hasta(hoy));
        if (desde.Year != hasta.Year || hasta < desde) return Result.Failure<TablaExportable>(MovimientosContables.RangoInvalido);
        var reglas = await configuracion.LeerAsync(ct);
        if (reglas.IsFailure) return Result.Failure<TablaExportable>(reglas.Error);
        var preparada = await BaseDelInforme.PrepararAsync(db, alcance, clock, request.Filtros, hasta.Year, hasta.Month, ct);
        if (preparada.IsFailure) return Result.Failure<TablaExportable>(preparada.Error);
        var b = preparada.Value;

        var versiones = await b.VersionesAsync(ct);
        var elegido = await b.ElegirAsync(o.Version, versiones, ct);
        if (elegido.IsFailure) return Result.Failure<TablaExportable>(elegido.Error);
        var ppto = elegido.Value;
        var periodo = new PeriodoDelInforme(hasta.Year, desde.Month, hasta.Month, reglas.Value.Umbrales);
        var columnas = ColumnasDePresupuesto.Elegir(request.Vista, request.Filtros.Columns, request.Vista == V.Ejecucion ? "ejecutado" : null);

        var armado = request.Vista switch
        {
            V.MesAMes => Result.Success(await MesAMesAsync(b, ppto, o, periodo, ct)),
            V.Cierre => Result.Success(await CierreAsync(b, ppto, o, periodo, columnas, ct)),
            V.AniosAnteriores => Result.Success(await AniosAnterioresAsync(b, ppto, o, periodo, hoy, ct)),
            V.PorDimension => Result.Success(await PorDimensionAsync(b, ppto, o, periodo, ct)),
            V.Comparativo => await ComparativoAsync(b, ppto, o, periodo, columnas, versiones, ct),
            V.Aprobado => Result.Success(await AprobadoAsync(b, ppto, periodo, columnas, ct)),
            _ => Result.Success(await DelPeriodoAsync(b, ppto, o, periodo, columnas, versiones, request.Vista == V.Desviaciones, ct)),
        };
        if (armado.IsFailure) return Result.Failure<TablaExportable>(armado.Error);

        var tabla = await TablaAsync(b, V.Buscar(request.Vista)!, armado.Value, ppto, o, request.Filtros, ct);
        if (request.Filtros.EsExportacion)
            await audit.EmitirExportacionAsync($"budget-{request.Vista}", new { opciones = o, filtros = request.Filtros }, request.Filtros.FormatoNormalizado, tabla.ContarFilas(), ct);
        return Result.Success(tabla);
    }

    // ------------------------------------------------------------------------------------------------------------------------- los informes --

    private static void Poner(Dictionary<int, CifrasDeCuenta> d, IEnumerable<LineaPresupuestada> lineas, Func<CifrasDeCuenta, decimal[]> donde, int otras = 0)
    {
        foreach (var l in lineas) donde(BaseDelInforme.En(d, l.AccountId, otras))[l.Month - 1] += l.Amount;
    }

    private static async Task<(Dictionary<int, CifrasDeCuenta> PorCuenta, List<MovimientoDelMes> Libro, bool HayApertura)> CifrasAsync(
        BaseDelInforme b, PresupuestoElegido ppto, bool conApertura, CancellationToken ct)
    {
        var d = new Dictionary<int, CifrasDeCuenta>();
        Poner(d, ppto.Lineas, x => x.Presupuesto);
        var (libro, apertura) = await b.EjecutadoAsync(ppto.Lineas, conApertura, ct);
        foreach (var m in libro) BaseDelInforme.En(d, m.AccountId, 0).Ejecutado[m.Month - 1] += b.Neto(m);
        foreach (var m in apertura) BaseDelInforme.En(d, m.AccountId, 0).Apertura += b.Neto(m);
        return (d, libro, apertura.Count > 0);
    }

    private async Task<Armado> DelPeriodoAsync(BaseDelInforme b, PresupuestoElegido ppto, O o, PeriodoDelInforme p, IReadOnlyList<ColumnaDePresupuesto> columnas,
        IReadOnlyList<BaseDelInforme.Version> versiones, bool desviaciones, CancellationToken ct)
    {
        // Lo de la apertura va de enero a su corte y no se puede partir: sólo entra en un período que empiece en enero.
        var conApertura = o.IncludeOpening && p.DesdeMes == 1;
        var (d, _, hay) = await CifrasAsync(b, ppto, conApertura, ct);
        var notas = new List<string>();
        if (o.IncludeOpening)
            notas.Add(!conApertura ? "Lo ejecutado antes de la apertura no se incluyó: va de enero al corte en un solo valor, y este período no empieza en enero."
                : hay ? "«Antes de la apertura» es lo que la empresa ya había ejecutado en el año cuando entró al ERP; está sumado en «Ejecutado»."
                : "La apertura no trae ingresos, gastos ni costos de este año: no hay nada que sumar.");
        if (columnas.Any(c => c.Clave == "presupuesto-inicial") && versiones.FirstOrDefault() is { } primera)
            Poner(d, (await b.ElegirAsync(primera.Numero.ToString(), versiones, ct)).Value.Lineas, x => x.Referencia);
        if (conApertura && hay)
        {
            var lista = columnas.ToList();
            lista.Insert(lista.FindIndex(c => c.Clave == "ejecutado") + 1, new("apertura", "Antes de la apertura", TipoDeColumna.MontoContable, r => r.V.Apertura));
            columnas = lista;
        }
        var u = p.Umbrales;
        notas.Add($"«Atención» desde {u.Atencion:0.##} % de diferencia desfavorable y «Desviada» desde {u.Desviacion:0.##} %{(u.MinimoEnPesos > 0m ? $", si pasa de {u.MinimoEnPesos:N0} pesos" : string.Empty)}. "
            + "Más ingreso que lo previsto es favorable; más gasto o más costo, desfavorable.");
        var explicaciones = columnas.Any(c => c.Clave == "explicacion") ? await ExplicacionesAsync(b, p, ct) : new Dictionary<int, string>();
        var (porcentaje, pesos) = (o.MinPercent ?? u.Atencion, o.MinAmount ?? u.MinimoEnPesos);
        if (desviaciones) notas.Add($"Salen las cuentas con {porcentaje:0.##} % o más de diferencia{(pesos > 0m ? $" y {pesos:N0} pesos o más" : string.Empty)}, a favor o en contra, y las que no tenían presupuesto.");
        return new Armado(Meses(p), d, columnas, p)
        {
            Notas = notas, Explicaciones = explicaciones,
            SoloHojas = !desviaciones ? null : r =>
            {
                var diferencia = Math.Abs(r.Ejecutado - r.Presupuesto);
                return diferencia > 0m && diferencia >= pesos && (SemaforoDePresupuesto.PorcentajeDeDiferencia(r.Presupuesto, r.Ejecutado) is not { } x || Math.Abs(x) >= porcentaje);
            },
        };
    }

    private async Task<Dictionary<int, string>> ExplicacionesAsync(BaseDelInforme b, PeriodoDelInforme p, CancellationToken ct)
    {
        var notas = await db.BudgetNotes.AsNoTracking().Where(n => n.Year == p.Anio && n.Month >= p.DesdeMes && n.Month <= p.HastaMes && !n.IsDeleted)
            .OrderBy(n => n.Month).ThenBy(n => n.CreatedAt).Select(n => new { n.AccountId, n.Month, n.BranchId, n.CostCenterId, n.Text }).ToListAsync(ct);
        return notas.Where(n => (n.BranchId is null || b.C.Alcance.Permite(n.BranchId.Value)) && (b.C.SucursalId is null || n.BranchId is null || n.BranchId == b.C.SucursalId)
                                && (b.C.CentroDeCostoId is null || n.CostCenterId is null || n.CostCenterId == b.C.CentroDeCostoId))
            .GroupBy(n => n.AccountId).ToDictionary(g => g.Key, g => string.Join(" · ", g.Select(n => $"{NombreDelMes(n.Month)}: {n.Text}")));
    }

    private static async Task<Armado> MesAMesAsync(BaseDelInforme b, PresupuestoElegido ppto, O o, PeriodoDelInforme p, CancellationToken ct)
    {
        var (d, _, _) = await CifrasAsync(b, ppto, false, ct);
        var cifra = string.IsNullOrWhiteSpace(o.Measure) ? O.Ejecutado : o.Measure;
        Func<CifrasDeCuenta, int, decimal> del = cifra switch
        {
            O.Presupuestado => (v, i) => v.Presupuesto[i],
            O.Diferencia => (v, i) => v.Ejecutado[i] - v.Presupuesto[i],
            _ => (v, i) => v.Ejecutado[i],
        };
        var meses = Enumerable.Range(p.DesdeMes - 1, p.HastaMes - p.DesdeMes + 1).ToList();
        List<ColumnaDePresupuesto> columnas = [.. meses.Select(i => new ColumnaDePresupuesto($"mes-{i + 1}", Titulo(NombreDelMes(i + 1)), TipoDeColumna.MontoContable, r => del(r.V, i))),
            new("total", "Total", TipoDeColumna.MontoContable, r => meses.Sum(i => del(r.V, i)))];
        return new Armado($"{NombreDeLaCifra(cifra)} · {Meses(p)}", d, columnas, p);
    }

    private static async Task<Armado> CierreAsync(BaseDelInforme b, PresupuestoElegido ppto, O o, PeriodoDelInforme p, IReadOnlyList<ColumnaDePresupuesto> columnas, CancellationToken ct)
    {
        // Sin lo de antes de la apertura el cierre saldría corto: aquí se suma siempre.
        var (d, libro, hay) = await CifrasAsync(b, ppto, true, ct);
        var notas = new List<string>();
        if (hay) notas.Add("Lo ejecutado incluye lo que la empresa traía del año en su apertura.");
        var faltan = ArmadoDePresupuesto.Meses - p.HastaMes;
        if (o.ClosingMethod == O.Tendencia)
        {
            // Sin apertura, los meses anteriores al primer movimiento no son meses en cero: la empresa todavía no llevaba su contabilidad aquí.
            var primero = hay || libro.Count == 0 ? 1 : libro.Min(m => m.Month);
            var llevados = libro.Count == 0 && !hay ? 0 : p.HastaMes - primero + 1;
            p = p with { MesesDeTendencia = llevados };
            notas.Add(llevados == 0 ? "No hay nada ejecutado todavía: no hay tendencia que seguir."
                : $"«Por venir» es el promedio mensual de {llevados} {(llevados == 1 ? "mes" : "meses")} por los {faltan} que faltan. Una cuenta que se mueve una vez al año queda sobrestimada: compárela con el otro método.");
        }
        else notas.Add($"«Por venir» es lo presupuestado para los {faltan} meses que faltan.");
        return new Armado($"Ejecutado a {NombreDelMes(p.HastaMes)} de {p.Anio} y cierre estimado del año", d, columnas, p) { Notas = notas };
    }

    private async Task<Armado> AniosAnterioresAsync(BaseDelInforme b, PresupuestoElegido ppto, O o, PeriodoDelInforme p, DateOnly hoy, CancellationToken ct)
    {
        var cuantos = o.Years ?? 3;
        var anios = Enumerable.Range(p.Anio - cuantos, cuantos).ToList();
        var ultimoCompleto = new DateOnly(hoy.Year, hoy.Month, 1).AddDays(-1);
        var finDelAnterior = new DateOnly(p.Anio - 1, 12, 31);
        var historia = await HistoriaParaProyectar.LeerAsync(db, b.Plan,
            new PedidoDeHistoria(anios[0], ultimoCompleto < finDelAnterior ? ultimoCompleto : finDelAnterior, BudgetDetail.BranchAndCenter), ct);

        var d = new Dictionary<int, CifrasDeCuenta>();
        Poner(d, ppto.Lineas, x => x.Presupuesto, cuantos);
        var meses = new int[cuantos];
        foreach (var (clave, h) in historia)
        {
            if (!b.Entra(clave.Cuenta) || !Visible(clave)) continue;
            foreach (var a in h.Anios)
            {
                BaseDelInforme.En(d, clave.Cuenta, cuantos).Otras[a.Anio - anios[0]] += a.Total;
                meses[a.Anio - anios[0]] = Math.Max(meses[a.Anio - anios[0]], a.MesesConDato);
            }
        }
        List<ColumnaDePresupuesto> columnas = [.. anios.Select((a, i) => new ColumnaDePresupuesto($"anio-{a}", $"Ejecutado {a}", TipoDeColumna.MontoContable, r => r.V.Otras[i])),
            new("presupuesto-anual", $"Presupuesto {p.Anio}", TipoDeColumna.MontoContable, r => r.PresupuestoDelAnio),
            new("diferencia", $"Diferencia con {p.Anio - 1}", TipoDeColumna.MontoContable, r => r.PresupuestoDelAnio - r.V.Otras[^1]),
            new("variacion-porcentual", "Dif. %", TipoDeColumna.PorcentajeContable, r => SemaforoDePresupuesto.PorcentajeDeDiferencia(r.V.Otras[^1], r.PresupuestoDelAnio))];
        var incompletos = anios.Select((a, i) => (Anio: a, Meses: meses[i])).Where(x => x.Meses < ArmadoDePresupuesto.Meses).ToList();
        var notas = new List<string> { "Lo ejecutado sale del libro; antes de la entrada al ERP, de la apertura y del histórico cargado." };
        if (incompletos.Count > 0)
            notas.Add($"Atención, años incompletos: {string.Join("; ", incompletos.Select(x => x.Meses == 0 ? $"{x.Anio} sin información" : $"{x.Anio} con {x.Meses} de 12 meses"))}. Cargue el histórico para compararlos.");
        if (b.C.Alcance.Restringido) notas.Add("El histórico sin sucursal no se muestra: su usuario sólo ve algunas sucursales.");
        return new Armado($"Presupuesto {p.Anio} contra lo ejecutado de {anios[0]} a {anios[^1]}", d, columnas, p) { Otras = cuantos, Notas = notas };

        bool Visible(ClaveDeProyeccion k) => (!b.C.Alcance.Restringido || (k.Sucursal is { } s && b.C.Alcance.Permite(s)))
            && (b.C.SucursalId is null || k.Sucursal == b.C.SucursalId) && (b.C.CentroDeCostoId is null || k.Centro == b.C.CentroDeCostoId);
    }

    private async Task<Armado> PorDimensionAsync(BaseDelInforme b, PresupuestoElegido ppto, O o, PeriodoDelInforme p, CancellationToken ct)
    {
        var porCentro = o.By == O.Centro;
        var cifra = string.IsNullOrWhiteSpace(o.Measure) ? O.Ejecutado : o.Measure;
        var valores = new List<(int Cuenta, int? Donde, decimal Valor)>();
        bool EnElPeriodo(int mes) => mes >= p.DesdeMes && mes <= p.HastaMes;
        if (cifra != O.Ejecutado)
            valores.AddRange(ppto.Lineas.Where(l => EnElPeriodo(l.Month)).Select(l => (l.AccountId, porCentro ? l.CostCenterId : l.BranchId, cifra == O.Diferencia ? -l.Amount : l.Amount)));
        if (cifra != O.Presupuestado)
        {
            var (libro, _) = await b.EjecutadoAsync(ppto.Lineas, false, ct);
            valores.AddRange(libro.Where(m => EnElPeriodo(m.Month)).Select(m => (m.AccountId, porCentro ? m.CostCenterId : (int?)m.BranchId, b.Neto(m))));
        }

        var nombres = porCentro
            ? await db.CostCenters.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(x => x.Id, x => x.Name, ct)
            : await db.Branches.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var porValor = valores.Where(v => v.Donde is not null).GroupBy(v => v.Donde!.Value).OrderByDescending(g => g.Sum(v => Math.Abs(v.Valor))).Select(g => g.Key).ToList();
        var propias = porValor.Take(MaximoDeColumnas).OrderBy(id => nombres.GetValueOrDefault(id), StringComparer.CurrentCulture).ToList();
        var (hayOtras, haySin) = (porValor.Count > propias.Count, valores.Any(v => v.Donde is null));
        // Las propias, luego «Otras» y al final lo que no dice sucursal o centro.
        var (enOtras, sinAsignar, cuantas) = (propias.Count, propias.Count + 1, propias.Count + 2);
        var d = new Dictionary<int, CifrasDeCuenta>();
        foreach (var (cuenta, donde, valor) in valores)
        {
            var i = donde is not { } id ? sinAsignar : propias.IndexOf(id) is >= 0 and var lugar ? lugar : enOtras;
            BaseDelInforme.En(d, cuenta, cuantas).Otras[i] += valor;
        }
        ColumnaDePresupuesto Columna(string nombre, int i) => new($"columna-{i}", nombre, TipoDeColumna.MontoContable, r => r.V.Otras[i]);
        List<ColumnaDePresupuesto> columnas = [.. propias.Select((id, i) => Columna(nombres.GetValueOrDefault(id) ?? "(sin nombre)", i))];
        if (hayOtras) columnas.Add(Columna(porCentro ? "Otros" : "Otras", enOtras));
        if (haySin) columnas.Add(Columna("Sin asignar", sinAsignar));
        columnas.Add(new("total", "Total", TipoDeColumna.MontoContable, r => r.V.Otras.Sum()));
        var notas = new List<string>();
        if (haySin) notas.Add($"«Sin asignar» es lo de toda la empresa, sin {(porCentro ? "centro de costo" : "sucursal")}: no se reparte.");
        if (hayOtras) notas.Add($"Se muestran las {MaximoDeColumnas} de mayor valor; las demás van juntas. Con el filtro puede ver una sola.");
        return new Armado($"{NombreDeLaCifra(cifra)} por {(porCentro ? "centro de costo" : "sucursal")} · {Meses(p)}", d, columnas, p) { Otras = cuantas, Notas = notas };
    }

    private static async Task<Result<Armado>> ComparativoAsync(BaseDelInforme b, PresupuestoElegido ahora, O o, PeriodoDelInforme p, IReadOnlyList<ColumnaDePresupuesto> columnas,
        IReadOnlyList<BaseDelInforme.Version> versiones, CancellationToken ct)
    {
        // Sin decir con qué: una versión, con la anterior; un escenario, con el presupuesto vigente.
        var contra = !string.IsNullOrWhiteSpace(o.Against) ? o.Against
            : ahora.Version is { } n ? versiones.LastOrDefault(v => v.Numero < n)?.Numero.ToString()
            : BaseDelInforme.Vigente(versiones)?.Numero.ToString();
        if (contra is null) return Result.Failure<Armado>(ErroresDeInformes.NothingToCompare);
        var antes = await b.ElegirAsync(contra, versiones, ct);
        if (antes.IsFailure) return Result.Failure<Armado>(antes.Error);
        var d = new Dictionary<int, CifrasDeCuenta>();
        Poner(d, ahora.Lineas, x => x.Presupuesto);
        Poner(d, antes.Value.Lineas, x => x.Referencia);
        var notas = new List<string> { $"Antes: {antes.Value.Nota}", $"Ahora: {ahora.Nota}" };
        if (!string.IsNullOrWhiteSpace(ahora.Motivo)) notas.Add($"Motivo del cambio de la {ahora.Nombre.ToLowerInvariant()}: {ahora.Motivo}");
        return Result.Success(new Armado($"{ahora.Nombre} contra {Minuscula(antes.Value.Nombre)} · {p.Anio}", d, columnas, p) { Notas = notas, Explicaciones = ahora.Explicaciones });
    }

    private async Task<Armado> AprobadoAsync(BaseDelInforme b, PresupuestoElegido ppto, PeriodoDelInforme p, IReadOnlyList<ColumnaDePresupuesto> columnas, CancellationToken ct)
    {
        var d = new Dictionary<int, CifrasDeCuenta>();
        Poner(d, ppto.Lineas, x => x.Presupuesto);
        var bloques = new List<TablaExportable>();
        var supuestos = ppto.ScenarioId is not { } id ? [] : await db.BudgetAssumptions.AsNoTracking().Where(a => a.ScenarioId == id && !a.IsDeleted).OrderBy(a => a.Kind).ToListAsync(ct);
        if (supuestos.Count > 0)
            bloques.Add(new TablaExportable("Supuestos", string.Empty, [new("Supuesto"), new("Valor"), new("Aumento"), new("Fuente")],
                supuestos.Select(a => new FilaExportable([Titulo(NombresDeProyeccion.De(a.Kind)), Valor(a), $"{a.Increase * 100m:0.##} %", $"{(a.IsEstimated ? "Estimado" : "Oficial")}{(string.IsNullOrWhiteSpace(a.Source) ? string.Empty : $" · {a.Source}")}"])).ToList(), null, []));
        bloques.Add(new TablaExportable("Firmas", string.Empty, [new("Cargo"), new("Nombre"), new("Firma")],
            [new(["Elaboró", string.Empty, string.Empty]), new(["Gerencia", string.Empty, string.Empty]), new(["Presidencia del consejo de administración", string.Empty, string.Empty])], null, []));
        var aprobado = ppto.Estado == BudgetStatus.Approved;
        return new Armado(aprobado ? $"Año {p.Anio} · {Minuscula(ppto.Nombre)}, aprobado el {ppto.AprobadoEl:dd/MM/yyyy}" : $"Año {p.Anio} · {Minuscula(ppto.Nombre)}, sin aprobar", d, columnas, p)
        {
            Titulo = aprobado ? $"Presupuesto {p.Anio}" : $"Presupuesto {p.Anio} (borrador)", Bloques = bloques, Nivel = NivelDelDocumento, Explicaciones = ppto.Explicaciones,
        };

        static string Valor(BudgetAssumption a) => a.Kind == BudgetFactor.Ipc ? $"{a.Value:0.##} %" : $"$ {a.Value.ToString("N2", FormatoDelProducto.Cultura)}";
    }

    // ----------------------------------------------------------------------------------------------------------------------------- la tabla --

    private async Task<TablaExportable> TablaAsync(BaseDelInforme b, V.Vista vista, Armado a, PresupuestoElegido ppto, O o, FiltrosDeInforme filtros, CancellationToken ct)
    {
        var nivel = filtros.Level ?? a.Nivel ?? await db.AccountingSetups.AsNoTracking().Where(s => !s.IsDeleted).Select(s => (int?)s.MovementLevel).FirstOrDefaultAsync(ct) ?? 6;
        var total = b.Subir(a.PorCuenta, a.Otras);
        RenglonDePresupuesto Renglon(JerarquiaDelPlan.Cuenta x) => new(x.Code, x.Name, SemaforoDePresupuesto.Sentido(x.Code, x.Nature), total[x.Id], a.Periodo) { Explicacion = a.Explicaciones.GetValueOrDefault(x.Id) };
        var candidatas = b.Plan.Cuentas.Where(x => x.Level <= nivel && total.TryGetValue(x.Id, out var v) && !v.EsCero).OrderBy(x => x.Code, StringComparer.Ordinal)
            .Select(x => (Cuenta: x, Renglon: Renglon(x))).ToList();

        // Se decide sobre el renglón de más detalle; uno de agrupación sale si sale alguno de los suyos.
        bool EsHoja(JerarquiaDelPlan.Cuenta x) => x.IsMovement || x.Level == nivel;
        var hojas = candidatas.Where(x => EsHoja(x.Cuenta) && Sale(o.Show, x.Renglon) && a.SoloHojas?.Invoke(x.Renglon) != false).ToList();
        List<(JerarquiaDelPlan.Cuenta Cuenta, RenglonDePresupuesto Renglon)> salen;
        if (a.SoloHojas is not null) salen = hojas.OrderByDescending(x => Math.Abs(x.Renglon.Ejecutado - x.Renglon.Presupuesto)).ToList();
        else
        {
            var conSuperiores = hojas.SelectMany(x => b.Plan.Ancestros(x.Cuenta).Append(x.Cuenta)).Select(x => x.Id).ToHashSet();
            salen = candidatas.Where(x => conSuperiores.Contains(x.Cuenta.Id)).ToList();
        }

        var conTono = a.Columnas.Any(c => c.Clave == ColumnasDePresupuesto.ClaveDeEstado);
        FilaExportable Fila(RenglonDePresupuesto r, string? nodo, Guid? cuenta, bool resaltada) => new(
            [r.Codigo, r.Nombre, .. a.Columnas.Select(c => c.Valor(r)), nodo, cuenta, conTono ? (vista.Clave == V.Cierre ? r.SenalDelCierre : r.Senal).Tono : null], Resaltada: resaltada);
        var filas = salen.Select(x => Fila(x.Renglon, $"account:{x.Cuenta.Code}", x.Cuenta.PublicId, a.SoloHojas is null && x.Cuenta.Level == 1)).ToList();

        // Ingresos menos gastos y costos. Con las cuentas filtradas no sería el resultado de nada.
        var resumen = new List<DatoDeEncabezado>();
        if (a.SoloHojas is null && !b.FiltraCuentas && (string.IsNullOrWhiteSpace(o.Show) || o.Show == O.Todas))
        {
            var clases = HistoriaParaProyectar.ClasesDeResultado.Select(b.Plan.PorCodigo).OfType<JerarquiaDelPlan.Cuenta>().Where(x => total.ContainsKey(x.Id)).ToList();
            if (clases.Any(x => x.Nature == AccountNature.Credit) && clases.Any(x => x.Nature == AccountNature.Debit))
            {
                var resultado = new CifrasDeCuenta(a.Otras);
                foreach (var x in clases) resultado.Sumar(total[x.Id], x.Nature == AccountNature.Credit ? 1m : -1m);
                filas.Add(Fila(new RenglonDePresupuesto(string.Empty, "Resultado: ingresos menos gastos y costos", 1, resultado, a.Periodo), null, null, true));
            }
            var principal = a.Columnas.FirstOrDefault(c => c.Clave is "ejecutado" or "cierre" or "total" or "presupuesto-anual");
            if (principal is not null)
                resumen.AddRange(filas.Where(f => f.Resaltada && (f.Valores[0] is "" || HistoriaParaProyectar.EsDeResultado((string)f.Valores[0]!)))
                    .Select(f => new DatoDeEncabezado(f.Valores[0] is "" ? "Resultado" : (string)f.Valores[1]!, f.Valores[2 + a.Columnas.ToList().IndexOf(principal)], TipoDeColumna.MontoContable, f.Valores[0] is "")));
        }

        var notas = new List<string>(await EncabezadoDeInforme.NotasAsync(db, user, clock, filtros, $"{Meses(a.Periodo)}", b.C, ct));
        if (vista.Clave != V.Comparativo) notas.Add(ppto.Nota);
        notas.AddRange(a.Notas);
        if (FuenteDeEjecucion.NotaDeCruzadas(ppto.Lineas, b.Plan) is { } cruzadas) notas.Add(cruzadas);
        var bloques = a.Bloques.ToList();
        var sinAsignar = vista.Clave is V.Comparativo ? [] : (await FuenteDeEjecucion.SinAsignarAsync(db, ppto.BudgetId, b.C, ct)).Where(l => b.Entra(l.AccountId)).ToList();
        if (sinAsignar.Count > 0) bloques.Insert(0, SinAsignar(sinAsignar, a.Periodo, b.Plan));

        return new TablaExportable(a.Titulo ?? vista.Nombre, a.Subtitulo,
            [new("Código"), new("Nombre"), .. a.Columnas.Select(c => new ColumnaExportable(c.Nombre, c.Tipo, c.EnLaTabla)), new("Nodo", Clave: "_nodo"), new("Cuenta", Clave: "_cuenta"),
             new("Tono", Clave: ColumnasDePresupuesto.ClaveDeTono)], filas, null, notas) { Bloques = bloques, Resumen = resumen };
    }

    private static bool Sale(string? show, RenglonDePresupuesto r) => show switch
    {
        O.ConPresupuesto => r.V.Presupuesto.Any(v => v != 0m),
        O.Desviadas => r.Senal.PideAtencion,
        O.SinMovimiento => r.Presupuesto != 0m && r.Ejecutado == 0m,
        O.SinPresupuesto => r.Presupuesto == 0m && r.Ejecutado != 0m,
        _ => true,
    };

    /// <summary>H9: lo presupuestado sin esa sucursal o centro, aparte y sin repartir.</summary>
    private static TablaExportable SinAsignar(List<LineaPresupuestada> lineas, PeriodoDelInforme p, JerarquiaDelPlan plan) =>
        new("Sin asignar a la sucursal o centro del filtro", string.Empty,
            [new("Código"), new("Nombre"), new("Presupuestado en el período", TipoDeColumna.MontoContable), new("Ppto. del año", TipoDeColumna.MontoContable)],
            lineas.GroupBy(l => l.AccountId).Select(g => (Cuenta: plan.PorId(g.Key), Lineas: g)).Where(x => x.Cuenta is not null).OrderBy(x => x.Cuenta!.Code, StringComparer.Ordinal)
                .Select(x => new FilaExportable([x.Cuenta!.Code, x.Cuenta.Name, x.Lineas.Where(l => l.Month >= p.DesdeMes && l.Month <= p.HastaMes).Sum(l => l.Amount), x.Lineas.Sum(l => l.Amount)])).ToList(),
            null, []);

    private static string NombreDelMes(int mes) => FormatoDelProducto.Cultura.DateTimeFormat.GetMonthName(mes);
    private static string Titulo(string texto) => texto.Length == 0 ? texto : char.ToUpper(texto[0], FormatoDelProducto.Cultura) + texto[1..];
    private static string Minuscula(string texto) => texto.Length == 0 ? texto : char.ToLower(texto[0], FormatoDelProducto.Cultura) + texto[1..];
    private static string Meses(PeriodoDelInforme p) => p.DesdeMes == p.HastaMes ? $"{Titulo(NombreDelMes(p.HastaMes))} de {p.Anio}" : $"{Titulo(NombreDelMes(p.DesdeMes))} a {NombreDelMes(p.HastaMes)} de {p.Anio}";
    private static string NombreDeLaCifra(string cifra) => cifra switch { O.Presupuestado => "Presupuestado", O.Diferencia => "Ejecutado menos presupuestado", _ => "Ejecutado" };
}

public static class ErroresDeInformes
{
    public static readonly Error NothingToCompare = new("Accounting.BudgetReport.NothingToCompare",
        "El presupuesto tiene una sola versión: elija con qué compararla, por ejemplo un escenario.");
}
