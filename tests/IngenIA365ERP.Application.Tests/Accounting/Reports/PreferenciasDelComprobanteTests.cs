using IngenIA365ERP.Application.Identity.Profile.Preferencias;
using IngenIA365ERP.Domain.Entities.Admin;

namespace IngenIA365ERP.Application.Tests.Accounting.Reports;

/// <summary>2026-12-21: la vista del comprobante (columnas, detalle y tamaños) se guarda por usuario con listas cerradas.</summary>
public class PreferenciasDelComprobanteTests
{
    [Theory]
    [InlineData(UserSettingKeys.ComprobanteColumnas, "[\"cuenta\",\"tercero\",\"base\"]", true)]
    [InlineData(UserSettingKeys.ComprobanteColumnas, "[\"cuenta\"]", true)]
    [InlineData(UserSettingKeys.ComprobanteColumnas, "[\"debito\"]", false)]
    [InlineData(UserSettingKeys.ComprobanteColumnas, "no es json", false)]
    [InlineData(UserSettingKeys.ComprobanteDetalle, "boton", true)]
    [InlineData(UserSettingKeys.ComprobanteDetalle, "otro", false)]
    [InlineData(UserSettingKeys.ComprobanteAnchoDeCampos, "muy-pequeno", true)]
    [InlineData(UserSettingKeys.ComprobanteTamanoDeLetra, "muy-grande", true)]
    [InlineData(UserSettingKeys.ComprobanteTamanoDeBotones, "grande\" onclick=\"x", false)]
    public void Solo_admite_los_valores_de_su_lista(string clave, string valor, bool valida)
    {
        var r = new SaveMyPreferencesCommandValidator().Validate(new SaveMyPreferencesCommand(new Dictionary<string, string?> { [clave] = valor }));
        Assert.Equal(valida, r.IsValid);
        Assert.Contains(clave, UserSettingKeys.PorTenant);
    }
}
