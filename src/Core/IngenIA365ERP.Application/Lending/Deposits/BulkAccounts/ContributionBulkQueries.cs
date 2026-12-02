using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Application.Lending.Deposits.Lines;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

// 2026-12-01 (pedido del dueño): las consultas de las corridas masivas de aportes. (nuevas)

/// <summary>Las líneas de aportes activas del alcance con la cuota que proponen hoy, los canales y los dos parámetros que cambian la pantalla.</summary>
public sealed record GetContributionBulkOptionsQuery : IRequest<Result<ContributionBulkOptionsDto>>;

public sealed class GetContributionBulkOptionsQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeCartera alcanceDeLaPeticion,
    ReglasDeParametrosDeCartera parametros,
    IDateTimeService reloj,
    IValoresNacionales? valores = null) : IRequestHandler<GetContributionBulkOptionsQuery, Result<ContributionBulkOptionsDto>>
{
    public async Task<Result<ContributionBulkOptionsDto>> Handle(GetContributionBulkOptionsQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var lineas = (await db.CreditLines.AsNoTracking().Where(l => !l.IsDeleted && l.Nature == LineNature.Contribution && l.Status == CreditLineStatus.Active)
            .OrderBy(l => l.Code).ToListAsync(ct)).Where(l => alcance.IncluyeLinea(l.Id)).ToList();
        var opciones = new List<ContributionBulkLineOptionDto>();
        foreach (var l in lineas)
        {
            var version = await LectorDeLineasDeCaptacion.VigenteDeAportesAsync(db, l.Id, hoy, null, ct);
            if (version is null) continue;
            var cuota = (await CondicionesDeCuotaDeAportes.DeLaLineaAsync(db, valores, l.Id, hoy, ct))?.Valor;
            opciones.Add(new ContributionBulkLineOptionDto(l.PublicId, l.Code, l.Name, cuota, version.InstallmentPeriodicity, version.InstallmentDueDay,
                version.InstallmentRoundingUnit));
        }
        return Result.Success(new ContributionBulkOptionsDto(opciones, CuotaPropiaDeAportes.Canales,
            await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct), await CuentasDeAportesPorAsociado.VariasAsync(parametros, hoy, ct), hoy));
    }
}

/// <summary>Las corridas de una clase, de la más reciente a la más vieja, por línea y estado.</summary>
public sealed record ListContributionBulkRunsQuery(
    ContributionBulkRunKind Kind,
    Guid? CreditLinePublicId = null,
    ContributionBulkRunStatus? Status = null,
    int Page = 1,
    int PageSize = 50) : IRequest<Result<IReadOnlyList<ContributionBulkRunListItemDto>>>;

public sealed class ListContributionBulkRunsQueryHandler(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<ListContributionBulkRunsQuery, Result<IReadOnlyList<ContributionBulkRunListItemDto>>>
{
    public async Task<Result<IReadOnlyList<ContributionBulkRunListItemDto>>> Handle(ListContributionBulkRunsQuery request, CancellationToken ct)
    {
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var consulta = from r in db.ContributionBulkRuns.AsNoTracking()
                       join l in db.CreditLines.AsNoTracking() on r.CreditLineId equals l.Id
                       where !r.IsDeleted && r.Kind == request.Kind
                       select new { r, l };
        if (!alcance.TodasLasLineas)
        {
            var lineas = alcance.Lineas.ToList();
            consulta = consulta.Where(x => lineas.Contains(x.l.Id));
        }
        if (request.CreditLinePublicId is { } linea) consulta = consulta.Where(x => x.l.PublicId == linea);
        if (request.Status is { } estado) consulta = consulta.Where(x => x.r.Status == estado);
        var tam = Math.Clamp(request.PageSize, 1, 200);
        var pagina = Math.Max(1, request.Page);
        var filas = await consulta.OrderByDescending(x => x.r.Id).Skip((pagina - 1) * tam).Take(tam)
            .Select(x => new ContributionBulkRunListItemDto(x.r.PublicId, x.r.Number, x.r.Kind, x.r.Status, x.l.Code, x.l.Name, x.r.Action, x.r.EffectiveFrom,
                x.r.IncludedCount, x.r.SkippedCount, x.r.AppliedCount, x.r.FailedCount, x.r.CreatedAt, x.r.ConfirmedAt))
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<ContributionBulkRunListItemDto>>(filas);
    }
}

/// <summary>El detalle de una corrida de una clase.</summary>
public sealed record GetContributionBulkRunQuery(ContributionBulkRunKind Kind, Guid RunPublicId) : IRequest<Result<ContributionBulkRunDto>>;

public sealed class GetContributionBulkRunQueryHandler(CorridasMasivasDeAportes corridas, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<GetContributionBulkRunQuery, Result<ContributionBulkRunDto>>
{
    public async Task<Result<ContributionBulkRunDto>> Handle(GetContributionBulkRunQuery request, CancellationToken ct)
    {
        var run = await corridas.LeerAsync(request.RunPublicId, request.Kind, seguir: false, ct);
        if (run is null || !(await alcanceDeLaPeticion.ObtenerAsync(ct)).IncluyeLinea(run.CreditLineId))
            return Result.Failure<ContributionBulkRunDto>(ErroresDeCorridasDeAportes.Inexistente());
        return Result.Success(await corridas.DtoAsync(run, null, ct));
    }
}

/// <summary>Las cuentas (o los asociados) de una corrida, por página y estado. Trae personas: aplica el alcance de oficinas y líneas de quien consulta.</summary>
public sealed record ListContributionBulkLinesQuery(
    ContributionBulkRunKind Kind,
    Guid RunPublicId,
    ContributionBulkLineStatus? Status = null,
    int Page = 1,
    int PageSize = 100) : IRequest<Result<ContributionBulkLinePageDto>>;

public sealed class ListContributionBulkLinesQueryHandler(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<ListContributionBulkLinesQuery, Result<ContributionBulkLinePageDto>>
{
    public async Task<Result<ContributionBulkLinePageDto>> Handle(ListContributionBulkLinesQuery request, CancellationToken ct)
    {
        var leidas = await LineasDeCorridaDeAportes.LeerAsync(db, alcanceDeLaPeticion, request.Kind, request.RunPublicId, request.Status, request.Page,
            Math.Clamp(request.PageSize, 1, 500), ct);
        return leidas is null ? Result.Failure<ContributionBulkLinePageDto>(ErroresDeCorridasDeAportes.Inexistente()) : Result.Success(leidas);
    }
}

/// <summary>Las cuentas de una corrida como tabla (Excel, PDF), con los mismos datos que la grilla.</summary>
public sealed record ExportContributionBulkLinesQuery(ContributionBulkRunKind Kind, Guid RunPublicId) : IRequest<Result<TablaExportable>>;

public sealed class ExportContributionBulkLinesQueryHandler(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<ExportContributionBulkLinesQuery, Result<TablaExportable>>
{
    public async Task<Result<TablaExportable>> Handle(ExportContributionBulkLinesQuery request, CancellationToken ct)
    {
        var run = await db.ContributionBulkRuns.AsNoTracking().Where(r => r.PublicId == request.RunPublicId && r.Kind == request.Kind && !r.IsDeleted)
            .Select(r => new { r.Number, r.Kind, r.Status }).FirstOrDefaultAsync(ct);
        var leidas = run is null ? null : await LineasDeCorridaDeAportes.LeerAsync(db, alcanceDeLaPeticion, request.Kind, request.RunPublicId, null, 1, int.MaxValue, ct);
        if (run is null || leidas is null) return Result.Failure<TablaExportable>(ErroresDeCorridasDeAportes.Inexistente());
        var apertura = run.Kind == ContributionBulkRunKind.AccountOpening;
        var columnas = new List<ColumnaExportable>
        {
            new("Fila", TipoDeColumna.Entero), new("Documento"), new("Asociado"), new("Cuenta"), new("Oficina"),
        };
        if (!apertura)
            columnas.AddRange([new("Cuota antes", TipoDeColumna.Moneda), new("Canal antes")]);
        columnas.AddRange([new("Cuota después", TipoDeColumna.Moneda), new("Canal después")]);
        if (apertura) columnas.AddRange([new("Número pedido"), new("Primer descuento", TipoDeColumna.Fecha)]);
        columnas.AddRange([new("Estado"), new("Motivo"), new("Detalle")]);
        var filas = leidas.Items.Select(l =>
        {
            var valores = new List<object?> { l.SourceRow, l.PersonDocument, l.PersonName, l.AccountNumber, l.BranchName };
            if (!apertura) valores.AddRange([l.EffectiveBefore, Canal(l.BeforeChannel)]);
            valores.AddRange([l.EffectiveAfter, Canal(l.AfterChannel)]);
            if (apertura) valores.AddRange([l.RequestedNumber, l.FirstDueDate]);
            valores.AddRange([l.Status.ToString(), l.Reason, l.ReasonDetail]);
            return new FilaExportable(valores);
        }).ToList();
        return Result.Success(new TablaExportable(apertura ? "Apertura masiva de aportes" : "Actualización masiva de cuotas de aportes",
            $"Corrida {run.Number} · {run.Status}", columnas, filas, null, []));
    }

    private static string? Canal(RepaymentChannel? c) => c switch
    {
        RepaymentChannel.Cashier => "Caja",
        RepaymentChannel.OwnPayroll => "Nómina",
        RepaymentChannel.PaymasterDeduction => "Pagaduría",
        RepaymentChannel.DirectDebit => "Débito automático",
        _ => null,
    };
}

/// <summary>
/// Cuántas cuentas vivas de una línea de aportes siguen la cuota de la línea y cuántas tienen una propia, por valor: lo que avisa la pantalla de la línea
/// al registrar una versión con otra cuota (las de cuota propia no la siguen). Sin titulares.
/// </summary>
public sealed record GetOwnInstallmentSummaryQuery(Guid LinePublicId) : IRequest<Result<OwnInstallmentSummaryDto>>;

public sealed class GetOwnInstallmentSummaryQueryHandler(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<GetOwnInstallmentSummaryQuery, Result<OwnInstallmentSummaryDto>>
{
    public async Task<Result<OwnInstallmentSummaryDto>> Handle(GetOwnInstallmentSummaryQuery request, CancellationToken ct)
    {
        var linea = await db.CreditLines.AsNoTracking().Where(l => l.PublicId == request.LinePublicId && l.Nature == LineNature.Contribution && !l.IsDeleted)
            .Select(l => (int?)l.Id).FirstOrDefaultAsync(ct);
        if (linea is not { } id || !(await alcanceDeLaPeticion.ObtenerAsync(ct)).IncluyeLinea(id))
            return Result.Failure<OwnInstallmentSummaryDto>(ErroresDeCorridasDeAportes.LineaInexistente());
        var cuotas = await db.MemberAccounts.AsNoTracking()
            .Where(a => a.CreditLineId == id && !a.IsDeleted && (a.Status == MemberAccountStatus.Active || a.Status == MemberAccountStatus.Inactive))
            .GroupBy(a => a.ContributionInstallmentAmount).Select(g => new { Cuota = g.Key, Cuentas = g.Count() }).ToListAsync(ct);
        return Result.Success(new OwnInstallmentSummaryDto(cuotas.Where(c => c.Cuota is null).Sum(c => c.Cuentas),
            cuotas.Where(c => c.Cuota is not null).Sum(c => c.Cuentas),
            cuotas.Where(c => c.Cuota is not null).OrderByDescending(c => c.Cuentas).ThenBy(c => c.Cuota)
                .Select(c => new OwnInstallmentAmountDto(c.Cuota!.Value, c.Cuentas)).ToList()));
    }
}

/// <summary>Lee las líneas de una corrida con su persona, cuenta y oficina, dentro del alcance de quien consulta.</summary>
internal static class LineasDeCorridaDeAportes
{
    public static async Task<ContributionBulkLinePageDto?> LeerAsync(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion,
        ContributionBulkRunKind clase, Guid runPublicId, ContributionBulkLineStatus? estado, int pagina, int tamano, CancellationToken ct)
    {
        var run = await db.ContributionBulkRuns.AsNoTracking().Where(r => r.PublicId == runPublicId && r.Kind == clase && !r.IsDeleted)
            .Select(r => new { r.Id, r.CreditLineId }).FirstOrDefaultAsync(ct);
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        if (run is null || !alcance.IncluyeLinea(run.CreditLineId)) return null;
        var lineas = db.ContributionBulkRunLines.AsNoTracking().Where(l => l.RunId == run.Id && !l.IsDeleted);
        if (!alcance.TodasLasOficinas)
        {
            var oficinas = alcance.Oficinas.ToList();
            lineas = lineas.Where(l => l.BranchId == null || oficinas.Contains(l.BranchId.Value));
        }
        if (estado is { } e) lineas = lineas.Where(l => l.Status == e);
        var consulta = from l in lineas
                       join p in db.People.AsNoTracking() on l.PersonId equals p.Id
                       join b in db.Branches.AsNoTracking() on l.BranchId equals b.Id into bs
                       from b in bs.DefaultIfEmpty()
                       join c in db.MemberAccounts.AsNoTracking() on l.MemberAccountId equals c.Id into cs
                       from c in cs.DefaultIfEmpty()
                       select new { l, p, Oficina = b == null ? null : b.Name, Cuenta = c == null ? (Guid?)null : c.PublicId };
        var total = await consulta.CountAsync(ct);
        pagina = Math.Max(1, pagina);
        var saltar = tamano == int.MaxValue ? 0 : (pagina - 1) * tamano;
        var filas = await consulta.OrderBy(x => x.l.SourceRow).ThenBy(x => x.p.LastName).ThenBy(x => x.p.FirstName).ThenBy(x => x.l.Id).Skip(saltar).Take(tamano)
            .Select(x => new ContributionBulkLineDto(x.l.PublicId, x.l.Status, x.l.SourceRow, x.p.PublicId, x.p.TaxId,
                x.p.BusinessName ?? (x.p.FirstName + " " + x.p.LastName), x.Cuenta, x.l.AccountNumber, x.Oficina, x.l.BeforeAmount, x.l.BeforeChannel,
                x.l.EffectiveBefore, x.l.AfterAmount, x.l.AfterChannel, x.l.EffectiveAfter, x.l.RequestedNumber, x.l.FirstDueDate, x.l.Reason, x.l.ReasonDetail,
                x.l.AppliedAt))
            .ToListAsync(ct);
        return new ContributionBulkLinePageDto(filas, total, pagina, tamano == int.MaxValue ? total : tamano);
    }
}
