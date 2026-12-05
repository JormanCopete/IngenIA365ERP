using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Disbursements;

/// <summary>
/// El beneficiario de un giro y su cuenta, tal como se sellan en la orden (I-1, I10), en <b>un solo sitio</b> para el desembolso y el giro nuevo. El beneficiario
/// es el deudor si no viene otro (o viene vacío, para dar sólo la cuenta del deudor); la cuenta, la de la entrada o, en una transferencia que no la trae, la
/// registrada en la persona. Una transferencia sin banco, tipo o número no sale (<c>Lending.Disbursement.BeneficiaryAccountMissing</c>); un pago a tercero lleva
/// la cuenta si la trae (sin ella, Tesorería la resuelve); un cheque nunca lleva cuenta.
/// <para>
/// 2026-12-04 (producción): el giro nuevo tenía su propia copia de esta regla y sólo guardaba la cuenta en una transferencia, así que un pago a tercero girado de
/// nuevo llegaba a Tesorería sin la cuenta que se había escrito. (nuevo)
/// </para>
/// </summary>
public static class BeneficiarioDelGiro
{
    public static async Task<Result<BeneficiarioResuelto>> ResolverAsync(IApplicationDbContext db, DisbursementForm forma, BeneficiaryInput? entrada, Person deudor,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(deudor);
        var persona = deudor;
        if (entrada is { } b && b.PersonPublicId != Guid.Empty && b.PersonPublicId != deudor.PublicId)
        {
            var otra = await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.PublicId == b.PersonPublicId && !p.IsDeleted, ct);
            if (otra is null) return Result.Failure<BeneficiarioResuelto>(new Error(ErroresDeGobierno.CodigoPersonaInexistente, "El beneficiario no existe en el maestro de personas."));
            persona = otra;
        }

        int? bancoId = null;
        string? codigo = null;
        var tipo = BeneficiaryInput.Tipo(entrada?.AccountType);
        var cuenta = string.IsNullOrWhiteSpace(entrada?.AccountNumber) ? null : entrada!.AccountNumber!.Trim();
        if (entrada?.BankPublicId is { } banco)
        {
            var b2 = await db.Banks.AsNoTracking().Where(x => x.PublicId == banco && !x.IsDeleted).Select(x => new { x.Id, x.TransferCode }).FirstOrDefaultAsync(ct);
            bancoId = b2?.Id;
            codigo = b2?.TransferCode;
        }
        else if (persona.SupplierBankCode is { Length: > 0 } propio && forma == DisbursementForm.Transfer)
        {
            var b2 = await db.Banks.AsNoTracking().Where(x => !x.IsDeleted && (x.TransferCode == propio || x.LegacyCode == propio))
                .Select(x => new { x.Id, x.TransferCode }).FirstOrDefaultAsync(ct);
            bancoId = b2?.Id;
            codigo = b2?.TransferCode;
            tipo ??= BeneficiaryInput.Tipo(persona.SupplierBankAccountType);
            cuenta ??= persona.SupplierBankAccountNumber;
        }

        if (forma == DisbursementForm.Transfer && (bancoId is null || tipo is null || string.IsNullOrWhiteSpace(cuenta)))
            return Result.Failure<BeneficiarioResuelto>(ErroresDeDesembolso.SinCuentaDelBeneficiario());
        if (forma == DisbursementForm.Check) (bancoId, codigo, tipo, cuenta) = (null, null, null, null);

        return Result.Success(new BeneficiarioResuelto(persona.Id, persona.PublicId, persona.IdType, persona.TaxId, ReferenciasDeGobierno.Nombre(persona),
            bancoId, codigo, tipo, cuenta));
    }
}
