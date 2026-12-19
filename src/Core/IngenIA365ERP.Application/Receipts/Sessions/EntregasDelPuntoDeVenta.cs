using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-01 (pedido del dueño), Caja.PuntoDeVentaEntregaALaCajaPrincipal: en una oficina con caja principal, el efectivo que una caja del punto de venta
// que no está en la caja única retira a la caja fuerte (al cerrar o a mano) lo recibe y lo cuenta la caja principal. Aparece en sus entregas por recibir
// desde el inicio de la vigencia del parámetro en «Sí» hasta el día de su sesión (lo que no recibió un día lo recibe el siguiente) —con los retiros hechos
// después por una caja del punto de venta de ese día o de antes que cerró tarde (2026-12-17)—; al recibirlo entra a
// su caja por lo contado (FromPointOfSaleDelivery) y la contabilidad lleva lo retirado del puente del punto de venta a la caja, con la diferencia al
// cajero del punto de venta o al gasto (Caja.FaltanteDelArqueoSencillo) o a sobrantes. El retiro del punto de venta no cambia: su sesión ya cerró con su
// arqueo. No se devuelve: el dinero ya salió de la caja del punto de venta. (nuevo)
public static class EntregasDelPuntoDeVenta
{
    /// <summary>La oficina y el rango de fechas de los retiros que esta sesión recibe, o nulo si no es la caja principal o el parámetro no rige.</summary>
    public static async Task<(int Oficina, DateOnly Desde, DateOnly Hasta)?> AlcanceAsync(IApplicationDbContext db, ParametrosDeCaja parametros,
        CashSession sesion, CancellationToken ct)
    {
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var boveda = await db.Vaults.AsNoTracking().FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is not { Mode: VaultMode.MainCashBox } || boveda.MainCashBoxId != sesion.CashBoxId) return null;
        var dia = await DestinosDelEfectivo.DiaAsync(db, sesion, ct);
        return await DesdeAsync(parametros, dia, ct) is { } desde ? (oficina, desde, dia) : null;
    }

    /// <summary>
    /// 2026-12-19: desde cuándo una oficina con caja principal recibe los retiros del punto de venta, al día <paramref name="dia"/>, o nulo si no rige.
    /// </summary>
    private static async Task<DateOnly?> DesdeAsync(ParametrosDeCaja parametros, DateOnly dia, CancellationToken ct)
    {
        // 2026-12-04 (fase 2 de las cajas): con Caja.PuntoDeVentaEnRecaudo en «Concentrar» rige como «Sí», desde la vigencia que empiece antes.
        DateOnly?[] desdes =
        [
            await parametros.EnSiDesdeAsync(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEntregaALaCajaPrincipal, dia, ct),
            await PuntoDeVentaEnRecaudo.ConcentraDesdeAsync(parametros, dia, ct),
        ];
        return desdes.Where(d => d is not null).Min();
    }

    /// <summary>Los retiros del punto de venta que la caja principal todavía no recibió (ni se rechazaron, 2026-12-19).</summary>
    public static async Task<IReadOnlyList<RetiroDelPuntoDeVentaDto>> PendientesAsync(IApplicationDbContext db, ISender sender, ParametrosDeCaja parametros,
        CashSession sesion, Guid? uno, CancellationToken ct)
    {
        if (await AlcanceAsync(db, parametros, sesion, ct) is not { } alcance) return [];
        return await SinRecibirAsync(db, sender, alcance.Oficina, alcance.Desde, alcance.Hasta, uno, ct);
    }

    /// <summary>
    /// 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: los retiros del punto de venta por recibir de una oficina con caja principal hasta
    /// <paramref name="dia"/>, sin sesión de la caja principal (los ve el supervisor en Cajas del día). Vacío si la oficina no tiene caja principal o el
    /// parámetro no rige. (nuevo)
    /// </summary>
    public static async Task<IReadOnlyList<RetiroDelPuntoDeVentaDto>> PendientesDeLaOficinaAsync(IApplicationDbContext db, ISender sender,
        ParametrosDeCaja parametros, int oficina, DateOnly dia, Guid? uno, CancellationToken ct)
    {
        var boveda = await db.Vaults.AsNoTracking().FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is not { Mode: VaultMode.MainCashBox }) return [];
        if (await DesdeAsync(parametros, dia, ct) is not { } desde) return [];
        return await SinRecibirAsync(db, sender, oficina, desde, dia, uno, ct);
    }

    private static async Task<IReadOnlyList<RetiroDelPuntoDeVentaDto>> SinRecibirAsync(IApplicationDbContext db, ISender sender, int oficina, DateOnly desde,
        DateOnly hasta, Guid? uno, CancellationToken ct)
    {
        var retiros = await sender.Send(new ListPosWithdrawalsToSafeQuery(oficina, desde, hasta, uno), ct);
        if (retiros.IsFailure || retiros.Value.Count == 0) return [];
        var ids = retiros.Value.Select(r => (Guid?)r.DocumentPublicId).ToList();
        var recibidos = await db.CashMovements.AsNoTracking().Where(m => ids.Contains(m.PosMovementDocumentPublicId))
            .Select(m => m.PosMovementDocumentPublicId).ToListAsync(ct);
        // 2026-12-19: y los rechazados (Caja.RechazoDeEntregasDelPuntoDeVenta): una entrega se recibe o se rechaza, una vez.
        var directos = retiros.Value.Select(r => r.DocumentPublicId).ToList();
        var rechazados = await db.PosDeliveryRejections.AsNoTracking().Where(r => directos.Contains(r.PosMovementDocumentPublicId))
            .Select(r => r.PosMovementDocumentPublicId).ToListAsync(ct);
        return retiros.Value.Where(r => !recibidos.Contains(r.DocumentPublicId) && !rechazados.Contains(r.DocumentPublicId)).ToList();
    }

    public static string Rotulo(RetiroDelPuntoDeVentaDto r) => $"{r.CashRegisterCode} · {r.PointOfSaleName} · {r.CashierName}";

    public static EntregaPorRecibirDto Dto(RetiroDelPuntoDeVentaDto r) =>
        new(r.DocumentPublicId, r.Number, true, Rotulo(r), r.Amount,
            // 2026-12-07: con los billetes que contó el punto de venta, como la entrega entre cajas de Recaudo: la cajera principal corrige lo distinto.
            (r.Denominations ?? []).Select(b => new DenominacionDeEntregaDto(b.DenominationPublicId, b.Quantity == 0 ? 0m : b.Amount / b.Quantity, b.Quantity, b.Amount))
                .ToList(),
            r.ToVault ? "Retiro de cierre del punto de venta, para la caja fuerte"
                : r.ClosingWithdrawal ? "Retiro de cierre del punto de venta" : "Retiro a la caja fuerte",
            r.ConfirmedAt, FromPointOfSale: true, FromClosing: r.ClosingWithdrawal, ToVault: r.ToVault);

    /// <summary>
    /// 2026-12-03 (pedido del dueño): el motivo que impide cerrar a la caja principal mientras tenga retiros del punto de venta por recibir, o nulo. Lo que el
    /// punto de venta retire después de que la principal cerró lo recibe su sesión del día siguiente.
    /// </summary>
    public static async Task<string?> BloqueoDelCierreAsync(IApplicationDbContext db, ISender sender, ParametrosDeCaja parametros, CashSession sesion,
        CancellationToken ct)
    {
        // 2026-12-04 (fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo en «Concentrar»): la caja principal cierra de última, cuando ya no queda abierta
        // ninguna caja suelta del punto de venta de su oficina (lo que esas cajas entregan al cerrar lo recibe ella).
        if (await SueltasAbiertasAsync(db, sender, parametros, sesion, ct) is { Count: > 0 } abiertas)
            return $"La caja principal cierra de última: siguen abiertas {abiertas.Count} caja(s) del punto de venta de la oficina "
                   + $"({string.Join(", ", abiertas.Select(a => $"{a.CashRegisterCode} · {a.PointOfSaleName} · {a.CashierName}"))}). Ciérrelas primero "
                   + "entregando el efectivo a la caja principal y recíbalo contándolo.";
        var pendientes = await PendientesAsync(db, sender, parametros, sesion, null, ct);
        if (pendientes.Count == 0) return null;
        return $"La caja no cierra: tiene {pendientes.Count} entrega(s) del punto de venta por recibir por {pendientes.Sum(p => p.Amount):N0} "
               + $"({string.Join(", ", pendientes.Select(Rotulo).Distinct())}): recíbalas contando el efectivo.";
    }

    /// <summary>
    /// 2026-12-04: las cajas sueltas (fuera de la caja única) del punto de venta de la oficina que siguen abiertas, si <paramref name="sesion"/> es la de la
    /// caja principal y la oficina concentra el efectivo del punto de venta («Concentrar»). Vacío en cualquier otro caso. (nuevo)
    /// </summary>
    public static async Task<IReadOnlyList<CajaDelPuntoDeVentaParaRecaudoDto>> SueltasAbiertasAsync(IApplicationDbContext db, ISender sender,
        ParametrosDeCaja parametros, CashSession sesion, CancellationToken ct)
    {
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var dia = await DestinosDelEfectivo.DiaAsync(db, sesion, ct);
        if (!await PuntoDeVentaEnRecaudo.OficinaConcentraAsync(db, parametros, oficina, dia, ct)) return [];
        var principal = await db.Vaults.AsNoTracking().Where(v => v.BranchId == oficina).Select(v => v.MainCashBoxId).FirstOrDefaultAsync(ct);
        if (principal != sesion.CashBoxId) return [];
        var delPunto = await sender.Send(new ListPosSessionsForReceiptsQuery([oficina], dia), ct);
        return delPunto.IsFailure ? [] : delPunto.Value.Where(c => c.Open && c.LinkedSessionPublicId is null && c.BranchId == oficina
                                                                  // 2026-12-17: las que abrieron después del día de esta sesión no la detienen; son de la siguiente.
                                                                  && c.OperatingDate <= dia).ToList();
    }

    /// <summary>La recepción, contada, de un retiro del punto de venta en la sesión de la caja principal.</summary>
    internal static async Task<Result<CashMovementDto>> RecibirAsync(IApplicationDbContext db, ISender sender, ParametrosDeCaja parametros,
        ICerrojoDeRecaudo cerrojo, NumeradorDeRecaudo numerador, SegregacionDeRecaudo segregacion, EmisionDeRecaudo emision, IDateTimeService reloj,
        CashSession sesion, Guid retiroPublicId, IReadOnlyList<DenominacionContadaDto> contadas, string? motivo, int usuario, CancellationToken ct,
        decimal? total = null)
    {
        var retiro = (await PendientesAsync(db, sender, parametros, sesion, retiroPublicId, ct)).FirstOrDefault();
        if (retiro is null) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.NoEncontrado("La entrega a esta caja"));
        if (await segregacion.ImpideAsync(usuario, retiro.CashierUserId, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("La entrega la confirma quien la recibe, no quien la entregó."));
        if (ValoresSelladosDeLaSesion.De(sesion).CashMeansId is not { } efectivo)
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("La caja que recibe no tiene efectivo sellado."));
        var denominaciones = await SesionesDeCaja.DenominacionesAsync(db, contadas, ct);
        if (denominaciones.IsFailure) return Result.Failure<CashMovementDto>(denominaciones.Error);
        var valor = denominaciones.Value.Sum(d => d.Valor);
        // 2026-12-03: también con un solo valor, salvo que la cooperativa exija contar por denominaciones.
        if (denominaciones.Value.Count == 0 && total is > 0m)
        {
            // Lo que va para la caja fuerte pasa a ella con los mismos billetes: la caja fuerte lleva su saldo por denominación.
            if (retiro.ToVault)
                return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(
                    "Esta entrega va para la caja fuerte, que lleva su saldo por billetes: cuéntela billete por billete."));
            if (await FormaDeConteoDelEfectivo.ExigeDenominacionesAsync(parametros, reloj.HoyLocal, ct))
                return Result.Failure<CashMovementDto>(ErroresDeRecaudo.ConteoPorDenominaciones());
            valor = total.Value;
        }
        if (valor <= 0m) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("Cuente lo que recibe."));
        if (valor != retiro.Amount && string.IsNullOrWhiteSpace(motivo))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(
                $"Contó {valor:N0} y el punto de venta retiró {retiro.Amount:N0}: escriba el motivo de la diferencia."));
        var hoy = reloj.HoyLocal;

        // 2026-12-03: lo que el cajero del punto de venta mandó a la caja fuerte entra a esta caja por lo contado y pasa a la caja fuerte con los mismos
        // billetes, con las reglas del retiro a la caja fuerte de la pantalla (la principal siempre la usa; el custodio, si lo pide).
        Domain.Entities.Receipts.Vaults.Vault? boveda = null;
        int? segundo = null;
        if (retiro.ToVault)
        {
            var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
            boveda = await db.Vaults.FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
            if (boveda is null) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(DestinosDelEfectivo.SinBoveda));
            if (boveda.Status != ReceiptsCatalogStatus.Active) return Result.Failure<CashMovementDto>(ErroresDeRecaudo.BovedaInactiva());
            var estricta = ValoresSelladosDeLaSesion.De(sesion).DoubleCustody && await ArqueoEstricto.EsAsync(parametros, hoy, ct);
            var custodia = !estricta && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaBovedaConCustodio, hoy, ct)
                ? await DestinosDelEfectivo.CustodioAsync(db, segregacion, boveda, usuario, null, hoy, ct)
                : await Vaults.MovimientosDeBoveda.SegundoCustodioAsync(db, segregacion, boveda, usuario, null, estricta, hoy, ct);
            if (custodia.IsFailure)
                return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido(
                    "Esta entrega va para la caja fuerte y usted no es su custodio: la recibe un custodio de la caja fuerte. " + custodia.Error.Message));
            segundo = custodia.Value;
        }

        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        if (boveda is not null) await cerrojo.BloquearAsync(NivelDeRecaudo.Boveda, TablasDeRecaudo.Bovedas, [boveda.Id], ct: ct);
        if (await db.CashMovements.AnyAsync(m => m.PosMovementDocumentPublicId == retiro.DocumentPublicId, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("Ese retiro del punto de venta ya se recibió."));
        if (await db.PosDeliveryRejections.AnyAsync(r => r.PosMovementDocumentPublicId == retiro.DocumentPublicId, ct))
            return Result.Failure<CashMovementDto>(ErroresDeRecaudo.MovimientoInvalido("Ese retiro del punto de venta se rechazó: ya no se recibe."));

        var (_, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashMovement, punto, ct);
        var texto = $"Recibido de {Rotulo(retiro)} ({retiro.Number})" + (string.IsNullOrWhiteSpace(motivo) ? string.Empty : $": {motivo.Trim()}");
        var movimiento = new CashMovement
        {
            DocumentTypeId = tipo.Id,
            Kind = CashMovementKindR.FromPointOfSaleDelivery,
            CashSessionId = sesion.Id,
            PosMovementDocumentPublicId = retiro.DocumentPublicId,
            FromMeansId = efectivo,
            Amount = valor,
            Reason = texto.Length > 500 ? texto[..500] : texto,
            MovedAt = reloj.UtcNow,
            RegisteredByUserId = usuario,
        };
        await numerador.NumerarAsync(movimiento, tipo.Code, prefijo, ct);
        db.CashMovements.Add(movimiento);
        await db.SaveChangesAsync(ct);
        foreach (var (d, cantidad, monto) in denominaciones.Value)
            db.CashMovementDenominations.Add(new CashMovementDenomination { CashMovementId = movimiento.Id, CashDenominationId = d.Id, Quantity = cantidad, Amount = monto });
        await emision.RecepcionDelPuntoDeVentaAsync(movimiento, sesion, retiro.Amount, retiro.CashierUserId,
            await FaltanteDelArqueoSencillo.AlCajeroAsync(parametros, hoy, ct), hoy, tipo.Code, ct);
        await db.SaveChangesAsync(ct);
        if (boveda is not null)
        {
            var llevado = await RegistroDeMovimientoDeEfectivo.RegistrarAsync(db, numerador, emision, reloj, sesion, CashMovementKindR.WithdrawToVault, porRecibir: false,
                null, boveda, segundo, efectivo, denominaciones.Value, valor, $"Entrega del punto de venta para la caja fuerte ({retiro.Number})", null, usuario, ct);
            if (llevado.IsFailure) return Result.Failure<CashMovementDto>(llevado.Error);
        }
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(await MovimientosDeCaja.DtoAsync(db, movimiento, ct));
    }
}
