using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.ElectronicInvoicing.Numeracion;
using IngenIA365ERP.Domain.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// El prefijo de las notas de ajuste al documento soporte de Contabilidad (feature 039, D2): el configurado y los que ya se emitieron, que siguen
/// ocupados aunque el parámetro cambie. (nuevo)
/// </summary>
public sealed class PrefijosDeContabilidad(IApplicationDbContext db, ILectorDeParametros parametros, IDateTimeService reloj) : IPrefijosDeUnModulo
{
    public string Modulo => ParametrosDeFacturasDeServicios.Modulo;

    public async Task<PrefijoDeModulo?> UsoDeAsync(string prefijo, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(prefijo)) return null;
        var vigente = await parametros.LeerComoAsync<string>(Modulo, ParametrosDeFacturasDeServicios.PrefijoDeLaNotaDeAjuste, reloj.HoyLocal, ct: ct);
        var usado = (vigente.IsSuccess && string.Equals(vigente.Value?.Trim(), prefijo, StringComparison.OrdinalIgnoreCase))
            || await db.ElectronicDocuments.AsNoTracking().AnyAsync(d => d.SourceModule == ParametrosDeFacturasDeServicios.Modulo && d.Prefix == prefijo
                && d.Kind == ElectronicDocumentKind.SupportDocumentAdjustmentNote, ct);
        return usado ? new PrefijoDeModulo(prefijo, "las notas de ajuste al documento soporte de Contabilidad") : null;
    }
}
