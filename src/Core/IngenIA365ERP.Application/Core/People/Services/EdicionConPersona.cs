using FluentValidation;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Core.People.Contracts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.People.Services;

/// <summary>La corrección de la persona que viaja con el rol (feature 029): los datos y la versión que la pantalla leyó.</summary>
public sealed record CorreccionDePersona
{
    public PersonInput Data { get; init; } = null!;

    /// <summary>La <c>version</c> de <c>GET /api/core/people/{id}</c>; nula = no se comprueba.</summary>
    public string? Version { get; init; }
}

public sealed class CorreccionDePersonaValidator : AbstractValidator<CorreccionDePersona>
{
    public CorreccionDePersonaValidator()
    {
        // Sin las reglas del documento, como UpdatePersonCommand: EdicionDePersona las aplica si el documento cambió.
        RuleFor(x => x.Data).NotNull().WithMessage("Faltan los datos de la persona.")
            .SetValidator(PersonInputValidator.SinReglasDelDocumento());
    }
}

/// <summary>
/// Guarda en un paso la corrección de la persona y la operación del rol (feature 029, FR-003): las fichas de Asociados, Empleados y
/// Vendedores. La persona se corrige con las mismas reglas que Personas (<see cref="EdicionDePersona"/>) y el rol con su manejador de
/// siempre, que hace el único <c>SaveChangesAsync</c>: persona y rol quedan juntos o ninguno. Lo llaman los comandos compuestos de cada
/// rol, que invocan el manejador del rol directo (sin <c>ISender</c>) para que el guardado sea un solo evento de auditoría.
/// </summary>
public sealed class EdicionConPersona(
    IApplicationDbContext context,
    EdicionDePersona edicion,
    PersonFactory personas,
    ICurrentUserPermissions permisos)
{
    public const string PermisoDeEditarPersona = "Core.People.Update";

    public static Error SinPermiso() => new("Person.UpdateNotAllowed",
        "No tienes permiso para editar los datos de la persona; guarda sin cambiarlos o pide el permiso.");

    public static Error PersonaCambiada() => new("Person.ChangedMeanwhile",
        "Otra persona cambió estos datos personales mientras los editabas. Recarga la ficha y vuelve a aplicar tus cambios.");

    /// <param name="personaId">El <c>Id</c> interno de la persona del rol.</param>
    /// <param name="correccion">Nula: la persona no se toca y sólo corre el rol.</param>
    /// <param name="guardarRol">El manejador del rol; su <c>SaveChangesAsync</c> guarda también la persona.</param>
    public async Task<Result<T>> GuardarAsync<T>(int personaId, CorreccionDePersona? correccion, Func<Task<Result<T>>> guardarRol,
        CancellationToken ct)
    {
        if (correccion is null) return await guardarRol();

        if (!permisos.EsMaestroGlobal && !(await permisos.ListAsync(ct)).Contains(PermisoDeEditarPersona))
            return Result.Failure<T>(SinPermiso());

        return await TransaccionExplicita.EjecutarAsync(context, async () =>
        {
            var persona = await context.People.FirstOrDefaultAsync(p => p.Id == personaId && !p.IsDeleted, ct);
            if (persona is null)
                return Result.Failure<T>(new Error("Person.NotFound", "Persona no encontrada."));
            if (!VersionDeRegistro.SigueVigente(correccion.Version, persona.CreatedAt, persona.UpdatedAt))
                return Result.Failure<T>(PersonaCambiada());

            var aplicado = await edicion.AplicarAsync(persona, correccion.Data, ct);
            if (aplicado.IsFailure)
            {
                edicion.Revertir(persona);
                return Result.Failure<T>(aplicado.Error);
            }

            Result<T> rol;
            try
            {
                rol = await guardarRol();
            }
            catch (DbUpdateException ex) when (PersonFactory.EsColisionDeDocumento(ex))
            {
                context.DescartarCambios();
                var colision = await personas.TraducirColisionAsync(ex, correccion.Data.IdType, persona.TaxId, ct);
                return Result.Failure<T>(colision!);
            }

            if (rol.IsFailure) edicion.Revertir(persona);
            return rol;
        }, ct);
    }

    /// <summary>La variante para los roles cuyo manejador devuelve un <see cref="Result"/> sin valor.</summary>
    public async Task<Result> GuardarAsync(int personaId, CorreccionDePersona? correccion, Func<Task<Result>> guardarRol, CancellationToken ct)
    {
        var r = await GuardarAsync(personaId, correccion, async () =>
        {
            var x = await guardarRol();
            return x.IsSuccess ? Result.Success(true) : Result.Failure<bool>(x.Error);
        }, ct);
        return r.IsSuccess ? Result.Success() : Result.Failure(r.Error);
    }
}
