using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Documents;

/// <summary>
/// Escribe el borrador de un comprobante con las líneas digitadas (feature 009, US3): un solo sitio para quien lo digita y para quien lo carga desde un
/// archivo (feature 038). No valida ni guarda: quien llama ya resolvió las referencias y decide cuándo guardar.
/// </summary>
internal static class EscrituraDeBorrador
{
    /// <param name="documento">El borrador que se actualiza, con sus líneas; nulo = uno nuevo.</param>
    public static async Task<AccountingDocument> EscribirAsync(
        IApplicationDbContext db, IDateTimeService clock, ICurrentUserService user, IUserBranchScope scope, AccountingPoster poster,
        AccountingSetup setup, VoucherType tipo, AccountingDocument? documento, DateOnly fecha, string descripcion,
        IReadOnlyList<LineaDeBorradorInput> lineas, LineasDeBorrador.Referencias refs, CancellationToken ct)
    {
        var esApertura = tipo.Usage == VoucherUsage.Opening;
        var ahora = clock.UtcNow;
        var quien = string.IsNullOrWhiteSpace(user.UserName) ? "system" : user.UserName;
        var alcance = await scope.ObtenerAsync(ct);
        var sucursalPropuesta = alcance.SucursalPorDefecto ?? setup.MainBranchId;
        var periodo = esApertura ? null : await db.AccountingPeriods.AsNoTracking().Where(p => !p.IsDeleted && p.StartDate <= fecha && p.EndDate >= fecha).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);

        if (documento is null)
        {
            documento = poster.NuevoBorrador();
        }
        else
        {
            documento.UpdatedAt = ahora;
            documento.UpdatedBy = quien;
        }

        documento.VoucherTypeId = tipo.Id;
        documento.Kind = esApertura ? DocumentKind.Opening : DocumentKind.Regular;
        documento.Date = fecha;
        documento.Description = descripcion.Trim();
        documento.PeriodId = periodo;
        documento.TotalDebit = lineas.Sum(l => l.Debit);
        documento.TotalCredit = lineas.Sum(l => l.Credit);
        // Quien registra es quien lo escribió por última vez: contra esa persona se aplican los cuatro ojos.
        documento.RegisteredByUserId = user.UserId ?? 0;
        documento.RegisteredBy = quien;

        // Líneas por número: se actualizan las que siguen, se agregan las nuevas y las sobrantes se
        // marcan eliminadas (nunca Remove: lo vigila PrincipioXI_ContableImmutable).
        var vivas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        for (var i = 0; i < lineas.Count; i++)
        {
            var entrada = lineas[i];
            var cuenta = refs.Cuentas[entrada.AccountCode.Trim()];
            var linea = i < vivas.Count ? vivas[i] : null;
            if (linea is null)
            {
                linea = poster.NuevaLineaDeBorrador();
                documento.Lines.Add(linea);
            }
            else
            {
                linea.UpdatedAt = ahora;
                linea.UpdatedBy = quien;
            }
            linea.LineNumber = i + 1;
            linea.AccountId = cuenta.Id;
            // Sin sucursal digitada queda la propuesta; «exige sucursal» se revisa al validar (regla 7).
            linea.BranchId = refs.Sucursal(entrada.BranchPublicId) ?? sucursalPropuesta;
            linea.CostCenterId = refs.Centro(entrada.CostCenterPublicId);
            linea.PersonId = refs.Tercero(entrada.PersonPublicId);
            linea.CrossDocumentTypeId = null;
            linea.CrossDocumentNumber = string.IsNullOrWhiteSpace(entrada.CrossDocumentNumber) ? null : entrada.CrossDocumentNumber.Trim();
            linea.Debit = entrada.Debit;
            linea.Credit = entrada.Credit;
            linea.Description = string.IsNullOrWhiteSpace(entrada.Detail) ? null : entrada.Detail.Trim();
            linea.TaxBase = entrada.TaxBase;
            linea.Date = fecha;
            linea.IsPosted = false;
        }
        for (var i = lineas.Count; i < vivas.Count; i++)
        {
            vivas[i].IsDeleted = true;
            vivas[i].DeletedAt = ahora;
            vivas[i].UpdatedAt = ahora;
            vivas[i].UpdatedBy = quien;
        }

        // El tipo de documento cruce se guarda por Id; los que no existen ya vienen señalados en la validación.
        var codigosDeCruce = lineas.Where(l => !string.IsNullOrWhiteSpace(l.CrossDocumentType)).Select(l => l.CrossDocumentType!.Trim().ToUpperInvariant()).Distinct().ToList();
        if (codigosDeCruce.Count > 0)
        {
            var tiposDeCruce = await db.CrossDocumentTypes.AsNoTracking().Where(t => !t.IsDeleted && codigosDeCruce.Contains(t.Code)).ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
            var porNumero = documento.Lines.Where(l => !l.IsDeleted).ToDictionary(l => l.LineNumber);
            for (var i = 0; i < lineas.Count; i++)
            {
                var codigo = lineas[i].CrossDocumentType?.Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(codigo) && tiposDeCruce.TryGetValue(codigo, out var tipoId)) porNumero[i + 1].CrossDocumentTypeId = tipoId;
            }
        }
        return documento;
    }
}
