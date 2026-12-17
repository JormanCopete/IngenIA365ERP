using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Common.NationalValues;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.Contributions;

/// <summary>
/// 2026-12-01 (pedido del dueño): lo que rige hoy la cuota de una cuenta de aportes. Lo propio de la cuenta manda; lo que la cuenta no tiene sale de la
/// versión de la línea vigente. Valor nulo = no se pudo calcular (sin ingreso registrado o sin salario mínimo); 0 = la cuenta no cobra cuota. (nuevo)
/// </summary>
public sealed record CondicionesDeCuota(
    bool CuotaPropia,
    decimal? Valor,
    RepaymentPeriodicity Periodicidad,
    byte? DiaDeVencimiento,
    DateOnly? PrimerPago,
    RepaymentChannel? Canal);

/// <summary>
/// Lo que el estado de cuenta muestra de la cuota de una cuenta de aportes (los aportes no causan mora: sólo se cuenta lo vencido). 2026-12-03 (pedido del
/// dueño): <see cref="DiasVencido"/> son los días desde el vencimiento de la cuota más antigua sin pagar; entran a la mora máxima del estado de cuenta. (nuevo)
/// </summary>
public sealed record ResumenDeCuotasDeAportes(
    decimal? Cuota,
    RepaymentPeriodicity Periodicidad,
    DateOnly? PrimerVencimiento,
    DateOnly? ProximoVencimiento,
    decimal? ValorProximaCuota,
    int CuotasPagadas,
    int CuotasPendientes,
    int CuotasVencidas,
    decimal ValorVencido,
    int DiasVencido = 0)
{
    /// <summary>2026-12-17 (pedido del dueño): lo que falta por pagar de las cuotas ya generadas, vencidas o no: lo mismo que cobra la caja con
    /// «Todo para cancelar». Entra al «Total para cancelar» del estado de cuenta. (nuevo)</summary>
    public decimal ValorPendiente { get; init; }
}

/// <summary>
/// 2026-12-01 (pedido del dueño): el único sitio que dice qué cuota, periodicidad y día de vencimiento rigen una cuenta de aportes —los propios de la
/// cuenta y, en lo que no tenga, los de su línea—. Lo usan el generador de cuotas, la apertura (la cuota propuesta de la línea), la ficha de la cuenta
/// y el estado de cuenta de la persona, así los cuatro dicen lo mismo. (nuevo)
/// </summary>
public static class CondicionesDeCuotaDeAportes
{
    /// <summary>La periodicidad de las cuotas: la propia de la cuenta o la de la línea.</summary>
    public static RepaymentPeriodicity Periodicidad(MemberAccount cuenta, ContributionLineVersion version) =>
        cuenta.ContributionInstallmentPeriodicity ?? version.InstallmentPeriodicity;

    /// <summary>El día de vencimiento: el de la fecha del primer descuento de la cuenta o, sin ella, el de la línea (nulo = fin del período).</summary>
    public static byte? DiaDeVencimiento(MemberAccount cuenta, ContributionLineVersion version) =>
        cuenta.ContributionFirstDueDate is { } primerPago ? (byte)primerPago.Day : version.InstallmentDueDay;

    /// <summary>
    /// Lo que entra al cálculo de la cuota de un período: la cuota propia de la cuenta es un valor fijo tal como se digitó (sin el redondeo de la línea);
    /// sin ella, el modo de la línea. El reparto con el ahorro permanente es siempre el de la línea.
    /// </summary>
    public static EntradaDeCuotaDeAportes Entrada(MemberAccount cuenta, ContributionLineVersion version, decimal? ingreso, decimal? smmlv) =>
        cuenta.ContributionInstallmentAmount is { } valor
            ? new EntradaDeCuotaDeAportes(ContributionAmountMode.FixedAmount, valor, null, ingreso, null, 0m, version.InstallmentRoundingMode,
                FraccionPermanente(version), DeLaCuenta: true)
            : EntradaDeLaLinea(version, ingreso, smmlv);

    /// <summary>La entrada del cálculo con el modo de la línea.</summary>
    public static EntradaDeCuotaDeAportes EntradaDeLaLinea(ContributionLineVersion version, decimal? ingreso, decimal? smmlv) =>
        new(version.InstallmentMode, version.InstallmentAmount, version.InstallmentFraction, ingreso, smmlv, version.InstallmentRoundingUnit,
            version.InstallmentRoundingMode, FraccionPermanente(version));

    /// <summary>¿Necesita el salario mínimo el cálculo de la cuota de esta cuenta?</summary>
    public static bool PideSalarioMinimo(MemberAccount? cuenta, ContributionLineVersion version) =>
        cuenta?.ContributionInstallmentAmount is null && version.InstallmentMode == ContributionAmountMode.MinimumWageFraction;

    /// <summary>
    /// Las condiciones de las cuentas a <paramref name="fecha"/>, por Id de cuenta. Sin <paramref name="valores"/>, la cuota que es fracción del salario
    /// mínimo queda nula. Una cuenta cuya línea no tiene versión vigente no aparece.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, CondicionesDeCuota>> DeCuentasAsync(IApplicationDbContext db, IValoresNacionales? valores,
        IReadOnlyCollection<MemberAccount> cuentas, DateOnly fecha, CancellationToken ct)
    {
        var deAportes = cuentas.Where(c => c.Nature == LineNature.Contribution).ToList();
        if (deAportes.Count == 0) return new Dictionary<int, CondicionesDeCuota>();
        var lineas = deAportes.Select(c => c.CreditLineId).Distinct().ToArray();
        var versiones = (await db.ContributionLineVersions.AsNoTracking().Where(v => lineas.Contains(v.CreditLineId) && !v.IsDeleted).ToListAsync(ct))
            .GroupBy(v => v.CreditLineId)
            .ToDictionary(g => g.Key, g => VigenciaBitemporal.VigenteDeCartera(g.ToList(), fecha, DateTime.MaxValue));
        var titulares = deAportes.Where(c => c.ContributionInstallmentAmount is null
                                             && versiones.GetValueOrDefault(c.CreditLineId)?.InstallmentMode == ContributionAmountMode.IncomeFraction)
            .Select(c => c.HolderPersonId).Distinct().ToArray();
        var ingresos = await IngresosAsync(db, titulares, ct);
        var smmlv = deAportes.Any(c => versiones.GetValueOrDefault(c.CreditLineId) is { } v && PideSalarioMinimo(c, v))
            ? await SalarioMinimoAsync(valores, fecha, ct)
            : null;

        var condiciones = new Dictionary<int, CondicionesDeCuota>(deAportes.Count);
        foreach (var cuenta in deAportes)
        {
            if (versiones.GetValueOrDefault(cuenta.CreditLineId) is not { } version) continue;
            var (calculo, _) = CuotasDeAportes.Calcular(Entrada(cuenta, version, ingresos.GetValueOrDefault(cuenta.HolderPersonId), smmlv));
            condiciones[cuenta.Id] = new CondicionesDeCuota(cuenta.ContributionInstallmentAmount is not null, calculo?.Total,
                Periodicidad(cuenta, version), DiaDeVencimiento(cuenta, version), cuenta.ContributionFirstDueDate, cuenta.ContributionPaymentChannel);
        }
        return condiciones;
    }

    /// <summary>
    /// La cuota que propone la línea a <paramref name="fecha"/> para una cuenta nueva (la apertura la ofrece y se puede cambiar si la cooperativa pide la
    /// cuota de cada cuenta). Sin titular: la cuota que es fracción del ingreso queda nula. Nulo si la línea no tiene versión vigente.
    /// </summary>
    public static async Task<CondicionesDeCuota?> DeLaLineaAsync(IApplicationDbContext db, IValoresNacionales? valores, int lineaId, DateOnly fecha,
        CancellationToken ct)
    {
        var versiones = await db.ContributionLineVersions.AsNoTracking().Where(v => v.CreditLineId == lineaId && !v.IsDeleted).ToListAsync(ct);
        if (VigenciaBitemporal.VigenteDeCartera(versiones, fecha, DateTime.MaxValue) is not { } version) return null;
        var smmlv = PideSalarioMinimo(null, version) ? await SalarioMinimoAsync(valores, fecha, ct) : null;
        var (calculo, _) = CuotasDeAportes.Calcular(EntradaDeLaLinea(version, null, smmlv));
        return new CondicionesDeCuota(false, calculo?.Total, version.InstallmentPeriodicity, version.InstallmentDueDay, null, null);
    }

    /// <summary>
    /// Lo que el estado de cuenta muestra de una cuenta de aportes a <paramref name="fecha"/>: la cuota y la periodicidad que rigen, el primer
    /// vencimiento (la fecha del primer descuento o, sin ella, la primera cuota), la próxima cuota —la primera pendiente que no ha vencido o, si no hay, la
    /// del período siguiente al último generado— y lo pagado, pendiente y vencido. Puro.
    /// </summary>
    public static ResumenDeCuotasDeAportes Resumir(CondicionesDeCuota condiciones, IReadOnlyList<CuotaLeida> cuotas, string? ultimoPeriodoGenerado,
        DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(condiciones);
        ArgumentNullException.ThrowIfNull(cuotas);
        var vivas = cuotas.Where(q => !q.Cuota.Anulada).OrderBy(q => q.Cuota.DueDate).ToList();
        var vencidas = vivas.Where(q => q.EnMoraEl(fecha)).ToList();
        var siguiente = vivas.FirstOrDefault(q => q.Pendiente > 0m && q.Cuota.DueDate >= fecha);
        DateOnly? proxima = siguiente?.Cuota.DueDate;
        decimal? valorProxima = siguiente?.Pendiente;
        if (siguiente is null && condiciones.Valor is > 0m
            && SiguientePorGenerar(condiciones, ultimoPeriodoGenerado, fecha) is { } periodo)
        {
            proxima = periodo.Vencimiento;
            valorProxima = condiciones.Valor;
        }
        return new ResumenDeCuotasDeAportes(
            condiciones.Valor,
            condiciones.Periodicidad,
            condiciones.PrimerPago ?? vivas.Select(q => (DateOnly?)q.Cuota.DueDate).FirstOrDefault(),
            proxima,
            valorProxima,
            vivas.Count(q => q.Pendiente == 0m),
            vivas.Count(q => q.Pendiente > 0m),
            vencidas.Count,
            vencidas.Sum(q => q.Pendiente),
            vencidas.Count == 0 ? 0 : fecha.DayNumber - vencidas.Min(q => q.Cuota.DueDate).DayNumber)
        {
            ValorPendiente = vivas.Sum(q => q.Pendiente),
        };
    }

    /// <summary>
    /// El primer período que todavía no tiene cuota: desde el que contiene <paramref name="fecha"/> (o la fecha del primer descuento, si es posterior),
    /// saltando los ya generados. Nulo si la periodicidad no admite cuotas.
    /// </summary>
    public static PeriodoDeCuota? SiguientePorGenerar(CondicionesDeCuota condiciones, string? ultimoPeriodoGenerado, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(condiciones);
        var desde = condiciones.PrimerPago is { } primero && primero > fecha ? primero : fecha;
        var periodo = CuotasDeAportes.PeriodoDe(condiciones.Periodicidad, condiciones.DiaDeVencimiento, desde);
        for (var i = 0; periodo is not null && ultimoPeriodoGenerado is not null && string.CompareOrdinal(periodo.Clave, ultimoPeriodoGenerado) <= 0 && i < 500; i++)
            periodo = CuotasDeAportes.PeriodoDe(condiciones.Periodicidad, condiciones.DiaDeVencimiento, periodo.Hasta.AddDays(1));
        return periodo;
    }

    private static decimal? FraccionPermanente(ContributionLineVersion version) =>
        version.PermanentSavingsLineId is null ? null : version.PermanentSavingsFraction;

    private static async Task<Dictionary<int, decimal?>> IngresosAsync(IApplicationDbContext db, int[] personas, CancellationToken ct)
    {
        if (personas.Length == 0) return [];
        return (await db.Associates.AsNoTracking().Where(a => personas.Contains(a.PersonId) && !a.IsDeleted)
                .Select(a => new { a.PersonId, a.Id, a.ExternalSalary }).ToListAsync(ct))
            .GroupBy(a => a.PersonId).ToDictionary(g => g.Key, g => (decimal?)g.MaxBy(a => a.Id)!.ExternalSalary);
    }

    private static async Task<decimal?> SalarioMinimoAsync(IValoresNacionales? valores, DateOnly fecha, CancellationToken ct)
    {
        if (valores is null) return null;
        var leido = await valores.LeerAsync(CodigosDeValorNacional.Smmlv, string.Empty, fecha, null, ct);
        return leido.IsSuccess ? leido.Value.Valor : null;
    }
}
