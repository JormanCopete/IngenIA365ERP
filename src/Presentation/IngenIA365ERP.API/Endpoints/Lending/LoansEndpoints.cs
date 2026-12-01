using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Lending.Loans;
using IngenIA365ERP.Application.Lending.Loans.MigratedVoid;
using IngenIA365ERP.Application.Lending.Loans.TermChange;
using IngenIA365ERP.Application.Lending.Settlement;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Lending;

/// <summary>
/// Los créditos (feature 013; contracts/api.md §8.1 y §8.4). US3 (T0457, FR-048, C11): anular un crédito pendiente de giro
/// (<c>Lending.Disbursements.Void</c>, con motivo e <c>Idempotency-Key</c>), que reversa en la misma transacción las recogidas del desembolso
/// por el contrato. US4 (T0506, FR-061–FR-070, C83): las consultas del crédito —la lista con los saldos de la posición diaria vigente, el
/// detalle, el estado de cuenta y la liquidación a <c>date</c> (D) con la información hasta <c>recordedAsOf</c> (R), el plan con sus versiones,
/// las operaciones con su comprobante de aplicación y el libro—, todas de lectura y sin clave. La liquidación exige
/// <c>Lending.Payoffs.Read</c> y se audita (<c>Lending.Payoff.Viewed</c>); lo demás, <c>Lending.Loans.Read</c>. Fuera del alcance de oficina o
/// línea, el mismo 404 que si el crédito no existiera. Cada ruta sólo reenvía al <see cref="ISender"/>. (nuevo)
/// </summary>
public class LoansEndpoints : ICarterModule
{
    public const string AnularCredito = "Lending.Disbursements.Void";
    public const string LeerCreditos = "Lending.Loans.Read";
    public const string Liquidar = "Lending.Payoffs.Read";
    public const string ConfirmarValidacionFallida = "Lending.ValidationFailures.Confirm";

    /// <summary>2026-11-24 (pedido del dueño): cambiar el plazo de un crédito sin pagos ni causación.</summary>
    public const string CambiarPlazo = "Lending.Loans.ChangeTerm";

    /// <summary>2026-12-01 (pedido del dueño): anular créditos de la carga inicial sin movimientos.</summary>
    public const string AnularCarga = "Lending.Loans.VoidMigrated";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var creditos = LendingGroup.Grupo(app, "/loans", "Cartera Créditos");

        creditos.MapGet("/", async (string? search, LoanStatus? status, Guid? line, Guid? office, Guid? personPublicId, string? role, string? modality,
                int? minDaysPastDue, LoanOrigin? origin, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListLoansQuery(search, status, line, office, personPublicId, role, modality, minDaysPastDue, origin, page ?? 1,
                    pageSize ?? 20), ct))
            .WithName("Lending_Loans_List")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetLoanQuery(id), ct))
            .WithName("Lending_Loans_Get")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/statement", async (Guid id, DateOnly? date, DateTime? recordedAsOf, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetLoanStatementQuery(id, date, Utc(recordedAsOf)), ct))
            .WithName("Lending_Loans_Statement")
            .RequirePermission(LeerCreditos);

        // 2026-11-16 (pedido del dueño): los documentos firmados del crédito (pagaré, carta de instrucciones, libranza) para reimprimirlos.
        creditos.MapGet("/{id:guid}/signed-documents", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetLoanSignedDocumentsQuery(id), ct))
            .WithName("Lending_Loans_SignedDocuments")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/settlement", async (Guid id, DateOnly? date, DateTime? recordedAsOf, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetLoanSettlementQuery(id, date, Utc(recordedAsOf)), ct))
            .WithName("Lending_Loans_Settlement")
            .RequirePermission(Liquidar);

        creditos.MapGet("/{id:guid}/schedule", async (Guid id, int? version, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetRepaymentScheduleQuery(id, version), ct))
            .WithName("Lending_Loans_Schedule")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/schedule/versions", async (Guid id, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListRepaymentScheduleVersionsQuery(id), ct))
            .WithName("Lending_Loans_ScheduleVersions")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/operations", async (Guid id, LoanOperationKind? kind, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListLoanOperationsQuery(id, kind, page ?? 1, pageSize ?? 20), ct))
            .WithName("Lending_Loans_Operations")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/operations/{operationId:guid}", async (Guid id, Guid operationId, ISender sender, CancellationToken ct) =>
                await sender.Send(new GetLoanOperationQuery(id, operationId), ct))
            .WithName("Lending_Loans_Operation")
            .RequirePermission(LeerCreditos);

        creditos.MapGet("/{id:guid}/transactions", async (Guid id, DateOnly? from, DateOnly? to, LoanConcept? concept, int? page, int? pageSize,
                ISender sender, CancellationToken ct) =>
                await sender.Send(new ListLoanTransactionsQuery(id, from, to, concept, page ?? 1, pageSize ?? 50), ct))
            .WithName("Lending_Loans_Transactions")
            .RequirePermission(LeerCreditos);

        creditos.MapPost("/{id:guid}/void", async (Guid id, AnulacionRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new VoidPendingLoanCommand(id, body.Reason ?? string.Empty) { OperationKey = http.ClaveDeOperacion() }, ct))
            .WithName("Lending_Loans_Void")
            .ConClaveDeOperacion()
            .RequirePermission(AnularCredito);

        // US6 (T0597; api.md §8.2; FR-052, B8): confirmar por excepción la obligación de una venta con validación fallida. Por encima de la atribución
        // operativa pasa a decisión (la confirma POST /{id}/validation-failure/decisions); listas, usura, autorización o capacidad no admiten excepción.
        creditos.MapPost("/{id:guid}/validation-failure/confirm", async (Guid id, AnulacionRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new IngenIA365ERP.Application.Lending.Loans.Commands.ConfirmValidationFailureCommand(id, body.Reason ?? string.Empty)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Lending_Loans_ConfirmValidationFailure")
            .ConClaveDeOperacion()
            .RequirePermission(ConfirmarValidacionFallida);

        // 2026-11-24 (pedido del dueño): el cambio de plazo de un crédito sin pagos ni causación. La simulación es de lectura y no lleva clave; el
        // registro lleva clave y motivo. Los dos exigen el mismo permiso, porque simular es el primer paso de cambiarlo.
        creditos.MapGet("/{id:guid}/term-change/simulation", async (Guid id, int installments, DateOnly? firstDueDate, ISender sender, CancellationToken ct) =>
                await sender.Send(new SimulateLoanTermChangeQuery(id, installments, firstDueDate), ct))
            .WithName("Lending_Loans_TermChangeSimulation")
            .RequirePermission(CambiarPlazo);

        creditos.MapPost("/{id:guid}/term-change", async (Guid id, CambioDePlazoRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new ChangeLoanTermCommand(id, body.Installments, body.FirstDueDate, body.Reason ?? string.Empty)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Lending_Loans_TermChange")
            .ConClaveDeOperacion()
            .RequirePermission(CambiarPlazo);

        creditos.MapGet("/migrated-void/candidates", async (Guid? line, string? search, ISender sender, CancellationToken ct) =>
                await sender.Send(new ListMigratedVoidCandidatesQuery(line, search), ct))
            .WithName("Lending_Loans_MigratedVoidCandidates")
            .RequirePermission(AnularCarga);

        creditos.MapPost("/migrated-void", async (AnulacionDeLaCargaRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
                await sender.Send(new VoidMigratedLoansCommand(body.LoanPublicIds ?? [], body.Reason ?? string.Empty)
                {
                    OperationKey = http.ClaveDeOperacion(),
                }, ct))
            .WithName("Lending_Loans_MigratedVoid")
            .ConClaveDeOperacion()
            .RequirePermission(AnularCarga);
    }

    /// <summary>
    /// R llega como instante: con zona se lleva a UTC; sin zona se toma como UTC (es lo que devuelve la API en <c>registeredAt</c> y en la
    /// liquidación), nunca como hora local del servidor.
    /// </summary>
    internal static DateTime? Utc(DateTime? r) => r switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } u => u,
        { Kind: DateTimeKind.Local } l => l.ToUniversalTime(),
        { } u => DateTime.SpecifyKind(u, DateTimeKind.Utc),
    };

    /// <summary>El motivo de la anulación.</summary>
    public sealed record AnulacionRequest(string? Reason);

    /// <summary>El cambio de plazo: las cuotas nuevas, el primer vencimiento (opcional; sin él, el de hoy) y el motivo.</summary>
    public sealed record CambioDePlazoRequest(int Installments, DateOnly? FirstDueDate, string? Reason);

    public sealed record AnulacionDeLaCargaRequest(IReadOnlyList<Guid>? LoanPublicIds, string? Reason);
}
