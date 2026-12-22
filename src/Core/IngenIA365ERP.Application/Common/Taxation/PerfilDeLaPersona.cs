using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Taxes;

namespace IngenIA365ERP.Application.Common.Taxation;

/// <summary>
/// El perfil tributario de una persona con las marcas de <c>COR_People</c> (feature 012, T172), para el motor tributario. Vivía en el cálculo de
/// Compras; desde la feature 039 lo usan también las facturas de servicios de Contabilidad. (nuevo)
/// </summary>
public static class PerfilDeLaPersona
{
    /// <summary>Sin persona, un perfil vacío.</summary>
    public static PerfilTributario De(Person? persona) => persona is null
        ? new PerfilTributario()
        : new PerfilTributario
        {
            PersonType = persona.PersonType,
            IsVatResponsible = persona.IsVatResponsible,
            IsIncomeTaxFiler = persona.IsIncomeTaxFiler,
            IsLargeContributor = persona.IsLargeContributor,
            IsSelfWithholder = persona.IsSelfWithholder,
            IsSimpleTaxRegime = persona.IsSimpleTaxRegime,
            IsVatWithholdingAgent = persona.IsVatWithholdingAgent,
            WithholdingExempt = persona.WithholdingExempt,
            IcaWithholdingExempt = persona.IcaWithholdingExempt,
            CiiuCode = persona.CiiuCode,
        };
}
