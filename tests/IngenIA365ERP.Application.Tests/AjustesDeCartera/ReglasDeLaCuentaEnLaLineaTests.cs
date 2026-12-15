using FluentAssertions;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// 2026-12-11: la línea contable de una nota trae las reglas de su cuenta. La pantalla las tomaba de la lista de cuentas leída al abrir; una cuenta
/// habilitada para Ajustes después quedaba sin reglas al guardar y desaparecía el centro de costo que exigía, así que la nota no se podía corregir.
/// </summary>
public class ReglasDeLaCuentaEnLaLineaTests
{
    [Fact]
    public void La_linea_lleva_lo_que_exige_su_cuenta_como_la_lista_de_cuentas_de_la_nota()
    {
        var cuenta = new ChartOfAccount
        {
            Code = "51100602", Name = "Mantenimiento equipo de oficina", Nature = AccountNature.Debit, IsMovement = true,
            RequiresThirdParty = true, RequiresCostCenter = true, RequiresCrossDocument = false, RequiresBranch = true, RequiresTaxBase = false,
            CreatedBy = "test",
        };

        var reglas = NotasDeAjuste.ReglasDe(cuenta);

        reglas.Should().Be(new CuentaDeAjusteDto(cuenta.PublicId, "51100602", "Mantenimiento equipo de oficina", RequiresThirdParty: true,
            RequiresCrossDocument: false, RequiresCostCenter: true, Nature: nameof(AccountNature.Debit), RequiresBranch: true, RequiresTaxBase: false));
    }
}
