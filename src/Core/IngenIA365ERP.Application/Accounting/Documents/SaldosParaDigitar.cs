using FluentValidation;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Documents;

// 2026-12-02 (pedido del dueño): al digitar un comprobante, el saldo contabilizado de la cuenta a la fecha del comprobante y, según lo que
// lleve la línea, el del tercero, el del documento cruce y el del centro de costo; los terceros con saldo en la cuenta y los últimos documentos
// cruce de un tercero, para elegir en una ventana. Todo es una suma sobre el libro por el punto único de lectura (MovimientosContables, FR-046):
// no hay saldos guardados. Los saldos van «por naturaleza» de la cuenta (positivo = el saldo normal; negativo = sobregirado). Es informativo:
// nada de esto bloquea la digitación.

/// <summary>Los saldos de la línea que se digita, a la fecha <paramref name="Date"/> inclusive.</summary>
public sealed record EntryBalancesQuery(Guid Account, DateOnly Date, Guid? Person = null, string? CrossType = null, string? CrossNumber = null,
    Guid? CostCenter = null) : IRequest<Result<SaldosDeLaLineaDto>>;

/// <summary>
/// Los saldos por naturaleza de <see cref="Nature"/> (Debit o Credit). Cada uno es nulo cuando la línea no trae esa dimensión.
/// </summary>
public sealed record SaldosDeLaLineaDto(string AccountCode, string AccountName, string Nature, DateOnly Date, decimal Account,
    decimal? ThirdParty, decimal? CrossDocument, decimal? CostCenter);

/// <summary>Los terceros con saldo en la cuenta a la fecha, del mayor saldo absoluto al menor; <paramref name="Search"/> busca por documento o nombre.</summary>
public sealed record EntryThirdPartiesQuery(Guid Account, DateOnly Date, string? Search = null, int Page = 1, int PageSize = 10)
    : IRequest<Result<PagedList<TerceroConSaldoDto>>>;

public sealed record TerceroConSaldoDto(Guid PersonPublicId, string TaxId, string Name, decimal Balance, DateOnly LastMovement);

/// <summary>Los últimos documentos cruce del tercero en la cuenta (por su último movimiento), con su saldo a la fecha.</summary>
public sealed record EntryCrossDocumentsQuery(Guid Account, Guid Person, DateOnly Date, bool OnlyOpen = false, int Take = 10)
    : IRequest<Result<IReadOnlyList<DocumentoCruceConSaldoDto>>>;

public sealed record DocumentoCruceConSaldoDto(string Type, string TypeName, string Number, decimal Balance, DateOnly FirstMovement, DateOnly LastMovement);

public sealed class EntryBalancesQueryValidator : AbstractValidator<EntryBalancesQuery>
{
    public EntryBalancesQueryValidator()
    {
        RuleFor(x => x.CrossType).MaximumLength(10);
        RuleFor(x => x.CrossNumber).MaximumLength(30);
    }
}

public sealed class EntryThirdPartiesQueryValidator : AbstractValidator<EntryThirdPartiesQuery>
{
    public EntryThirdPartiesQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(100);
    }
}

public sealed class EntryCrossDocumentsQueryValidator : AbstractValidator<EntryCrossDocumentsQuery>
{
    public EntryCrossDocumentsQueryValidator() => RuleFor(x => x.Take).InclusiveBetween(1, 100);
}

/// <summary>Lo común: el contexto del punto único de lectura con el saldo a una fecha y el signo de la naturaleza.</summary>
internal static class SaldosParaDigitar
{
    public static Task<Result<MovimientosContables.Contexto>> PrepararAsync(IApplicationDbContext db, IUserBranchScope scope, IDateTimeService clock,
        Guid cuenta, DateOnly fecha, Guid? persona, string? cruce, Guid? centro, CancellationToken ct) =>
        MovimientosContables.PrepararAsync(db, scope, clock, new FiltrosDeInforme
        {
            From = fecha, To = fecha, AccountPublicId = cuenta, Person = persona, CrossDocument = cruce, CostCenter = centro,
            // A una fecha cuenta todo lo anterior, también el cierre de los ejercicios pasados.
            IncludeClosing = true,
        }, ct, rangoMaximoEnAnios: 1);

    public static IQueryable<JournalEntry> HastaLaFecha(IApplicationDbContext db, MovimientosContables.Contexto c) =>
        MovimientosContables.HastaInclusive(MovimientosContables.Base(db, c), c.Hasta);

    /// <summary>+1 si la cuenta es débito (saldo = débitos − créditos), −1 si es crédito.</summary>
    public static decimal Signo(AccountNature naturaleza) => naturaleza == AccountNature.Credit ? -1m : 1m;

    public static async Task<decimal> SaldoAsync(IQueryable<JournalEntry> q, decimal signo, CancellationToken ct) =>
        signo * await q.SumAsync(e => (decimal?)(e.Debit - e.Credit), ct) ?? 0m;
}

public sealed class EntryBalancesQueryHandler(IApplicationDbContext db, IUserBranchScope scope, IDateTimeService clock)
    : IRequestHandler<EntryBalancesQuery, Result<SaldosDeLaLineaDto>>
{
    public async Task<Result<SaldosDeLaLineaDto>> Handle(EntryBalancesQuery request, CancellationToken ct)
    {
        var cruce = string.IsNullOrWhiteSpace(request.CrossType) ? null
            : string.IsNullOrWhiteSpace(request.CrossNumber) ? null : $"{request.CrossType.Trim()}|{request.CrossNumber.Trim()}";
        var contexto = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, null, null, null, ct);
        if (contexto.IsFailure) return Result.Failure<SaldosDeLaLineaDto>(contexto.Error);
        var c = contexto.Value;
        var cuenta = c.Cuenta!;
        var signo = SaldosParaDigitar.Signo(cuenta.Nature);
        var q = SaldosParaDigitar.HastaLaFecha(db, c);
        var saldoCuenta = await SaldosParaDigitar.SaldoAsync(q, signo, ct);

        decimal? saldoTercero = null, saldoCruce = null, saldoCentro = null;
        if (request.Person is not null)
        {
            var conTercero = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, request.Person, null, null, ct);
            if (conTercero.IsFailure) return Result.Failure<SaldosDeLaLineaDto>(conTercero.Error);
            saldoTercero = await SaldosParaDigitar.SaldoAsync(SaldosParaDigitar.HastaLaFecha(db, conTercero.Value), signo, ct);
            if (cruce is not null)
            {
                var conCruce = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, request.Person, cruce, null, ct);
                if (conCruce.IsFailure) return Result.Failure<SaldosDeLaLineaDto>(conCruce.Error);
                saldoCruce = await SaldosParaDigitar.SaldoAsync(SaldosParaDigitar.HastaLaFecha(db, conCruce.Value), signo, ct);
            }
        }
        if (request.CostCenter is not null)
        {
            var conCentro = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, null, null, request.CostCenter, ct);
            if (conCentro.IsFailure) return Result.Failure<SaldosDeLaLineaDto>(conCentro.Error);
            saldoCentro = await SaldosParaDigitar.SaldoAsync(SaldosParaDigitar.HastaLaFecha(db, conCentro.Value), signo, ct);
        }

        return Result.Success(new SaldosDeLaLineaDto(cuenta.Code, cuenta.Name, cuenta.Nature.ToString(), request.Date, saldoCuenta, saldoTercero, saldoCruce, saldoCentro));
    }
}

public sealed class EntryThirdPartiesQueryHandler(IApplicationDbContext db, IUserBranchScope scope, IDateTimeService clock)
    : IRequestHandler<EntryThirdPartiesQuery, Result<PagedList<TerceroConSaldoDto>>>
{
    public async Task<Result<PagedList<TerceroConSaldoDto>>> Handle(EntryThirdPartiesQuery request, CancellationToken ct)
    {
        var contexto = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, null, null, null, ct);
        if (contexto.IsFailure) return Result.Failure<PagedList<TerceroConSaldoDto>>(contexto.Error);
        var c = contexto.Value;
        var signo = SaldosParaDigitar.Signo(c.Cuenta!.Nature);
        var q = SaldosParaDigitar.HastaLaFecha(db, c).Where(e => e.PersonId != null);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = NormalizadorDeBusqueda.Normalizar(request.Search);
            if (termino.Length > 0) q = q.Where(e => e.Person!.SearchText.Contains(termino));
        }

        var agrupado = q.GroupBy(e => e.PersonId!.Value)
            .Select(g => new { PersonId = g.Key, Saldo = g.Sum(e => e.Debit - e.Credit), Ultimo = g.Max(e => e.Date) })
            .Where(g => g.Saldo != 0);
        var total = await agrupado.CountAsync(ct);
        var pagina = await agrupado
            .OrderByDescending(g => g.Saldo < 0 ? -g.Saldo : g.Saldo).ThenBy(g => g.PersonId)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .ToListAsync(ct);
        var ids = pagina.Select(p => p.PersonId).ToList();
        var personas = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.PublicId, p.TaxId, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName, p.BusinessName })
            .ToDictionaryAsync(p => p.Id, ct);
        var items = pagina.Where(p => personas.ContainsKey(p.PersonId)).Select(p =>
        {
            var x = personas[p.PersonId];
            return new TerceroConSaldoDto(x.PublicId, x.TaxId, PersonFactory.NombreVisible(x.FirstName, x.OtherNames, x.LastName, x.SecondLastName, x.BusinessName),
                signo * p.Saldo, p.Ultimo);
        }).ToList();
        return Result.Success(new PagedList<TerceroConSaldoDto>(items, total, request.Page, request.PageSize));
    }
}

public sealed class EntryCrossDocumentsQueryHandler(IApplicationDbContext db, IUserBranchScope scope, IDateTimeService clock)
    : IRequestHandler<EntryCrossDocumentsQuery, Result<IReadOnlyList<DocumentoCruceConSaldoDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentoCruceConSaldoDto>>> Handle(EntryCrossDocumentsQuery request, CancellationToken ct)
    {
        var contexto = await SaldosParaDigitar.PrepararAsync(db, scope, clock, request.Account, request.Date, request.Person, null, null, ct);
        if (contexto.IsFailure) return Result.Failure<IReadOnlyList<DocumentoCruceConSaldoDto>>(contexto.Error);
        var c = contexto.Value;
        var signo = SaldosParaDigitar.Signo(c.Cuenta!.Nature);
        var agrupado = SaldosParaDigitar.HastaLaFecha(db, c)
            .Where(e => e.CrossDocumentTypeId != null && e.CrossDocumentNumber != null)
            .GroupBy(e => new { Tipo = e.CrossDocumentTypeId!.Value, Numero = e.CrossDocumentNumber! })
            .Select(g => new { g.Key.Tipo, g.Key.Numero, Saldo = g.Sum(e => e.Debit - e.Credit), Primero = g.Min(e => e.Date), Ultimo = g.Max(e => e.Date) });
        if (request.OnlyOpen) agrupado = agrupado.Where(g => g.Saldo != 0);
        var filas = await agrupado.OrderByDescending(g => g.Ultimo).ThenByDescending(g => g.Numero).Take(request.Take).ToListAsync(ct);
        var tipos = filas.Select(f => f.Tipo).Distinct().ToList();
        var nombres = await db.CrossDocumentTypes.AsNoTracking().Where(t => tipos.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => new { t.Code, t.Name }, ct);
        IReadOnlyList<DocumentoCruceConSaldoDto> items = filas.Where(f => nombres.ContainsKey(f.Tipo))
            .Select(f => new DocumentoCruceConSaldoDto(nombres[f.Tipo].Code, nombres[f.Tipo].Name, f.Numero, signo * f.Saldo, f.Primero, f.Ultimo))
            .ToList();
        return Result.Success(items);
    }
}
