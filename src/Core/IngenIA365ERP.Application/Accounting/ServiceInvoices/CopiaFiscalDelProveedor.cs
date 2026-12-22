using System.Text.Json;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// La copia fiscal del proveedor de un documento soporte (feature 039, D2): se arma de la ficha una vez, con el municipio por nombre, y se guarda; el
/// documento electrónico se reconstruye siempre de lo guardado, así que da los mismos bytes aunque la ficha cambie. (nuevo)
/// </summary>
public static class CopiaFiscalDelProveedor
{
    public static async Task<FotoFiscalDeEntrada> DeLaFichaAsync(IApplicationDbContext db, Person p, DateOnly fecha, int version, CancellationToken ct)
    {
        var juridica = p.PersonType == "02" || !string.IsNullOrWhiteSpace(p.BusinessName);
        var codigo = p.DaneCityCode?.Trim();
        var municipio = string.IsNullOrEmpty(codigo) ? null
            : await db.Cities.AsNoTracking().Where(c => c.DaneCode == codigo).OrderBy(c => c.Name).Select(c => new { c.Name, Departamento = c.Department.Name }).FirstOrDefaultAsync(ct);
        return new FotoFiscalDeEntrada
        {
            Version = version,
            OrganizationType = juridica ? "1" : "2",
            IdTypeCode = CatalogoDian.Embebido.TipoDeIdentificacionDe(p.IdType, fecha) ?? string.Empty,
            TaxId = p.TaxId,
            CheckDigit = p.TaxIdCheckDigit,
            LegalName = ConstructorDeFactura.NombreDe(p),
            FirstName = juridica ? null : p.FirstName,
            LastName = juridica ? null : p.LastName,
            Address = p.Address,
            MunicipalityDaneCode = codigo,
            CityName = municipio?.Name,
            DepartmentName = municipio?.Departamento,
            Email = p.Email,
            Phone = p.Mobile ?? p.Phone1,
            IsVatResponsible = p.IsVatResponsible,
            IsLargeContributor = p.IsLargeContributor,
            IsSelfWithholder = p.IsSelfWithholder,
            IsVatWithholdingAgent = p.IsVatWithholdingAgent,
            IsSimpleTaxRegime = p.IsSimpleTaxRegime,
            CiiuCode = p.CiiuCode,
        };
    }

    public static ServiceInvoicePartySnapshot Guardar(int facturaId, FotoFiscalDeEntrada foto, string? motivo, DateTime ahora, string quien) => new()
    {
        ServiceInvoiceId = facturaId,
        Version = foto.Version,
        TaxId = foto.TaxId,
        LegalName = foto.LegalName.Length <= 200 ? foto.LegalName : foto.LegalName[..200],
        PartyJson = JsonSerializer.Serialize(foto),
        ChangeReason = motivo is null || motivo.Length <= ServiceInvoicePartySnapshot.LargoDelMotivo ? motivo : motivo[..ServiceInvoicePartySnapshot.LargoDelMotivo],
        CreatedAt = ahora,
        CreatedBy = quien,
    };

    public static FotoFiscalDeEntrada Leer(ServiceInvoicePartySnapshot copia) =>
        JsonSerializer.Deserialize<FotoFiscalDeEntrada>(copia.PartyJson) ?? throw new InvalidOperationException($"La copia fiscal {copia.PublicId} no se puede leer.");
}
