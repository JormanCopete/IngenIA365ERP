using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Accounting;

// 2026-12-04 (pedido del dueño): la diferencia de arqueo de un medio bancario (transferencia o consignación) salía sin cuenta bancaria propia en su línea
// BancoRecaudo y Contabilidad la rechazaba con Accounting.OwnBankAccount.NotLinked. La cuenta del medio en la sesión sale de donde la toman sus recibos: la que
// eligió el cajero en los recibos de la sesión con ese medio o, si no hubo, la única habilitada para el medio en la caja (CuentasDeTransferencia). Sin una
// sola cuenta, aprobar la diferencia se rechaza antes de emitir.
public sealed partial class EmisionDeRecaudo
{
    public const string CodigoDiferenciaSinCuentaPropia = "Receipts.Count.OwnBankAccountMissing";
    public const string CodigoDiferenciaConVariasCuentas = "Receipts.Count.OwnBankAccountAmbiguous";

    /// <summary>
    /// La cuenta bancaria propia de un medio en una sesión, para las líneas <c>BancoRecaudo</c> de su arqueo: nula si el medio no entra a una cuenta (efectivo,
    /// tarjeta, cheque…); la de los recibos de la sesión con ese medio si todos usaron la misma; si no hubo recibos, la única habilitada para el medio en la caja.
    /// Falla si no hay ninguna o hay varias.
    /// </summary>
    public async Task<Result<Guid?>> CuentaPropiaDelMedioEnLaSesionAsync(CashSession sesion, int paymentMeansId, CancellationToken ct)
    {
        var medio = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => m.Id == paymentMeansId)
            .Select(m => new { m.PublicId, m.Code, m.Class }).FirstOrDefaultAsync(ct);
        if (medio is null || !CuentasDeTransferencia.EntraAUnaCuenta(medio.Class)) return Result.Success<Guid?>(null);

        var deLosRecibos = await (from rm in db.ReceiptMeans.AsNoTracking()
                                  join r in db.IssuedReceipts.AsNoTracking() on rm.ReceiptId equals r.Id
                                  where r.CashSessionId == sesion.Id && rm.PaymentMeansId == paymentMeansId && rm.OwnBankAccountPublicId != null
                                  select rm.OwnBankAccountPublicId!.Value).Distinct().ToListAsync(ct);
        if (deLosRecibos.Count == 1) return Result.Success<Guid?>(deLosRecibos[0]);
        if (deLosRecibos.Count > 1)
            return Result.Failure<Guid?>(new Error(CodigoDiferenciaConVariasCuentas,
                $"Los recibos de la sesión con {medio.Code} entraron a {deLosRecibos.Count} cuentas bancarias propias distintas y la diferencia del arqueo no se "
                + "puede asignar a una sola: pídale al administrador de Recaudo que la contabilice manualmente."));

        var habilitadas = (await CuentasDeTransferencia.OpcionesAsync(db, sesion, ct))
            .Where(o => o.PaymentMeansPublicId == medio.PublicId).Select(o => o.OwnBankAccountPublicId).Distinct().ToList();
        return habilitadas.Count switch
        {
            1 => Result.Success<Guid?>(habilitadas[0]),
            0 => Result.Failure<Guid?>(new Error(CodigoDiferenciaSinCuentaPropia,
                $"El medio {medio.Code} no tiene una cuenta bancaria propia habilitada en esta caja y la diferencia del arqueo no se puede contabilizar: pídale "
                + "al administrador de Recaudo que habilite la cuenta del medio en la caja y vuelva a intentarlo.")),
            _ => Result.Failure<Guid?>(new Error(CodigoDiferenciaConVariasCuentas,
                $"El medio {medio.Code} tiene {habilitadas.Count} cuentas bancarias propias habilitadas en esta caja y la sesión no tiene recibos que digan a "
                + "cuál va la diferencia del arqueo: deje habilitada una sola o registre el ajuste en Tesorería.")),
        };
    }

    /// <summary>Las dimensiones del medio en la caja de la sesión, con su cuenta bancaria propia si entra a una (falla como <see cref="CuentaPropiaDelMedioEnLaSesionAsync"/>).</summary>
    public async Task<Result<ReceiptsFactDimensionsV1>> DimensionesDelMedioEnLaSesionAsync(CashSession sesion, int paymentMeansId, CancellationToken ct)
    {
        var dim = await DimensionesDeCajaAsync(sesion.CashBoxId, paymentMeansId, ct);
        var cuenta = await CuentaPropiaDelMedioEnLaSesionAsync(sesion, paymentMeansId, ct);
        if (cuenta.IsFailure) return Result.Failure<ReceiptsFactDimensionsV1>(cuenta.Error);
        return Result.Success(cuenta.Value is { } c ? dim with { OwnBankAccountPublicId = c } : dim);
    }
}
