using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Origination;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Origination.CreditLimits;

/// <summary>
/// El disponible de un cupo a una fecha (FR-058): cupo − saldos vivos − reservas vigentes − aprobadas sin desembolsar, con cada parte por
/// separado (api.md §7.1 <c>{ limit, used, reserved, approvedNotDisbursed, available }</c>). (nuevo)
/// </summary>
public sealed record DisponibleDeUnCupo(
    CreditLimit Cupo,
    decimal Limite,
    decimal Usado,
    decimal Reservado,
    decimal AprobadoSinDesembolsar)
{
    public decimal Consumido => Usado + Reservado + AprobadoSinDesembolsar;

    public decimal Disponible => Math.Max(0m, Limite - Consumido);

    /// <summary>
    /// 2026-11-27 (feature 028, R8): el capital de cada crédito de la persona como deudora que suma en <see cref="Usado"/>, por crédito: lo que la recogida
    /// de uno de ellos libera del cupo.
    /// </summary>
    public IReadOnlyDictionary<int, decimal> CapitalPorCredito { get; init; } = new Dictionary<int, decimal>();

    /// <summary>
    /// 2026-11-30 (pedido del dueño, COOFLOPAL): es el cupo por defecto de los clientes (<c>Cupo.ClientesConCupoPorDefecto</c>), no uno otorgado:
    /// <see cref="Cupo"/> no está guardado (su <c>Id</c> es 0) y ningún crédito ni reserva lo toma.
    /// </summary>
    public bool PorDefecto { get; init; }
}

/// <summary>Los disponibles de una persona: el consolidado, los de cada línea y el rotativo (los que rigen a la fecha). (nuevo)</summary>
public sealed record DisponibilidadDeCupos(
    DisponibleDeUnCupo? Consolidado,
    IReadOnlyList<DisponibleDeUnCupo> PorLinea,
    IReadOnlyList<DisponibleDeUnCupo> Rotativos);

/// <summary>
/// El disponible de cupo (feature 013, US2 bloque 6B; T0405; FR-049, FR-058; data-model §2.10): <b>se calcula, nunca se guarda</b>. Cada cupo que
/// rige a la fecha (la última versión firme, <see cref="VersionesDeCupo"/>) menos lo que lo consume:
/// <list type="bullet">
/// <item><b>consolidado</b>: el capital vivo de los créditos de la persona como deudora (suma de las filas de capital del libro), sus reservas de
/// número vigentes y sus solicitudes aprobadas sin desembolsar;</item>
/// <item><b>por línea</b>: lo mismo, sólo de esa línea;</item>
/// <item><b>rotativo</b>: los créditos y las reservas que tomaron alguna versión de ese cupo. Con la línea nula vale para toda línea de origen
/// comercial aplicable (C54).</item>
/// </list>
/// Para la originación (<see cref="IDisponibleDeCupo"/>) aplica el de la línea si lo hay; si no, el consolidado; si no, el rotativo de la línea
/// (o el general, si la línea admite origen comercial). (nuevo)
/// </summary>
public sealed class DisponibleDeCupo(IApplicationDbContext db, VersionVigenteDeLinea versiones, ILectorDeParametros? parametros = null) : IDisponibleDeCupo
{
    /// <summary>El motivo del cupo por defecto de los clientes (no se guarda).</summary>
    public const string MotivoDelCupoPorDefecto = "Cupo por defecto de los clientes (Cupo.MontoPorDefectoDeClientes)";

    private static readonly LoanStatus[] Vivos = [LoanStatus.PendingDisbursement, LoanStatus.Active];

    public async Task<DisponibleDeCupoCalculado> CalcularAsync(int personId, int creditLineId, DateOnly fecha, CancellationToken ct)
    {
        var d = await DetalleAsync(personId, fecha, ct);
        var aplicable = d.PorLinea.FirstOrDefault(c => c.Cupo.CreditLineId == creditLineId)
                        ?? d.Consolidado
                        ?? d.Rotativos.FirstOrDefault(c => c.Cupo.CreditLineId == creditLineId)
                        ?? (await AdmiteOrigenComercialAsync(creditLineId, fecha, ct) ? d.Rotativos.FirstOrDefault(c => c.Cupo.CreditLineId is null) : null);
        return aplicable is null
            ? DisponibleDeCupoCalculado.SinCupo
            : new DisponibleDeCupoCalculado(true, aplicable.Limite, aplicable.Consumido, aplicable.Disponible, aplicable.Cupo.PublicId)
            {
                CapitalPorCredito = aplicable.CapitalPorCredito,
            };
    }

    /// <summary>
    /// US6 (T0581; FR-058, C54): el cupo que aplica a una venta a crédito de Comercial y su disponible —el de la línea si lo hay; si no, el rotativo
    /// de la línea; si no, el rotativo general (línea nula, para toda línea comercial aplicable); si no, el consolidado—; nulo si la persona no
    /// tiene cupo que aplique. <paramref name="sinElPago"/> deja fuera la reserva de ese pago de Comercial: la evaluación de una venta la mide
    /// «sin contarla» (FR-051). Lo usan <c>ConsultasDeCartera</c>, <c>ReservasDeCartera</c> y la evaluación de la venta.
    /// <para>2026-11-30 (pedido del dueño, COOFLOPAL): si no aplica ningún cupo otorgado, la persona no es asociada y la cooperativa encendió
    /// <c>Cupo.ClientesConCupoPorDefecto</c>, aplica el <b>cupo por defecto de los clientes</b>: <c>Cupo.MontoPorDefectoDeClientes</c> menos lo que la
    /// persona ya debe, medido como un consolidado (<see cref="DisponibleDeUnCupo.PorDefecto"/>). No se guarda: ningún crédito ni reserva lo toma.</para>
    /// </summary>
    public async Task<DisponibleDeUnCupo?> ParaVentaAsync(int personId, int? creditLineId, DateOnly fecha, CancellationToken ct, Guid? sinElPago = null)
    {
        var d = await DetalleAsync(personId, fecha, ct, sinElPago);
        return (creditLineId is { } linea ? d.PorLinea.FirstOrDefault(c => c.Cupo.CreditLineId == linea) : null)
               ?? (creditLineId is { } l2 ? d.Rotativos.FirstOrDefault(c => c.Cupo.CreditLineId == l2) : null)
               ?? d.Rotativos.FirstOrDefault(c => c.Cupo.CreditLineId is null)
               ?? d.Consolidado
               ?? await PorDefectoAsync(personId, fecha, sinElPago, ct);
    }

    /// <summary>El monto del cupo por defecto de los clientes a la fecha, o nulo si la cooperativa no lo usa (apagado, sin monto o sin lector).</summary>
    public async Task<decimal?> MontoPorDefectoDeClientesAsync(DateOnly fecha, CancellationToken ct)
    {
        if (parametros is null) return null;
        var activo = await parametros.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.CupoClientesConCupoPorDefecto, fecha, ct: ct);
        if (!activo.IsSuccess || !activo.Value.Como<bool>()) return null;
        var monto = await parametros.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.CupoMontoPorDefectoDeClientes, fecha, ct: ct);
        return monto.IsSuccess && monto.Value.Valor is decimal m && m > 0m ? m : null;
    }

    private async Task<DisponibleDeUnCupo?> PorDefectoAsync(int personId, DateOnly fecha, Guid? sinElPago, CancellationToken ct)
    {
        if (await MontoPorDefectoDeClientesAsync(fecha, ct) is not { } monto) return null;
        var asociado = await db.People.AsNoTracking().Where(p => p.Id == personId).Select(p => p.IsAssociate).FirstOrDefaultAsync(ct);
        if (asociado) return null;
        var cupo = CreditLimit.NuevaVersion(personId, CreditLimitKind.Consolidated, null, monto, CreditLimitOrigin.Assigned, fecha, 1,
            DateTime.SpecifyKind(fecha.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc), MotivoDelCupoPorDefecto, null);
        var d = await DetalleAsync(personId, fecha, ct, sinElPago, cupo);
        return d.Consolidado is { } medido ? medido with { PorDefecto = true } : null;
    }

    /// <summary>Los disponibles de los cupos de la persona que rigen a la fecha (los que están en cero no cuentan).</summary>
    public async Task<DisponibilidadDeCupos> DetalleAsync(int personId, DateOnly fecha, CancellationToken ct) => await DetalleAsync(personId, fecha, ct, null);

    /// <summary>
    /// Los disponibles de los cupos de la persona que rigen a la fecha. US6 (T0581): el consolidado cuenta también el capital vivo de los créditos
    /// donde la persona es codeudora (FR-058, «como deudor y como codeudor»); <paramref name="sinElPago"/> deja fuera la reserva de ese pago.
    /// </summary>
    public Task<DisponibilidadDeCupos> DetalleAsync(int personId, DateOnly fecha, CancellationToken ct, Guid? sinElPago) =>
        DetalleAsync(personId, fecha, ct, sinElPago, null);

    /// <summary>Lo mismo; <paramref name="porDefecto"/> (sin guardar) se mide como el consolidado cuando la persona no tiene uno vigente.</summary>
    private async Task<DisponibilidadDeCupos> DetalleAsync(int personId, DateOnly fecha, CancellationToken ct, Guid? sinElPago, CreditLimit? porDefecto)
    {
        var todas = await VersionesDeCupo.DeAsync(db, [personId], ct);
        var vigentes = todas.GroupBy(v => (v.Kind, v.CreditLineId))
            .Select(g => VersionesDeCupo.Vigente(g, fecha))
            .OfType<CreditLimit>()
            .Where(v => v.Amount > 0m)
            .ToList();
        if (porDefecto is not null && vigentes.All(v => v.Kind != CreditLimitKind.Consolidated)) vigentes.Add(porDefecto);
        if (vigentes.Count == 0) return new DisponibilidadDeCupos(null, [], []);

        var creditos = await db.Loans.AsNoTracking().Where(l => !l.IsDeleted && l.DebtorPersonId == personId && Vivos.Contains(l.Status))
            .Select(l => new { l.Id, l.CreditLineId, l.CreditLimitId }).ToListAsync(ct);
        var comoCodeudor = await (from p in db.LoanParties.AsNoTracking()
                                  join l in db.Loans.AsNoTracking() on p.LoanId equals l.Id
                                  where p.PersonId == personId && p.Role == CreditPartyRole.CoDebtor && !p.IsDeleted && p.ReleasedOn == null
                                        && p.ExtinguishedOn == null && !l.IsDeleted && l.DebtorPersonId != personId && Vivos.Contains(l.Status)
                                  select l.Id).Distinct().ToListAsync(ct);
        var ids = creditos.Select(c => c.Id).Concat(comoCodeudor).ToArray();
        var capital = ids.Length == 0
            ? new Dictionary<int, decimal>()
            : await db.LoanTransactions.AsNoTracking()
                .Where(t => ids.Contains(t.LoanId) && t.Concept == LoanConcept.Principal && !t.InControl && !t.IsDeleted)
                .GroupBy(t => t.LoanId).Select(g => new { g.Key, Capital = g.Sum(t => t.Amount) })
                .ToDictionaryAsync(x => x.Key, x => Math.Max(0m, x.Capital), ct);
        var reservas = await db.LoanNumberReservations.AsNoTracking()
            .Where(r => !r.IsDeleted && r.PersonId == personId && r.Status == LoanNumberReservationStatus.Reserved && r.ExpiresOn >= fecha
                        && (sinElPago == null || r.PaymentPublicId != sinElPago))
            .Select(r => new { r.Amount, r.CreditLineId, r.CreditLimitId }).ToListAsync(ct);
        var aprobadas = await db.CreditApplications.AsNoTracking()
            .Where(a => !a.IsDeleted && a.ApplicantPersonId == personId && a.Status == CreditApplicationStatus.Approved && a.Kind == ApplicationKind.Loan
                        && a.ApprovalValidUntil >= fecha)
            .Select(a => new { a.CreditLineId, Valor = a.ApprovedAmount ?? a.RequestedAmount }).ToListAsync(ct);

        // 2026-11-27 (feature 028, R8): el capital de cada crédito propio que suma en lo usado, para que la recogida lo libere.
        Dictionary<int, decimal> PorCredito(IEnumerable<int> ids) => ids.Distinct().ToDictionary(id => id, id => capital.GetValueOrDefault(id));

        DisponibleDeUnCupo Medir(CreditLimit cupo)
        {
            switch (cupo.Kind)
            {
                case CreditLimitKind.Consolidated:
                    return new(cupo, cupo.Amount, creditos.Sum(c => capital.GetValueOrDefault(c.Id)) + comoCodeudor.Sum(c => capital.GetValueOrDefault(c)),
                        reservas.Sum(r => r.Amount), aprobadas.Sum(a => a.Valor)) { CapitalPorCredito = PorCredito(creditos.Select(c => c.Id)) };
                case CreditLimitKind.ByLine:
                    var deLaLinea = creditos.Where(c => c.CreditLineId == cupo.CreditLineId).Select(c => c.Id).ToList();
                    return new(cupo, cupo.Amount, deLaLinea.Sum(id => capital.GetValueOrDefault(id)),
                        reservas.Where(r => r.CreditLineId == cupo.CreditLineId).Sum(r => r.Amount),
                        aprobadas.Where(a => a.CreditLineId == cupo.CreditLineId).Sum(a => a.Valor)) { CapitalPorCredito = PorCredito(deLaLinea) };
                default:
                    var delCupo = todas.Where(v => VersionesDeCupo.MismoCupo(v, cupo)).Select(v => v.Id).Where(i => i > 0).ToHashSet();
                    var queLoTomaron = creditos.Where(c => c.CreditLimitId is { } l && delCupo.Contains(l)).Select(c => c.Id).ToList();
                    return new(cupo, cupo.Amount, queLoTomaron.Sum(id => capital.GetValueOrDefault(id)),
                        reservas.Where(r => r.CreditLimitId is { } l && delCupo.Contains(l)).Sum(r => r.Amount), 0m) { CapitalPorCredito = PorCredito(queLoTomaron) };
            }
        }

        return new DisponibilidadDeCupos(
            vigentes.Where(v => v.Kind == CreditLimitKind.Consolidated).Select(Medir).FirstOrDefault(),
            vigentes.Where(v => v.Kind == CreditLimitKind.ByLine).Select(Medir).ToList(),
            vigentes.Where(v => v.Kind == CreditLimitKind.Revolving).Select(Medir).ToList());
    }

    /// <summary>¿La versión vigente de la línea admite el origen comercial? (para el rotativo sin línea, C54).</summary>
    public async Task<bool> AdmiteOrigenComercialAsync(int creditLineId, DateOnly fecha, CancellationToken ct) =>
        (await versiones.LeerAsync(creditLineId, fecha, ct: ct))?.Version.AllowsCommercialOrigin == true;
}
