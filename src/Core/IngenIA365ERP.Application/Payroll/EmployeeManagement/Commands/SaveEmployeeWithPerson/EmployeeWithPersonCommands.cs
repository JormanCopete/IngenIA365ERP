using FluentValidation;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Application.Payroll.EmployeeManagement.Commands.RegisterEmployee;
using IngenIA365ERP.Application.Payroll.EmployeeManagement.Commands.UpdateEmployee;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.EmployeeManagement.Commands.SaveEmployeeWithPerson;

/// <summary>
/// Feature 029 (HU2, FR-003): la ficha de Empleados guarda en un paso los datos laborales y, si vino, la corrección de la persona. Un
/// comando, un <c>SaveChangesAsync</c> (el de <see cref="UpdateEmployeeCommandHandler"/>) y un evento de auditoría.
/// </summary>
public sealed record UpdateEmployeeWithPersonCommand : IRequest<Result>
{
    public Guid EmployeePublicId { get; init; }

    public CorreccionDePersona? Person { get; init; }

    public UpdateEmployeeCommand Employee { get; init; } = null!;

    /// <summary>La <c>version</c> de <c>GET /api/payroll/employees/{id}</c>; nula = no se comprueba (FR-010).</summary>
    public string? EmployeeVersion { get; init; }
}

public sealed class UpdateEmployeeWithPersonCommandValidator : AbstractValidator<UpdateEmployeeWithPersonCommand>
{
    public UpdateEmployeeWithPersonCommandValidator()
    {
        RuleFor(x => x.EmployeePublicId).NotEmpty();
        RuleFor(x => x.Employee).NotNull().WithMessage("Faltan los datos laborales.")
            .SetValidator(new UpdateEmployeeCommandValidator());
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class UpdateEmployeeWithPersonCommandHandler(
    IApplicationDbContext context,
    EdicionConPersona edicion,
    IRequestHandler<UpdateEmployeeCommand, Result> empleado)
    : IRequestHandler<UpdateEmployeeWithPersonCommand, Result>
{
    public static Error EmpleadoCambiado() => new("Employee.ChangedMeanwhile",
        "Otra persona cambió este empleado mientras lo editabas. Recarga la ficha y vuelve a aplicar tus cambios.");

    public async Task<Result> Handle(UpdateEmployeeWithPersonCommand request, CancellationToken ct)
    {
        var fila = await context.Employees.AsNoTracking()
            .Where(e => e.PublicId == request.EmployeePublicId && !e.IsDeleted)
            .Select(e => new { e.PersonId, e.CreatedAt, e.UpdatedAt })
            .FirstOrDefaultAsync(ct);
        if (fila is null)
            return Result.Failure(new Error("Employee.NotFound", "Empleado no encontrado."));
        if (!VersionDeRegistro.SigueVigente(request.EmployeeVersion, fila.CreatedAt, fila.UpdatedAt))
            return Result.Failure(EmpleadoCambiado());

        var rol = request.Employee with { EmployeePublicId = request.EmployeePublicId };
        return await edicion.GuardarAsync(fila.PersonId, request.Person, () => empleado.Handle(rol, ct), ct);
    }
}

/// <summary>Feature 029 (HU4): registrar como empleado a una persona existente corrigiendo sus datos en el mismo paso.</summary>
public sealed record RegisterEmployeeForPersonCommand : IRequest<Result<Guid>>
{
    public CorreccionDePersona? Person { get; init; }

    public RegisterEmployeeCommand Employee { get; init; } = null!;
}

public sealed class RegisterEmployeeForPersonCommandValidator : AbstractValidator<RegisterEmployeeForPersonCommand>
{
    public RegisterEmployeeForPersonCommandValidator()
    {
        RuleFor(x => x.Employee).NotNull().WithMessage("Faltan los datos laborales.")
            .SetValidator(new RegisterEmployeeCommandValidator());
        RuleFor(x => x.Person!).SetValidator(new CorreccionDePersonaValidator()).When(x => x.Person is not null);
    }
}

public sealed class RegisterEmployeeForPersonCommandHandler(
    IApplicationDbContext context,
    EdicionConPersona edicion,
    IRequestHandler<RegisterEmployeeCommand, Result<Guid>> empleado)
    : IRequestHandler<RegisterEmployeeForPersonCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterEmployeeForPersonCommand request, CancellationToken ct)
    {
        var personaId = await context.People.AsNoTracking()
            .Where(p => p.PublicId == request.Employee.PersonPublicId && !p.IsDeleted)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (personaId is null)
            return Result.Failure<Guid>(new Error("Employee.PersonNotFound", "Persona no encontrada."));

        return await edicion.GuardarAsync(personaId.Value, request.Person, () => empleado.Handle(request.Employee, ct), ct);
    }
}
