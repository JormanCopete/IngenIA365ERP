using FluentValidation;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.Associates.Commands.RegisterAssociate;
using IngenIA365ERP.Application.Core.Associates.Commands.UpdateAssociate;
using IngenIA365ERP.Application.Core.People.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.Associates.Commands.SaveAssociateWithPerson;

/// <summary>
/// Feature 029 (HU1, FR-003): la ficha de Asociados guarda en un paso la afiliación y, si vino, la corrección de la persona. Un comando,
/// un <c>SaveChangesAsync</c> (el de <see cref="UpdateAssociateCommandHandler"/>) y un evento de auditoría.
/// </summary>
public sealed record UpdateAssociateWithPersonCommand : IRequest<Result>
{
    public Guid AssociatePublicId { get; init; }

    public CorreccionDePersona? Person { get; init; }

    public UpdateAssociateCommand Associate { get; init; } = null!;

    /// <summary>La <c>version</c> de <c>GET /api/core/associates/{id}</c>; nula = no se comprueba (FR-010).</summary>
    public string? AssociateVersion { get; init; }
}

public sealed class UpdateAssociateWithPersonCommandValidator : AbstractValidator<UpdateAssociateWithPersonCommand>
{
    public UpdateAssociateWithPersonCommandValidator()
    {
        RuleFor(x => x.AssociatePublicId).NotEmpty();
        RuleFor(x => x.Associate).NotNull().WithMessage("Faltan los datos de la afiliación.")
            .SetValidator(new UpdateAssociateCommandValidator());
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class UpdateAssociateWithPersonCommandHandler(
    IApplicationDbContext context,
    EdicionConPersona edicion,
    IRequestHandler<UpdateAssociateCommand, Result> asociado)
    : IRequestHandler<UpdateAssociateWithPersonCommand, Result>
{
    public static Error AsociadoCambiado() => new("Associate.ChangedMeanwhile",
        "Otra persona cambió este asociado mientras lo editabas. Recarga la ficha y vuelve a aplicar tus cambios.");

    public async Task<Result> Handle(UpdateAssociateWithPersonCommand request, CancellationToken ct)
    {
        var fila = await context.Associates.AsNoTracking()
            .Where(a => a.PublicId == request.AssociatePublicId && !a.IsDeleted)
            .Select(a => new { a.PersonId, a.CreatedAt, a.UpdatedAt })
            .FirstOrDefaultAsync(ct);
        if (fila is null)
            return Result.Failure(new Error("Associate.NotFound", "Asociado no encontrado."));
        if (!VersionDeRegistro.SigueVigente(request.AssociateVersion, fila.CreatedAt, fila.UpdatedAt))
            return Result.Failure(AsociadoCambiado());

        var rol = request.Associate with { PublicId = request.AssociatePublicId };
        return await edicion.GuardarAsync(fila.PersonId, request.Person, () => asociado.Handle(rol, ct), ct);
    }
}

/// <summary>
/// Feature 029 (HU4, escenario 3): afiliar a una persona existente corrigiendo sus datos en el mismo paso. Sin corrección es
/// <see cref="RegisterAssociateCommand"/> tal cual.
/// </summary>
public sealed record RegisterAssociateForPersonCommand : IRequest<Result<Guid>>
{
    public CorreccionDePersona? Person { get; init; }

    public RegisterAssociateCommand Associate { get; init; } = null!;
}

public sealed class RegisterAssociateForPersonCommandValidator : AbstractValidator<RegisterAssociateForPersonCommand>
{
    public RegisterAssociateForPersonCommandValidator()
    {
        RuleFor(x => x.Associate).NotNull().WithMessage("Faltan los datos de la afiliación.")
            .SetValidator(new RegisterAssociateCommandValidator());
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class RegisterAssociateForPersonCommandHandler(
    IApplicationDbContext context,
    EdicionConPersona edicion,
    IRequestHandler<RegisterAssociateCommand, Result<Guid>> asociado)
    : IRequestHandler<RegisterAssociateForPersonCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterAssociateForPersonCommand request, CancellationToken ct)
    {
        var personaId = await context.People.AsNoTracking()
            .Where(p => p.PublicId == request.Associate.PersonPublicId && !p.IsDeleted)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (personaId is null)
            return Result.Failure<Guid>(new Error("Associate.PersonNotFound", "Persona no encontrada."));

        return await edicion.GuardarAsync(personaId.Value, request.Person, () => asociado.Handle(request.Associate, ct), ct);
    }
}
