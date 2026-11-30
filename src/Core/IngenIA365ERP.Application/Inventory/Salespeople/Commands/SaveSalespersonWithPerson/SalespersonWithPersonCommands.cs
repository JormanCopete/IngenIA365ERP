using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Application.Inventory.Salespeople.Commands.CreateSalesperson;
using IngenIA365ERP.Application.Inventory.Salespeople.Commands.UpdateSalesperson;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Salespeople.Commands.SaveSalespersonWithPerson;

/// <summary>
/// Feature 029 (HU2, FR-003): la ficha de Vendedores guarda en un paso el rol y, si vino, la corrección de la persona. Un comando, un
/// <c>SaveChangesAsync</c> (el de <see cref="UpdateSalespersonCommandHandler"/>), un evento de auditoría y la clave de idempotencia de
/// todo comando de Inventario.
/// </summary>
public sealed record UpdateSalespersonWithPersonCommand : IRequest<Result>, IOperacionIdempotente, IConMotivo
{
    public Guid SalespersonPublicId { get; init; }

    public CorreccionDePersona? Person { get; init; }

    public int? SalespersonType { get; init; }

    public bool AppliesCommission { get; init; }

    /// <summary>La <c>version</c> de la fila del vendedor; nula = no se comprueba (FR-010).</summary>
    public string? SalespersonVersion { get; init; }

    public string Reason { get; init; } = string.Empty;

    public Guid OperationKey { get; init; }
}

public sealed class UpdateSalespersonWithPersonCommandValidator : AbstractValidator<UpdateSalespersonWithPersonCommand>
{
    public UpdateSalespersonWithPersonCommandValidator()
    {
        RuleFor(x => x.SalespersonPublicId).NotEmpty();
        RuleFor(x => x.SalespersonType).GreaterThanOrEqualTo(0).When(x => x.SalespersonType is not null);
        RuleFor(x => x.Reason).MaximumLength(ValidadorConMotivo<UpdateSalespersonWithPersonCommand>.LargoMaximo);
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class UpdateSalespersonWithPersonCommandHandler(
    IApplicationDbContext db,
    EdicionConPersona edicion,
    IRequestHandler<UpdateSalespersonCommand, Result> vendedor)
    : IRequestHandler<UpdateSalespersonWithPersonCommand, Result>
{
    public static Error VendedorCambiado() => new("Salesperson.ChangedMeanwhile",
        "Otra persona cambió este vendedor mientras lo editabas. Recarga la ficha y vuelve a aplicar tus cambios.");

    public async Task<Result> Handle(UpdateSalespersonWithPersonCommand request, CancellationToken ct)
    {
        var fila = await db.Salespeople.AsNoTracking()
            .Where(s => s.PublicId == request.SalespersonPublicId && !s.IsDeleted)
            .Select(s => new { s.PersonId, s.CreatedAt, s.UpdatedAt })
            .FirstOrDefaultAsync(ct);
        if (fila is null) return Result.Failure(Error.NotFound);
        if (!VersionDeRegistro.SigueVigente(request.SalespersonVersion, fila.CreatedAt, fila.UpdatedAt))
            return Result.Failure(VendedorCambiado());

        var rol = new UpdateSalespersonCommand
        {
            PublicId = request.SalespersonPublicId,
            SalespersonType = request.SalespersonType,
            AppliesCommission = request.AppliesCommission,
            Reason = request.Reason,
            OperationKey = request.OperationKey,
        };
        return await edicion.GuardarAsync(fila.PersonId, request.Person, () => vendedor.Handle(rol, ct), ct);
    }
}

/// <summary>Feature 029 (HU4): dar el rol de vendedor a una persona existente corrigiendo sus datos en el mismo paso.</summary>
public sealed record RegisterSalespersonForPersonCommand : IRequest<Result<CreateSalespersonResultDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid PersonPublicId { get; init; }

    public CorreccionDePersona? Person { get; init; }

    public int? SalespersonType { get; init; }

    public bool? AppliesCommission { get; init; }

    public string Reason { get; init; } = string.Empty;

    public Guid OperationKey { get; init; }
}

public sealed class RegisterSalespersonForPersonCommandValidator : AbstractValidator<RegisterSalespersonForPersonCommand>
{
    public RegisterSalespersonForPersonCommandValidator()
    {
        RuleFor(x => x.PersonPublicId).NotEmpty();
        RuleFor(x => x.SalespersonType).GreaterThanOrEqualTo(0).When(x => x.SalespersonType is not null);
        RuleFor(x => x.Reason).MaximumLength(ValidadorConMotivo<RegisterSalespersonForPersonCommand>.LargoMaximo);
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class RegisterSalespersonForPersonCommandHandler(
    IApplicationDbContext db,
    EdicionConPersona edicion,
    IRequestHandler<CreateSalespersonCommand, Result<CreateSalespersonResultDto>> vendedor)
    : IRequestHandler<RegisterSalespersonForPersonCommand, Result<CreateSalespersonResultDto>>
{
    public async Task<Result<CreateSalespersonResultDto>> Handle(RegisterSalespersonForPersonCommand request, CancellationToken ct)
    {
        var personaId = await db.People.AsNoTracking()
            .Where(p => p.PublicId == request.PersonPublicId && !p.IsDeleted)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (personaId is null) return Result.Failure<CreateSalespersonResultDto>(Error.NotFound);

        var rol = new CreateSalespersonCommand
        {
            PersonPublicId = request.PersonPublicId,
            SalespersonType = request.SalespersonType,
            AppliesCommission = request.AppliesCommission,
            Reason = request.Reason,
            OperationKey = request.OperationKey,
        };
        return await edicion.GuardarAsync(personaId.Value, request.Person, () => vendedor.Handle(rol, ct), ct);
    }
}
