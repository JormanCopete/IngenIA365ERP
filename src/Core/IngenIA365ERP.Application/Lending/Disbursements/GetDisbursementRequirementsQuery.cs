using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Adapters;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Configuration;
using IngenIA365ERP.Application.Lending.Origination;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Disbursements;

/// <summary>
/// Lo que la línea exige para desembolsar la solicitud y lo que falta hoy (2026-12-02, pedido del dueño: «se hizo la solicitud y en ningún momento
/// mostró que eso faltaba»). <c>GET /api/lending/applications/{id}/disbursement-requirements</c>, <c>Lending.Applications.Read</c>. Sólo lee: la regla de
/// garantías de la versión vigente hoy que casa por el monto (el aprobado, o el pedido mientras no se decide) y el plazo, evaluada por
/// <see cref="GarantiasExigidas"/> igual que el desembolso. Desde el borrador, para que nadie llegue a desembolsar sin saberlo.
/// </summary>
public sealed record GetDisbursementRequirementsQuery(Guid ApplicationPublicId) : IRequest<Result<DisbursementRequirementsDto>>;

/// <summary>
/// <see cref="Required"/>: lo que exige la línea, una frase por requisito (vacío si no exige garantías). <see cref="Pending"/>: lo que falta perfeccionar;
/// <see cref="Shortfalls"/>: los codeudores o la cobertura que no alcanzan. <see cref="Ready"/>: nada de eso impide desembolsar.
/// </summary>
public sealed record DisbursementRequirementsDto(
    IReadOnlyList<string> Required,
    IReadOnlyList<GarantiaPendienteDto> Pending,
    IReadOnlyList<string> Shortfalls,
    bool Ready);

public sealed class GetDisbursementRequirementsQueryHandler(
    IApplicationDbContext db,
    IAlcanceDeCartera alcanceDeLaPeticion,
    LendingAuditEmitter auditoria,
    GuardiaDeCanalesExternos guardia,
    IDateTimeService reloj) : IRequestHandler<GetDisbursementRequirementsQuery, Result<DisbursementRequirementsDto>>
{
    public async Task<Result<DisbursementRequirementsDto>> Handle(GetDisbursementRequirementsQuery request, CancellationToken ct)
    {
        var leida = await SolicitudEnAlcance.LeerAsync(db, alcanceDeLaPeticion, auditoria, request.ApplicationPublicId, seguir: false, ct);
        if (leida.IsFailure) return Result.Failure<DisbursementRequirementsDto>(leida.Error);
        var s = leida.Value;

        var hoy = reloj.HoyLocal;
        var version = await new VersionVigenteDeLinea(db).LeerAsync(s.CreditLineId, hoy, null, ct);
        if (version is null) return Result.Success(new DisbursementRequirementsDto([], [], [], true));

        var monto = s.ApprovedAmount ?? s.RequestedAmount;
        var regla = GarantiasExigidas.ReglaQueCasa(version.Garantias, monto, s.TermMonths ?? 0);
        var codeudores = await db.CreditApplicationParties.AsNoTracking()
            .CountAsync(p => p.ApplicationId == s.Id && !p.IsDeleted && p.Role == CreditPartyRole.CoDebtor, ct);
        var evaluadas = await GarantiasExigidas.EvaluarAsync(db, guardia, s, regla, monto, codeudores, hoy, ct);
        var faltas = evaluadas.Faltas.Select(e => e.Message).ToList();
        if (evaluadas.Simulado is { } simulado) faltas.Add(simulado.Message);
        return Result.Success(new DisbursementRequirementsDto(evaluadas.Exige, evaluadas.Pendientes, faltas,
            evaluadas.Pendientes.Count == 0 && faltas.Count == 0));
    }
}
