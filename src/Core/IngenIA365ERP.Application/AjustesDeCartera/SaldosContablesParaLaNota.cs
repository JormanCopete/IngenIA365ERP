using FluentValidation;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.VoucherTypes;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-09 (feature 035, entrega E; pedido del dueño: «que la cuenta contable de la nota muestre las reglas y los campos del comprobante: los terceros con saldo,
// los documentos cruce y los saldos, con los mismos componentes»): las mismas consultas de los saldos para digitar comprobantes, servidas con el permiso de
// registrar notas (Lending.Adjustments.Register) en /api/lending/adjustments/accounting/... Sólo para cuentas habilitadas para «Ajustes de cartera»: quien no
// digita comprobantes no lee con esto el saldo de cualquier cuenta. Cada una reenvía a la de Contabilidad, sin otra lectura del libro (FR-046). (nuevas)

/// <summary><c>GET /api/lending/adjustments/accounting/entry-balances</c>: los saldos de la línea contable que se digita, a la fecha valor.</summary>
public sealed record AdjustmentEntryBalancesQuery(Guid Account, DateOnly Date, Guid? Person = null, string? CrossType = null, string? CrossNumber = null,
    Guid? CostCenter = null) : IRequest<Result<SaldosDeLaLineaDto>>;

/// <summary><c>GET /api/lending/adjustments/accounting/entry-balances/third-parties</c>: los terceros con saldo en la cuenta.</summary>
public sealed record AdjustmentEntryThirdPartiesQuery(Guid Account, DateOnly Date, string? Search = null, int Page = 1, int PageSize = 10)
    : IRequest<Result<PagedList<TerceroConSaldoDto>>>;

/// <summary><c>GET /api/lending/adjustments/accounting/entry-balances/cross-documents</c>: los documentos cruce del tercero en la cuenta.</summary>
public sealed record AdjustmentEntryCrossDocumentsQuery(Guid Account, Guid Person, DateOnly Date, bool OnlyOpen = false, int Take = 10)
    : IRequest<Result<IReadOnlyList<DocumentoCruceConSaldoDto>>>;

/// <summary><c>GET /api/lending/adjustments/accounting/cross-types</c>: los tipos de documento cruce activos, para elegir el de la línea.</summary>
public sealed record ListAdjustmentCrossTypesQuery : IRequest<Result<IReadOnlyList<TipoCruceDto>>>;

public sealed class AdjustmentEntryBalancesQueryValidator : AbstractValidator<AdjustmentEntryBalancesQuery>
{
    public AdjustmentEntryBalancesQueryValidator()
    {
        RuleFor(x => x.Account).NotEmpty();
        RuleFor(x => x.CrossType).MaximumLength(10);
        RuleFor(x => x.CrossNumber).MaximumLength(40);
    }
}

public sealed class AdjustmentEntryThirdPartiesQueryValidator : AbstractValidator<AdjustmentEntryThirdPartiesQuery>
{
    public AdjustmentEntryThirdPartiesQueryValidator()
    {
        RuleFor(x => x.Account).NotEmpty();
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(100);
    }
}

public sealed class AdjustmentEntryCrossDocumentsQueryValidator : AbstractValidator<AdjustmentEntryCrossDocumentsQuery>
{
    public AdjustmentEntryCrossDocumentsQueryValidator()
    {
        RuleFor(x => x.Account).NotEmpty();
        RuleFor(x => x.Person).NotEmpty();
        RuleFor(x => x.Take).InclusiveBetween(1, 100);
    }
}

public sealed class ListAdjustmentCrossTypesQueryValidator : AbstractValidator<ListAdjustmentCrossTypesQuery>;

/// <summary>Lo común: la cuenta tiene que estar habilitada para «Ajustes de cartera»; si no, la consulta no se reenvía.</summary>
internal static class CuentaContableDeLaNota
{
    public const string CodigoNoHabilitada = "Lending.Adjustment.AccountNotEnabled";

    public static async Task<Error?> NoHabilitadaAsync(IApplicationDbContext db, ILectorDeParametros lector, Guid cuenta, DateOnly fecha, CancellationToken ct)
    {
        // 2026-12-20: con «Ajustes.CualquierCuentaDelPlan» la nota usa cualquier auxiliar del plan, y sus saldos se leen igual.
        var cualquierCuenta = await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, fecha, ct);
        var habilitada = await db.ChartOfAccounts.AsNoTracking()
            .AnyAsync(c => c.PublicId == cuenta && !c.IsDeleted
                && (cualquierCuenta ? c.IsMovement : (c.EnabledModules & AccountingModules.Adjustments) == AccountingModules.Adjustments), ct);
        return habilitada ? null : new Error(CodigoNoHabilitada, "La cuenta no existe o no está habilitada para «Ajustes de cartera» en el plan de cuentas.");
    }
}

public sealed class AdjustmentEntryBalancesQueryHandler(IApplicationDbContext db, ILectorDeParametros lector, ISender mediador)
    : IRequestHandler<AdjustmentEntryBalancesQuery, Result<SaldosDeLaLineaDto>>
{
    public async Task<Result<SaldosDeLaLineaDto>> Handle(AdjustmentEntryBalancesQuery request, CancellationToken ct) =>
        await CuentaContableDeLaNota.NoHabilitadaAsync(db, lector, request.Account, request.Date, ct) is { } error
            ? Result.Failure<SaldosDeLaLineaDto>(error)
            : await mediador.Send(new EntryBalancesQuery(request.Account, request.Date, request.Person, request.CrossType, request.CrossNumber, request.CostCenter), ct);
}

public sealed class AdjustmentEntryThirdPartiesQueryHandler(IApplicationDbContext db, ILectorDeParametros lector, ISender mediador)
    : IRequestHandler<AdjustmentEntryThirdPartiesQuery, Result<PagedList<TerceroConSaldoDto>>>
{
    public async Task<Result<PagedList<TerceroConSaldoDto>>> Handle(AdjustmentEntryThirdPartiesQuery request, CancellationToken ct) =>
        await CuentaContableDeLaNota.NoHabilitadaAsync(db, lector, request.Account, request.Date, ct) is { } error
            ? Result.Failure<PagedList<TerceroConSaldoDto>>(error)
            : await mediador.Send(new EntryThirdPartiesQuery(request.Account, request.Date, request.Search, request.Page, request.PageSize), ct);
}

public sealed class AdjustmentEntryCrossDocumentsQueryHandler(IApplicationDbContext db, ILectorDeParametros lector, ISender mediador)
    : IRequestHandler<AdjustmentEntryCrossDocumentsQuery, Result<IReadOnlyList<DocumentoCruceConSaldoDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentoCruceConSaldoDto>>> Handle(AdjustmentEntryCrossDocumentsQuery request, CancellationToken ct) =>
        await CuentaContableDeLaNota.NoHabilitadaAsync(db, lector, request.Account, request.Date, ct) is { } error
            ? Result.Failure<IReadOnlyList<DocumentoCruceConSaldoDto>>(error)
            : await mediador.Send(new EntryCrossDocumentsQuery(request.Account, request.Person, request.Date, request.OnlyOpen, request.Take), ct);
}

public sealed class ListAdjustmentCrossTypesQueryHandler(ISender mediador) : IRequestHandler<ListAdjustmentCrossTypesQuery, Result<IReadOnlyList<TipoCruceDto>>>
{
    public Task<Result<IReadOnlyList<TipoCruceDto>>> Handle(ListAdjustmentCrossTypesQuery request, CancellationToken ct) =>
        mediador.Send(new ListCrossDocumentTypesQuery(IncludeInactive: false), ct);
}
