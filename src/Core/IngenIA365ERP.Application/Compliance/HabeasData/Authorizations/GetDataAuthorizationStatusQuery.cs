using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Compliance.HabeasData.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Compliance;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Compliance.HabeasData.Authorizations;

/// <summary>
/// Cómo está la autorización de un titular para una finalidad (y un canal, en el de contacto): <c>Active</c>, <c>Declined</c>, <c>Revoked</c>,
/// <c>Missing</c> (nunca se decidió) o <c>NoPolicy</c> (nunca se decidió y la cooperativa no tiene publicada la política de esa finalidad).
/// <see cref="RequiresEvidence"/> dice si registrarla exige el soporte firmado. (nuevo, feature 039)
/// </summary>
public sealed record DataAuthorizationStatusItemDto(
    DataAuthorizationPurpose Purpose,
    DataAuthorizationChannel? ContactChannel,
    string Status,
    bool HasEvidence,
    bool RequiresEvidence,
    DateTime? DecidedAt);

/// <summary>La política vigente del tratamiento general, para mostrársela al titular antes de que decida. (nuevo, feature 039)</summary>
public sealed record AuthorizationPolicyDto(Guid PublicId, int Version, string Title, string Text);

/// <summary>El estado de las autorizaciones de un titular, una por finalidad y canal. (nuevo, feature 039)</summary>
public sealed record DataAuthorizationStatusDto(
    Guid PersonPublicId,
    string PersonName,
    AuthorizationPolicyDto? Policy,
    IReadOnlyList<DataAuthorizationStatusItemDto> Items);

/// <summary>Los estados de <see cref="DataAuthorizationStatusItemDto.Status"/> que no son una decisión. (nuevo, feature 039)</summary>
public static class EstadosDeFinalidad
{
    public const string Missing = "Missing";
    public const string NoPolicy = "NoPolicy";
}

/// <summary>
/// El estado de las autorizaciones de un titular (feature 039; <c>GET /api/compliance/habeas-data/authorizations/status?personPublicId=</c>, con
/// <c>Compliance.HabeasData.ViewHistory</c> o <c>Compliance.HabeasData.RecordConsent</c>): lo que rige hoy por finalidad y canal, sin la historia, para
/// que quien registra al asociado, abre su cuenta o toma su solicitud vea qué falta y lo registre ahí mismo. Sólo lee; las reglas de qué exige soporte
/// son las de <see cref="AutorizacionGeneral"/>. (nuevo)
/// </summary>
public sealed record GetDataAuthorizationStatusQuery(Guid PersonPublicId) : IRequest<Result<DataAuthorizationStatusDto>>;

public sealed class GetDataAuthorizationStatusQueryValidator : AbstractValidator<GetDataAuthorizationStatusQuery>
{
    public GetDataAuthorizationStatusQueryValidator() => RuleFor(x => x.PersonPublicId).NotEmpty().WithMessage("Indique el titular (personPublicId).");
}

public sealed class GetDataAuthorizationStatusQueryHandler(IApplicationDbContext db, ICurrentUserService usuario, AutorizacionGeneral general)
    : IRequestHandler<GetDataAuthorizationStatusQuery, Result<DataAuthorizationStatusDto>>
{
    public async Task<Result<DataAuthorizationStatusDto>> Handle(GetDataAuthorizationStatusQuery request, CancellationToken ct)
    {
        if (!int.TryParse(usuario.TenantId, out var cooperativa))
            return Result.Failure<DataAuthorizationStatusDto>("Auth.TenantRequired", "El usuario actual no está asociado a una cooperativa.");
        var persona = await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.PublicId == request.PersonPublicId && !p.IsDeleted, ct);
        if (persona is null)
            return Result.Failure<DataAuthorizationStatusDto>(new Error("Core.Person.NotFound", "La persona no existe en esta cooperativa."));

        var politicas = await db.HabeasDataPolicyVersions.AsNoTracking()
            .Where(p => p.TenantId == cooperativa && p.EffectiveTo == null)
            .Select(p => new { p.PublicId, p.Purpose, p.VersionNumber, p.Title, p.ContentMarkdown })
            .ToListAsync(ct);
        var decisiones = await db.HabeasDataConsents.AsNoTracking()
            .Where(c => c.TenantId == cooperativa && c.PersonId == persona.Id)
            .OrderBy(c => c.ActionAt).ThenBy(c => c.Id)
            .Select(c => new { c.Purpose, c.ContactChannel, c.Action, c.ActionAt, c.Origin, c.EvidenceAttachmentPublicId })
            .ToListAsync(ct);
        var exigeParametro = await general.ExigeEvidenciaAsync(ct);

        var items = AutorizacionGeneral.Finalidades.Select(f =>
        {
            var ultima = decisiones.LastOrDefault(d => d.Purpose == f.Purpose && d.ContactChannel == f.ContactChannel);
            var estado = ultima?.Action switch
            {
                AccionesDeConsentimiento.Accepted => EstadosDeAutorizacion.Active,
                AccionesDeConsentimiento.Declined => EstadosDeAutorizacion.Declined,
                AccionesDeConsentimiento.Revoked => EstadosDeAutorizacion.Revoked,
                _ => politicas.Any(p => p.Purpose == f.Purpose) ? EstadosDeFinalidad.Missing : EstadosDeFinalidad.NoPolicy,
            };
            return new DataAuthorizationStatusItemDto(f.Purpose, f.ContactChannel, estado,
                ultima is { EvidenceAttachmentPublicId: not null },
                exigeParametro || AutorizacionGeneral.ExigeEvidenciaSiempre(f.Purpose),
                ultima?.ActionAt);
        }).ToList();

        var deTratamiento = politicas.FirstOrDefault(p => p.Purpose == DataAuthorizationPurpose.GeneralTreatment);
        return Result.Success(new DataAuthorizationStatusDto(request.PersonPublicId, string.IsNullOrWhiteSpace(persona.BusinessName) ? NombreDePersona.Completo(persona) : persona.BusinessName!,
            deTratamiento is null ? null : new AuthorizationPolicyDto(deTratamiento.PublicId, deTratamiento.VersionNumber, deTratamiento.Title, deTratamiento.ContentMarkdown),
            items));
    }
}
