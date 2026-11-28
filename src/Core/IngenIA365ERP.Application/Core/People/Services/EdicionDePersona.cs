using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Core.People.Contracts;
using IngenIA365ERP.Domain.Common.Identidad;
using IngenIA365ERP.Domain.Entities.Core;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Core.People.Services;

/// <summary>
/// Las reglas de editar una persona, sin guardar (feature 029). Las usan <c>UpdatePersonCommand</c> (Personas) y las fichas de rol que
/// corrigen la persona en el mismo paso que el rol (<see cref="EdicionConPersona"/>): una sola regla, dos puertas. Hasta la 029 vivían
/// dentro del manejador de <c>UpdatePersonCommand</c>.
/// </summary>
public sealed class EdicionDePersona(
    IApplicationDbContext context,
    IDateTimeService dateTime,
    ICurrentUserService currentUser,
    PersonFactory personas)
{
    /// <summary>
    /// Valida y asigna <paramref name="request"/> sobre <paramref name="person"/> (rastreada) sin guardar. Sólo sella
    /// <c>UpdatedAt</c>/<c>UpdatedBy</c> si algún dato cambió (FR-004): guardar sin cambios no deja rastro en la persona.
    /// </summary>
    public async Task<Result> AplicarAsync(Person person, PersonInput request, CancellationToken ct)
    {
        // Feature 017: el número se guarda normalizado sólo si cambió (una fila vieja con puntos que
        // se edita sin tocar el documento no se reescribe) y el usuario se recalcula con tipo y número.
        var cambiaDocumento = person.TaxId != request.TaxId || person.IdType != request.IdType;
        var cambiaDigito = !string.Equals(Vacio(person.TaxIdCheckDigit), Vacio(request.TaxIdCheckDigit), StringComparison.Ordinal);
        var taxId = person.TaxId == request.TaxId ? request.TaxId : UsuarioDeDocumento.NormalizarNumero(request.TaxId);

        // 2026-11-16: las reglas del documento (catálogo de tipos, número normalizado, NIT sin DV y DV de la DIAN) se aplican sólo si
        // cambió el tipo o el número —o el DV, y entonces sólo la del DV—: una fila vieja que se edita sin tocar su documento no se bloquea.
        if (cambiaDocumento || cambiaDigito)
        {
            var falla = DocumentoDePersona.Fallas(request.IdType, request.TaxId, request.TaxIdCheckDigit)
                .FirstOrDefault(f => cambiaDocumento || f.Propiedad == nameof(PersonInput.TaxIdCheckDigit));
            if (falla is not null)
                return Result.Failure(new Error(DocumentoDePersona.CodigoInvalido, falla.Mensaje));
        }

        if (cambiaDocumento)
        {
            // Mismo criterio que al crear: eliminadas incluidas, porque el índice único no las distingue.
            var colision = await personas.ColisionDeDocumentoAsync(request.IdType, taxId, excluirId: person.Id, ct);
            if (colision is not null)
                return Result.Failure(colision);
        }

        int? cityId = null;
        if (request.CityPublicId.HasValue)
        {
            cityId = await context.Cities.AsNoTracking()
                .Where(c => c.PublicId == request.CityPublicId.Value && !c.IsDeleted)
                .Select(c => (int?)c.Id)
                .FirstOrDefaultAsync(ct);
            // 2026-11-16: la ciudad que la persona ya tenía se acepta sin cambio aunque se haya dado de baja; antes impedía guardar
            // cualquier otro dato de la persona (Person.CityNotFound). Una ciudad retirada nueva sigue rechazándose.
            if (cityId is null && person.CityId is { } actual)
            {
                var esLaActual = await context.Cities.IgnoreQueryFilters().AsNoTracking()
                    .AnyAsync(c => c.Id == actual && c.PublicId == request.CityPublicId.Value, ct);
                if (esLaActual) cityId = actual;
            }
            if (cityId is null)
                return Result.Failure(new Error("Person.CityNotFound", "Ciudad no encontrada."));
        }

        person.IdType = request.IdType;
        person.TaxId = taxId;
        if (cambiaDocumento)
            person.Username = UsuarioDeDocumento.DerivarParaPersona(request.IdType, taxId);
        person.TaxIdCheckDigit = request.TaxIdCheckDigit;
        person.IdIssuedAt = request.IdIssuedAt;
        person.IdIssueDate = request.IdIssueDate;
        var nombres = PersonFactory.NombresAGuardar(request);
        (person.FirstName, person.LastName) = (nombres.Nombre, nombres.Apellido);
        person.SecondLastName = nombres.SegundoApellido;
        person.OtherNames = nombres.OtrosNombres;
        person.BusinessName = Vacio(request.BusinessName);
        person.PersonType = request.PersonType;
        person.Address = Vacio(request.Address);
        person.Phone1 = request.Phone1;
        person.Phone2 = request.Phone2;
        person.Mobile = request.Mobile;
        person.Email = Vacio(request.Email);
        person.CityId = cityId;
        person.Gender = request.Gender;
        person.MaritalStatus = request.MaritalStatus;
        person.DateOfBirth = request.DateOfBirth;
        person.EducationLevel = request.EducationLevel;
        // Banderas simples: las edita Personas. Las derivadas no se tocan aquí.
        person.IsThirdParty = request.IsThirdParty;
        person.IsAdvisor = request.IsAdvisor;
        person.IsCustomer = request.IsCustomer;
        person.IsSupplier = request.IsSupplier;
        person.ReceivesInvoice = request.ReceivesInvoice;
        // Perfil tributario (feature 012, T173): sólo lo que viene; un PUT sin él no lo borra.
        PersonFactory.AplicarPerfilTributario(request, person);
        if (!string.IsNullOrWhiteSpace(request.Status))
            person.Status = request.Status;

        if (HuboCambios(person))
        {
            person.UpdatedAt = dateTime.UtcNow;
            person.UpdatedBy = currentUser.UserName;
        }
        return Result.Success();
    }

    /// <summary>Deshace lo asignado por <see cref="AplicarAsync"/> cuando el rol que iba con la persona no se guardó.</summary>
    public void Revertir(Person person)
    {
        if (context is not DbContext ctx) return;
        var entrada = ctx.Entry(person);
        if (entrada.State is not (EntityState.Modified or EntityState.Unchanged)) return;
        entrada.CurrentValues.SetValues(entrada.OriginalValues);
        entrada.State = EntityState.Unchanged;
    }

    /// <summary>¿Cambió algún dato de la persona? Sin contexto de EF (pruebas con dobles) se asume que sí, como antes de la 029.</summary>
    private bool HuboCambios(Person person)
    {
        if (context is not DbContext ctx) return true;
        var entrada = ctx.Entry(person);
        if (entrada.State is EntityState.Detached or EntityState.Added) return true;
        entrada.DetectChanges();
        return entrada.Properties.Any(p => p.IsModified);
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
