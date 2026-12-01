using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Lending.Loans;
using IngenIA365ERP.Domain.Entities.Lending.Operations;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Loans.MigratedVoid;

/// <summary>Los códigos de la anulación de créditos de la carga (2026-12-01, pedido del dueño). (nuevo)</summary>
public static class ErroresDeAnulacionDeLaCarga
{
    public const string CodigoNoEsDeLaCarga = "Lending.Loan.MigratedVoid.NotMigrated";
    public const string CodigoNoActivo = "Lending.Loan.MigratedVoid.NotActive";
    public const string CodigoConMovimientos = "Lending.Loan.MigratedVoid.HasMovements";
    public const string CodigoSinSaldoInicial = "Lending.Loan.MigratedVoid.NoOpeningBalance";

    public static Error NoEsDeLaCarga(string numero) => new(CodigoNoEsDeLaCarga,
        $"El crédito {numero} no nació de la carga inicial: un crédito desembolsado se corrige con novedad, condonación o reverso del desembolso.");

    public static Error NoActivo(string numero) => new(CodigoNoActivo, $"El crédito {numero} no está vigente: sólo se anula un crédito de la carga vigente.");

    public static Error ConMovimientos(string numero) => new(CodigoConMovimientos,
        $"El crédito {numero} ya tiene movimientos después de la carga (pagos, causación u otras operaciones): no se anula. Corríjalo con novedad o condonación.");

    public static Error SinSaldoInicial(string numero) => new(CodigoSinSaldoInicial, $"El crédito {numero} no tiene saldo inicial que anular.");
}

/// <summary>Un crédito de la carga que se puede anular: vigente y sin nada más que su saldo inicial. (nuevo)</summary>
public sealed record MigratedVoidCandidateDto(
    Guid LoanPublicId,
    string Number,
    Guid DebtorPublicId,
    string DebtorName,
    string DebtorDocument,
    string CreditLineCode,
    string CreditLineName,
    DateOnly OpenedOn,
    decimal Principal,
    decimal OpeningBalance);

/// <summary>Lo que quedó de una anulación de créditos de la carga. (nuevo)</summary>
public sealed record MigratedVoidResultDto(int Voided, decimal OpeningBalance, IReadOnlyList<string> Numbers);

/// <summary>
/// Los créditos de la carga inicial que se pueden anular (2026-12-01, pedido del dueño; <c>GET /api/lending/loans/migrated-void/candidates</c>,
/// <c>Lending.Loans.VoidMigrated</c>): de la carga, vigentes, del alcance de quien mira y sin ninguna operación ni fila del libro distinta de su saldo
/// inicial. Por línea y por deudor o número. (nuevo)
/// </summary>
public sealed record ListMigratedVoidCandidatesQuery(Guid? CreditLinePublicId, string? Search) : IRequest<Result<IReadOnlyList<MigratedVoidCandidateDto>>>;

public sealed class ListMigratedVoidCandidatesQueryHandler(IApplicationDbContext db, IAlcanceDeCartera alcanceDeLaPeticion)
    : IRequestHandler<ListMigratedVoidCandidatesQuery, Result<IReadOnlyList<MigratedVoidCandidateDto>>>
{
    public async Task<Result<IReadOnlyList<MigratedVoidCandidateDto>>> Handle(ListMigratedVoidCandidatesQuery request, CancellationToken ct)
    {
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var consulta = AnulacionDeCreditosDeLaCarga.Anulables(db)
            .PorOficinaYLinea(alcance, l => l.BranchId, l => l.CreditLineId);
        if (request.CreditLinePublicId is { } linea)
            consulta = consulta.Where(l => db.CreditLines.Any(c => c.Id == l.CreditLineId && c.PublicId == linea));
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var texto = request.Search.Trim();
            var numero = texto.ToUpperInvariant();
            var escape = NormalizadorDeBusqueda.CaracterDeEscape.ToString();
            var porNombre = db.People.AsNoTracking().IgnoreQueryFilters();
            foreach (var patron in NormalizadorDeBusqueda.PatronesContiene(texto))
                porNombre = porNombre.Where(p => EF.Functions.Like(p.SearchText, patron, escape));
            var hayTerminos = NormalizadorDeBusqueda.Terminos(texto).Count > 0;
            var porNombreIds = porNombre.Select(p => p.Id);
            var porDocumento = ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking().IgnoreQueryFilters(), null, texto).Select(p => p.Id);
            consulta = consulta.Where(l => l.Number.Contains(numero) || porDocumento.Contains(l.DebtorPersonId)
                || (hayTerminos && porNombreIds.Contains(l.DebtorPersonId)));
        }

        var creditos = await consulta.OrderBy(l => l.Number).ToListAsync(ct);
        var ids = creditos.Select(c => c.Id).ToList();
        var saldos = await db.LoanTransactions.AsNoTracking()
            .Where(t => ids.Contains(t.LoanId) && t.Kind == LoanTransactionKind.OpeningBalance && t.ReversesTransactionId == null)
            .GroupBy(t => t.LoanId)
            .Select(g => new
            {
                g.Key,
                Capital = g.Where(t => t.Concept == LoanConcept.Principal).Sum(t => t.Amount),
                Total = g.Sum(t => t.Amount),
            })
            .ToDictionaryAsync(x => x.Key, ct);
        var personaIds = creditos.Select(c => c.DebtorPersonId).Distinct().ToList();
        var documentos = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personaIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.TaxId, ct);
        var (personas, lineas, _) = await ListLoansQueryHandler.ReferenciasAsync(db, creditos, ct);

        return Result.Success<IReadOnlyList<MigratedVoidCandidateDto>>(creditos.Select(c =>
        {
            var s = saldos.GetValueOrDefault(c.Id);
            return new MigratedVoidCandidateDto(c.PublicId, c.Number, personas[c.DebtorPersonId].PublicId, personas[c.DebtorPersonId].Name,
                documentos.GetValueOrDefault(c.DebtorPersonId) ?? string.Empty, lineas[c.CreditLineId].Code, lineas[c.CreditLineId].Name, c.OpenedOn,
                s?.Capital ?? 0m, s?.Total ?? 0m);
        }).ToList());
    }
}

/// <summary>
/// <b>Anula créditos de la carga inicial que no tienen movimientos</b> (2026-12-01, pedido del dueño al salir en vivo COOFLOPAL;
/// <c>POST /api/lending/loans/migrated-void</c>, <c>Lending.Loans.VoidMigrated</c>, con clave y motivo). Es la corrección de un saldo inicial cargado por
/// error: el crédito queda como si no se hubiera cargado, con traza. Por cada crédito, en una sola transacción para todos:
/// <list type="number">
/// <item>que sea de la carga (<c>Origin = Migration</c>), vigente y del alcance de quien anula, y que su libro no tenga nada más que su saldo inicial —ni
/// pagos, ni causación, ni ajuste del corte, ni otra operación—; si uno no cumple, no se anula ninguno y el error dice cuál;</item>
/// <item>por <see cref="RegistroDeCartera"/>: la operación de reverso (número <c>DRV-</c>) que reversa el <c>OpeningBalance</c>, el espejo de cada fila
/// del saldo inicial y el crédito <c>Active → Voided</c> con el motivo. La reconstrucción no ve la pareja reversada: el crédito queda en cero;</item>
/// <item>la auditoría de la operación.</item>
/// </list>
/// <b>Sin hecho contable</b>: la carga no lo tuvo (el saldo entró a Contabilidad por la apertura), así que la anulación tampoco; si la apertura contable
/// trae ese saldo, la contadora lo ajusta con un comprobante manual. Lo que ya tiene movimientos se corrige con novedad o condonación. (nuevo)
/// </summary>
public sealed record VoidMigratedLoansCommand(IReadOnlyList<Guid> LoanPublicIds, string Reason)
    : IRequest<Result<MigratedVoidResultDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class VoidMigratedLoansCommandValidator : AbstractValidator<VoidMigratedLoansCommand>
{
    public VoidMigratedLoansCommandValidator()
    {
        RuleFor(x => x.LoanPublicIds).NotEmpty().WithMessage("Elija los créditos que se anulan.")
            .Must(l => l.Count <= 2000).WithMessage("Se anulan a lo sumo 2.000 créditos a la vez.");
        RuleForEach(x => x.LoanPublicIds).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga por qué se anula la carga de estos créditos.").MaximumLength(500);
    }
}

public sealed class VoidMigratedLoansCommandHandler(
    IApplicationDbContext db,
    RegistroDeCartera registro,
    NumeradorDeCartera numerador,
    FechaContable fechaContable,
    ICerrojoDeCartera cerrojo,
    IAlcanceDeCartera alcanceDeLaPeticion,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<VoidMigratedLoansCommand, Result<MigratedVoidResultDto>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<MigratedVoidResultDto>> Handle(VoidMigratedLoansCommand request, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is null) return Falla(ErroresDeGobierno.SinUsuario());
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var publicos = request.LoanPublicIds.Distinct().ToList();
        var leidos = await db.Loans.AsNoTracking().Where(l => publicos.Contains(l.PublicId) && !l.IsDeleted)
            .PorOficinaYLinea(alcance, l => l.BranchId, l => l.CreditLineId)
            .Select(l => new { l.Id, l.PublicId, l.DebtorPersonId }).ToListAsync(ct);
        if (leidos.Count != publicos.Count) return Falla(ErroresDeDesembolso.CreditoInexistente());

        var motivo = request.Reason.Trim();
        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            await cerrojo.TomarSetupAsync(exclusivo: false, ct);
            await cerrojo.BloquearDeudoresAsync(leidos.Select(l => l.DebtorPersonId).Distinct().ToList(), ModoDeEspera.Esperar, ct);
            await cerrojo.BloquearCreditosAsync(leidos.Select(l => l.Id).ToList(), ModoDeEspera.Esperar, ct);

            var hoy = reloj.HoyLocal;
            var fecha = await fechaContable.CalcularAsync(hoy, ct);
            if (fecha.IsFailure) return Falla(fecha.Error);

            var ids = leidos.Select(l => l.Id).ToList();
            var creditos = await db.Loans.Where(l => ids.Contains(l.Id)).OrderBy(l => l.Number).ToListAsync(ct);
            var operaciones = await db.LoanOperations.Where(o => ids.Contains(o.LoanId)).ToListAsync(ct);
            var filas = await db.LoanTransactions.AsNoTracking().Where(t => ids.Contains(t.LoanId)).ToListAsync(ct);
            var controles = await db.LoanControls.Where(c => ids.Contains(c.LoanId)).ToDictionaryAsync(c => c.LoanId, ct);

            var total = 0m;
            var numeros = new List<string>();
            var auditar = new List<(LoanOperation Reverso, Loan Credito, decimal Saldo)>();
            foreach (var credito in creditos)
            {
                if (credito.Origin != LoanOrigin.Migration) return Falla(ErroresDeAnulacionDeLaCarga.NoEsDeLaCarga(credito.Number));
                if (credito.Status != LoanStatus.Active) return Falla(ErroresDeAnulacionDeLaCarga.NoActivo(credito.Number));
                var suyas = operaciones.Where(o => o.LoanId == credito.Id).ToList();
                if (suyas.Count != 1 || suyas[0].Kind != LoanOperationKind.OpeningBalance || suyas[0].ReversedByOperationId is not null)
                    return Falla(suyas.Any(o => o.Kind == LoanOperationKind.OpeningBalance)
                        ? ErroresDeAnulacionDeLaCarga.ConMovimientos(credito.Number)
                        : ErroresDeAnulacionDeLaCarga.SinSaldoInicial(credito.Number));
                var apertura = suyas[0];
                var libro = filas.Where(t => t.LoanId == credito.Id).ToList();
                if (libro.Count == 0) return Falla(ErroresDeAnulacionDeLaCarga.SinSaldoInicial(credito.Number));
                if (libro.Any(t => t.OperationId != apertura.Id || t.ReversesTransactionId is not null))
                    return Falla(ErroresDeAnulacionDeLaCarga.ConMovimientos(credito.Number));

                var saldo = libro.Sum(t => t.Amount);
                var numero = await numerador.NumeroDeOperacionAsync(LoanOperationKind.DisbursementReversal, TramoDeDesembolso.PrefijoDeReverso, ct);
                var payload = JsonSerializer.Serialize(new { reverses = apertura.PublicId, migratedVoid = true, reason = motivo }, Json);
                var reverso = registro.RegistrarOperacion(controles[credito.Id], reloj.UtcNow, sello => new LoanOperation
                {
                    LoanId = credito.Id,
                    Kind = LoanOperationKind.DisbursementReversal,
                    Number = numero,
                    Sequence = sello.Sequence,
                    ValueDate = hoy < apertura.ValueDate ? apertura.ValueDate : hoy,
                    AccountingDate = fecha.Value,
                    RegisteredAt = sello.RegisteredAt,
                    Amount = apertura.Amount,
                    ActorKind = actor.Kind,
                    ActorUserId = actor.UserId,
                    OriginUserCentralId = actor.CentralUserId,
                    ReversesOperationId = apertura.Id,
                    Reason = Recortar($"Anulación de la carga inicial: {motivo}"),
                    Payload = payload,
                    InputsSha256 = TramoDeDesembolso.Sha256(payload),
                    RulesVersion = apertura.RulesVersion,
                    PrevalidationOutcome = PrevalidationOutcome.NotApplicable.ToString(),
                });
                var espejos = registro.Reversar(libro, reverso, fecha.Value);
                if (espejos.IsFailure) return Falla(espejos.Error);
                await db.SaveChangesAsync(ct);
                apertura.ReversedByOperationId = reverso.Id;
                RegistroDeCartera.CambiarEstado(credito, LoanStatus.Voided, hoy, Recortar($"Anulación de la carga inicial: {motivo}"));
                total += saldo;
                numeros.Add(credito.Number);
                auditar.Add((reverso, credito, saldo));
            }
            await db.SaveChangesAsync(ct);

            foreach (var (reverso, credito, saldo) in auditar)
                await auditoria.EmitirOperacionRegistradaAsync(reverso.PublicId, reverso.Number, "MigratedLoanVoid", new
                {
                    loan = credito.PublicId,
                    loanNumber = credito.Number,
                    reason = motivo,
                    openingBalance = saldo,
                }, ct);

            return Result.Success(new MigratedVoidResultDto(numeros.Count, total, numeros));
        }, ct);
    }

    private static string Recortar(string texto) => texto.Length <= 500 ? texto : texto[..500];

    private static Result<MigratedVoidResultDto> Falla(Error e) => Result.Failure<MigratedVoidResultDto>(e);
}

/// <summary>La consulta común: créditos de la carga, vigentes, cuya única operación es su saldo inicial y cuyo libro es sólo de ella. (nuevo)</summary>
public static class AnulacionDeCreditosDeLaCarga
{
    public static IQueryable<Loan> Anulables(IApplicationDbContext db) =>
        db.Loans.AsNoTracking()
            .Where(l => !l.IsDeleted && l.Origin == LoanOrigin.Migration && l.Status == LoanStatus.Active)
            .Where(l => !db.LoanOperations.Any(o => o.LoanId == l.Id
                && (o.Kind != LoanOperationKind.OpeningBalance || o.ReversedByOperationId != null)))
            .Where(l => !db.LoanTransactions.Any(t => t.LoanId == l.Id
                && (t.ReversesTransactionId != null || t.ProcessRunId != null
                    || !db.LoanOperations.Any(o => o.Id == t.OperationId && o.Kind == LoanOperationKind.OpeningBalance))));
}
