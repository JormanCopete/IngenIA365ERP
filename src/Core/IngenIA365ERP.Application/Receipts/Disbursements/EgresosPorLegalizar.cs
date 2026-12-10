using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Disbursements;

// 2026-12-10 (pedido del dueño, egresos de caja simples): el egreso de caja «por legalizar». La caja entrega con un concepto que va a una cuenta en tránsito (con
// tercero y documento cruce) y Contabilidad lo legaliza después con un comprobante que acredita esa cuenta con el mismo tercero y el mismo cruce y debita el gasto
// real, el IVA y las retenciones. Recaudo no lee la contabilidad: lo legalizado lo responde Contabilidad por su puerto (IContabilidadParaRecaudo).

/// <summary>Un egreso de caja por legalizar y lo que se legalizó de él. (nuevo)</summary>
public sealed record EgresoPorLegalizarDto(
    Guid PublicId,
    string Number,
    DateOnly Date,
    string ConceptCode,
    string ConceptName,
    Guid BeneficiaryPersonPublicId,
    string BeneficiaryName,
    string? BeneficiaryTaxId,
    string CrossDocument,
    decimal Amount,
    decimal Settled,
    decimal Pending,
    int DaysOpen,
    string? Reason,
    Guid? SupportAttachmentPublicId,
    string? AccountCode,
    string? AccountName,
    Guid? AccountPublicId,
    string? CrossDocumentTypeCode,
    string CashBoxName);

/// <summary>Lo común de los egresos por legalizar: cuáles son y cuánto les falta (lo usan la consulta y la alerta de antigüedad). (nuevo)</summary>
public static class EgresosPorLegalizar
{
    /// <summary>Los egresos que se miran: los más recientes, hasta este número.</summary>
    public const int Maximo = 500;

    /// <summary>
    /// Los egresos varios entregados de conceptos que «se legalizan en Contabilidad», con lo legalizado según Contabilidad. Con <paramref name="soloPendientes"/>,
    /// sólo los que les falta algo. <paramref name="oficinas"/> nula = todas.
    /// </summary>
    public static async Task<IReadOnlyList<EgresoPorLegalizarDto>> LeerAsync(IApplicationDbContext db, IContabilidadParaRecaudo? contabilidad,
        Func<int, bool>? oficinas, bool soloPendientes, DateOnly hoy, CancellationToken ct)
    {
        var filas = await (from e in db.CashDisbursements.AsNoTracking()
                           join c in db.MiscConcepts.AsNoTracking() on e.MiscConceptId equals c.Id
                           where e.Kind == CashDisbursementKind.MiscExpense && e.Status == CashDisbursementStatus.Delivered && c.SettledInAccounting
                           orderby e.OperationDate descending, e.Id descending
                           select new { Egreso = e, c.Code, c.Name }).Take(Maximo).ToListAsync(ct);
        filas = filas.Where(f => oficinas is null || oficinas(f.Egreso.BranchId)).ToList();
        if (filas.Count == 0) return [];
        var ids = filas.Select(f => f.Egreso.BeneficiaryPersonId).Distinct().ToList();
        var personas = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var cajas = filas.Select(f => f.Egreso.CashBoxId).Distinct().ToList();
        var nombresDeCaja = await db.CashBoxes.AsNoTracking().IgnoreQueryFilters().Where(b => cajas.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var consultas = filas.Select(f => new EgresoPorLegalizarConsulta(f.Egreso.PublicId, f.Code, personas[f.Egreso.BeneficiaryPersonId].PublicId,
            Cruce(f.Egreso), f.Egreso.OperationDate)).ToList();
        var legalizado = contabilidad is null
            ? consultas.ToDictionary(c => c.Key, c => new LegalizacionDeEgresoDto(c.Key, null, null, null, null, 0m))
            : (await contabilidad.LegalizacionDeEgresosAsync(consultas, ct)).ToDictionary(l => l.Key);
        var salida = new List<EgresoPorLegalizarDto>(filas.Count);
        foreach (var f in filas)
        {
            var e = f.Egreso;
            var l = legalizado.GetValueOrDefault(e.PublicId) ?? new LegalizacionDeEgresoDto(e.PublicId, null, null, null, null, 0m);
            var pendiente = Math.Max(0m, e.Amount - l.Settled);
            if (soloPendientes && pendiente <= 0m) continue;
            var persona = personas[e.BeneficiaryPersonId];
            salida.Add(new EgresoPorLegalizarDto(e.PublicId, e.Number, e.OperationDate, f.Code, f.Name, persona.PublicId, OperacionesDeCaja.Nombre(persona),
                persona.TaxId, Cruce(e), e.Amount, Math.Min(e.Amount, l.Settled), pendiente, hoy.DayNumber - e.OperationDate.DayNumber, e.Reason,
                e.SupportAttachmentPublicId, l.AccountCode, l.AccountName, l.AccountPublicId, l.CrossDocumentTypeCode,
                nombresDeCaja.GetValueOrDefault(e.CashBoxId) ?? string.Empty));
        }
        return salida;
    }

    /// <summary>El documento cruce con que el egreso vario quedó en la cuenta del concepto (el mismo que pone la emisión).</summary>
    public static string Cruce(CashDisbursement e) => e.ProductNumber ?? e.Number;
}

/// <summary>
/// <c>GET /api/receipts/cash-disbursements/to-settle?all=</c> (<c>Accounting.Vouchers.View</c> o <c>Receipts.Disbursements.View</c>): los egresos de caja por
/// legalizar en las oficinas del alcance, con lo que falta; con <c>all</c> también los ya legalizados. (nuevo)
/// </summary>
public sealed record ListCashDisbursementsToSettleQuery(bool IncludeSettled = false) : IRequest<Result<IReadOnlyList<EgresoPorLegalizarDto>>>;

public sealed class ListCashDisbursementsToSettleQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IDateTimeService reloj,
    IContabilidadParaRecaudo? contabilidad = null) : IRequestHandler<ListCashDisbursementsToSettleQuery, Result<IReadOnlyList<EgresoPorLegalizarDto>>>
{
    public async Task<Result<IReadOnlyList<EgresoPorLegalizarDto>>> Handle(ListCashDisbursementsToSettleQuery request, CancellationToken ct)
    {
        var deAlcance = await alcance.ObtenerAsync(ct);
        return Result.Success(await EgresosPorLegalizar.LeerAsync(db, contabilidad, deAlcance.IncluyeOficina, !request.IncludeSettled, reloj.HoyLocal, ct));
    }
}

/// <summary>2026-12-10: lo que la pantalla del egreso vario necesita saber de los parámetros: si la foto de la factura es obligatoria. (nuevo)</summary>
public sealed record OpcionesDelEgresoVarioDto(bool SupportRequired);

/// <summary><c>GET /api/receipts/cash-disbursements/misc-expense-options</c> (<c>Receipts.Disbursements.View</c> o <c>.Register</c>). (nuevo)</summary>
public sealed record GetMiscExpenseOptionsQuery : IRequest<Result<OpcionesDelEgresoVarioDto>>;

public sealed class GetMiscExpenseOptionsQueryHandler(ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<GetMiscExpenseOptionsQuery, Result<OpcionesDelEgresoVarioDto>>
{
    public async Task<Result<OpcionesDelEgresoVarioDto>> Handle(GetMiscExpenseOptionsQuery request, CancellationToken ct) =>
        Result.Success(new OpcionesDelEgresoVarioDto(
            await parametros.TextoAsync(Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.CajaSoporteDelEgreso, reloj.HoyLocal, ct)
            == Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.SoporteObligatorio));
}
