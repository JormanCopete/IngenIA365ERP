using FluentAssertions;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Models.Personas;
using IngenIA365ERP.Shared.Services.Core;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Personas;

/// <summary>
/// Feature 029: la persona dentro de una ficha de rol. Se edita con el permiso, sólo viaja si cambió (FR-004), dice sus otros roles
/// (FR-011) y lleva el error a su pestaña (FR-009).
/// </summary>
public class PersonaEnFichaTests
{
    private static PersonaDto Ana(bool asociada = true, bool empleada = false) => new()
    {
        PublicId = Guid.NewGuid(),
        IdType = "C",
        TaxId = "52123456",
        FirstName = "Ana",
        LastName = "Pérez",
        PersonType = "01",
        Status = "A",
        IsAssociate = asociada,
        IsEmployee = empleada,
        Version = "638000000000000000",
    };

    [Fact]
    public void Sin_cambios_no_viaja_la_persona()
    {
        var p = PersonaEnFicha.DeExistente(Ana(), puedeEditar: true);

        p.Editable.Should().BeTrue();
        p.Cambio.Should().BeFalse();
        p.Correccion().Should().BeNull();
        p.Validar().Should().BeEmpty();
    }

    [Fact]
    public void Con_un_cambio_viaja_la_correccion_con_la_version_leida()
    {
        var p = PersonaEnFicha.DeExistente(Ana(), puedeEditar: true);
        p.Modelo.SecondLastName = "Gómez";

        var c = p.Correccion();

        c.Should().NotBeNull();
        c!.Data.SecondLastName.Should().Be("Gómez");
        c.Version.Should().Be("638000000000000000");
    }

    [Fact]
    public void Sin_permiso_es_de_solo_lectura_y_no_viaja_aunque_cambie()
    {
        var p = PersonaEnFicha.DeExistente(Ana(), puedeEditar: false);
        p.Modelo.SecondLastName = "Gómez";

        p.Editable.Should().BeFalse();
        p.SoloLecturaPorPermiso.Should().BeTrue();
        p.Correccion().Should().BeNull();
    }

    [Fact]
    public void La_persona_nueva_se_edita_siempre_y_se_valida()
    {
        var p = PersonaEnFicha.DeNueva("52123456");

        p.Editable.Should().BeTrue();
        p.SoloLecturaPorPermiso.Should().BeFalse();
        p.Correccion().Should().BeNull();
        p.Validar().Should().NotBeEmpty("faltan nombre y apellido");
    }

    [Fact]
    public void Dice_los_otros_roles_sin_el_de_la_ficha()
    {
        var p = PersonaEnFicha.DeExistente(Ana(asociada: true, empleada: true), puedeEditar: true);

        p.OtrosRoles(RolDeFicha.Asociado).Should().Equal("empleado");
        p.OtrosRoles(RolDeFicha.Empleado).Should().Equal("asociado");
        p.OtrosRoles(RolDeFicha.Vendedor).Should().Equal("asociado", "empleado");
    }

    [Theory]
    [InlineData("Person.TaxIdDuplicate", null, SeccionDePersona.Identificacion)]
    [InlineData("Person.DocumentInvalid", null, SeccionDePersona.Identificacion)]
    [InlineData("Person.CityNotFound", null, SeccionDePersona.Contacto)]
    [InlineData("Validation.Invalid", "El correo electrónico no es válido.", SeccionDePersona.Contacto)]
    [InlineData("Validation.Invalid", "La fecha de nacimiento no puede ser futura.", SeccionDePersona.Demografia)]
    [InlineData("Validation.Invalid", "El código CIIU no es válido.", SeccionDePersona.DatosTributarios)]
    [InlineData("Validation.Invalid", "El primer apellido es obligatorio.", SeccionDePersona.Identificacion)]
    public void El_error_de_la_persona_lleva_a_su_pestana(string codigo, string? mensaje, SeccionDePersona esperada) =>
        PersonaEnFicha.SeccionDelError(codigo, mensaje).Should().Be(esperada);

    [Theory]
    [InlineData("Person.ChangedMeanwhile", null)]
    [InlineData("Person.UpdateNotAllowed", null)]
    [InlineData("Associate.ChangedMeanwhile", null)]
    [InlineData("Validation.Invalid", "La tasa de aporte no puede ser negativa.")]
    [InlineData(null, null)]
    public void Los_demas_errores_no_mueven_la_pestana(string? codigo, string? mensaje) =>
        PersonaEnFicha.SeccionDelError(codigo, mensaje).Should().BeNull();
}
