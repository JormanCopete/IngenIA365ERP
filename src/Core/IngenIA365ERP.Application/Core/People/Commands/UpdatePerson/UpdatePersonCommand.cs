using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Contracts;
using IngenIA365ERP.Application.Core.People.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.People.Commands.UpdatePerson;

/// <summary>
/// Actualiza datos de la persona en la tabla maestra COR_People: identificación, contacto,
/// demografía, estado y las banderas de rol que son sólo una marca.
///
/// <para>
/// <b>No toca</b> <c>IsEmployee</c>, <c>IsAssociate</c> ni <c>IsSalesperson</c>: no están en
/// <see cref="PersonInput"/>. Hasta el 2026-09-13 el handler sobrescribía las ocho banderas con
/// lo que trajera el cliente, y Empleados/Asociados mandaban sólo la suya: registrar como
/// empleado a una persona asociada le apagaba «Asociado» (feature 008, US3).
/// </para>
/// </summary>
public record UpdatePersonCommand : PersonInput, IRequest<Result>
{
    public Guid PublicId { get; init; }
}

public class UpdatePersonCommandHandler(
    IApplicationDbContext context,
    EdicionDePersona edicion,
    PersonFactory personas)
    : IRequestHandler<UpdatePersonCommand, Result>
{
    public async Task<Result> Handle(UpdatePersonCommand request, CancellationToken ct)
    {
        var person = await context.People.FirstOrDefaultAsync(
            p => p.PublicId == request.PublicId && !p.IsDeleted, ct);
        if (person is null)
            return Result.Failure(new Error("Person.NotFound", "Persona no encontrada."));

        // Feature 029: las reglas viven en EdicionDePersona, que comparten las fichas de rol.
        var aplicado = await edicion.AplicarAsync(person, request, ct);
        if (aplicado.IsFailure) return aplicado;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (PersonFactory.EsColisionDeDocumento(ex))
        {
            var colision = await personas.TraducirColisionAsync(ex, request.IdType, person.TaxId, ct);
            return Result.Failure(colision!);
        }
        return Result.Success();
    }
}

public class UpdatePersonCommandValidator : AbstractValidator<UpdatePersonCommand>
{
    public UpdatePersonCommandValidator()
    {
        // Sin las reglas del documento: el handler las aplica sólo si el tipo, el número o el DV cambiaron (2026-11-16).
        Include(PersonInputValidator.SinReglasDelDocumento());
        RuleFor(x => x.PublicId).NotEmpty();
    }
}
