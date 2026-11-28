using FluentAssertions;
using IngenIA365ERP.Application.Common.Concurrencia;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Core.Associates.Commands.SaveAssociateWithPerson;
using IngenIA365ERP.Application.Core.Associates.Commands.UpdateAssociate;
using IngenIA365ERP.Application.Core.People.Contracts;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Domain.Entities.Core;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Core.People;

/// <summary>
/// Feature 029: la ficha de rol guarda la corrección de la persona y el rol en un paso. Con el permiso y los dos cambios, quedan los dos;
/// sin cambios en la persona, no se toca (FR-004); sin el permiso, se rechaza (FR-005); si el rol falla, la persona no queda cambiada
/// (FR-003); con una versión vieja, se pide recargar (FR-010).
/// </summary>
public class EdicionConPersonaTests
{
    private readonly PersonasTestData _d = new();
    private readonly ICurrentUserPermissions _permisos = Substitute.For<ICurrentUserPermissions>();

    public EdicionConPersonaTests() => ConPermisos("Core.People.Update", "Core.Associates.Update");

    private void ConPermisos(params string[] codigos) =>
        _permisos.ListAsync(Arg.Any<CancellationToken>()).Returns(codigos.ToList().AsReadOnly());

    private UpdateAssociateWithPersonCommandHandler Handler()
    {
        var edicion = new EdicionDePersona(_d.Db, _d.Clock, _d.User, _d.Personas);
        return new UpdateAssociateWithPersonCommandHandler(_d.Db, new EdicionConPersona(_d.Db, edicion, _d.Personas, _permisos),
            new UpdateAssociateCommandHandler(_d.Db, _d.Clock, _d.User));
    }

    private (Person Persona, Associate Asociado) Asociada()
    {
        var p = _d.Persona(asociada: true);
        var a = _d.Db.Associates.Single(x => x.PersonId == p.Id);
        return (p, a);
    }

    private static PersonInput Datos(Person p, string? segundoApellido = null) => PersonasTestData.Entrada(p.TaxId, p.FirstName, p.LastName) with
    {
        SecondLastName = segundoApellido,
        Email = p.Email,
        Mobile = p.Mobile,
        Gender = p.Gender,
        MaritalStatus = p.MaritalStatus,
        Status = p.Status,
    };

    private static UpdateAssociateCommand Rol(decimal tasa) => new() { ContributionRate = tasa, Status = "A" };

    private async Task<Person> Releer(int id)
    {
        _d.Db.ChangeTracker.Clear();
        return await _d.Db.People.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    [Fact]
    public async Task Persona_y_rol_quedan_en_un_solo_paso()
    {
        var (p, a) = Asociada();

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Person = new CorreccionDePersona { Data = Datos(p, "Gómez"), Version = VersionDeRegistro.De(p) },
            Associate = Rol(7m),
        }, CancellationToken.None);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        (await Releer(p.Id)).SecondLastName.Should().Be("Gómez");
        (await _d.Db.Associates.AsNoTracking().SingleAsync(x => x.Id == a.Id)).ContributionRate.Should().Be(7m);
    }

    [Fact]
    public async Task Sin_correccion_la_persona_no_se_toca()
    {
        var (p, a) = Asociada();
        var antes = p.UpdatedAt;

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand { AssociatePublicId = a.PublicId, Associate = Rol(6m) },
            CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        (await Releer(p.Id)).UpdatedAt.Should().Be(antes);
    }

    [Fact]
    public async Task Una_correccion_igual_a_lo_guardado_no_sella_la_persona()
    {
        var (p, a) = Asociada();
        var antes = p.UpdatedAt;

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Person = new CorreccionDePersona { Data = Datos(p) },
            Associate = Rol(6m),
        }, CancellationToken.None);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : "");
        (await Releer(p.Id)).UpdatedAt.Should().Be(antes, "guardar sin cambios no deja rastro en la persona (FR-004)");
    }

    [Fact]
    public async Task Sin_el_permiso_de_personas_se_rechaza_y_no_se_guarda_nada()
    {
        ConPermisos("Core.Associates.Update");
        var (p, a) = Asociada();

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Person = new CorreccionDePersona { Data = Datos(p, "Gómez") },
            Associate = Rol(9m),
        }, CancellationToken.None);

        r.Error.Code.Should().Be("Person.UpdateNotAllowed");
        (await Releer(p.Id)).SecondLastName.Should().BeNull();
        (await _d.Db.Associates.AsNoTracking().SingleAsync(x => x.Id == a.Id)).ContributionRate.Should().NotBe(9m);
    }

    [Fact]
    public async Task Si_el_rol_falla_la_persona_no_queda_cambiada()
    {
        var (p, a) = Asociada();

        // Retirar desde Asociados es de la Cartera (Associate.WithdrawalOwnedByLending): el rol falla después de aplicar la persona.
        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Person = new CorreccionDePersona { Data = Datos(p, "Gómez") },
            Associate = Rol(5m) with { Status = UpdateAssociateCommandHandler.EstadoRetirado },
        }, CancellationToken.None);

        r.IsFailure.Should().BeTrue();
        await _d.Db.SaveChangesAsync();
        (await Releer(p.Id)).SecondLastName.Should().BeNull("la corrección se deshace si el rol no se guarda");
    }

    [Fact]
    public async Task Con_una_version_vieja_de_la_persona_pide_recargar()
    {
        var (p, a) = Asociada();

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Person = new CorreccionDePersona { Data = Datos(p, "Gómez"), Version = "1" },
            Associate = Rol(5m),
        }, CancellationToken.None);

        r.Error.Code.Should().Be("Person.ChangedMeanwhile");
    }

    [Fact]
    public async Task Con_una_version_vieja_del_asociado_pide_recargar()
    {
        var (_, a) = Asociada();

        var r = await Handler().Handle(new UpdateAssociateWithPersonCommand
        {
            AssociatePublicId = a.PublicId,
            Associate = Rol(5m),
            AssociateVersion = "1",
        }, CancellationToken.None);

        r.Error.Code.Should().Be("Associate.ChangedMeanwhile");
    }
}
