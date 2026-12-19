using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Accounting;

// Feature 015, US2 (T0091; contracts/contabilidad.md §3): los cinco hechos de la caja, todos en línea, del tipo de comprobante sugerido MC (§8).
public sealed partial class EmisionDeRecaudo
{
    public const string ClaseMovimientoDeCaja = "CashMovement";
    public const string ClaseMovimientoDeBoveda = "VaultMovement";
    public const string ClaseArqueo = "CashCount";
    public const string ClaseAjuste = "CashSessionAdjustment";
    public const string ClaseSobrante = "CashSurplus";

    /// <summary>2026-12-19: el rechazo de una entrega del punto de venta a cargo del cajero (<c>RCD_PosDeliveryRejections</c>), sin numeración propia.</summary>
    public const string ClaseRechazoDeEntrega = "PosDeliveryRejection";
    public const string TipoRechazoDeEntrega = "RCH";

    /// <summary>Tipos de origen del arqueo y del sobrante, que no tienen numeración propia (el emisor exige un tipo en todo origen <c>Document</c>; DT §2.7).</summary>
    public const string TipoArqueo = "ARQ";
    public const string TipoSobrante = "SOB";

    /// <summary>
    /// <c>MovimientoDeCajaRegistrado</c> de un movimiento de caja: abastecer (<c>Caja</c> ← <c>Boveda</c>), retirar a bóveda (<c>Boveda</c> ← <c>Caja</c>) o
    /// trasladar entre cajas (la de destino ← la de origen). La apertura y la custodia no emiten aquí (la custodia es de la fase 6). Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> MovimientoDeCajaAsync(CashMovement movimiento, CashSession sesion, CashSession? contraparte, Vault? boveda,
        DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var caja = await DimensionesDeCajaAsync(sesion.CashBoxId, movimiento.FromMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        IReadOnlyList<FactLineV1> lineas = movimiento.Kind switch
        {
            CashMovementKindR.SupplyFromVault =>
            [
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, caja),
                Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Credito, movimiento.Amount, await DimensionesDeOficinaAsync(boveda!.BranchId, ct)),
            ],
            CashMovementKindR.WithdrawToVault =>
            [
                Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Debito, movimiento.Amount, await DimensionesDeOficinaAsync(boveda!.BranchId, ct)),
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, movimiento.Amount, caja),
            ],
            // 2026-12-01: la recepción de una entrega emite como el traslado, desde la caja que recibe (sesion) y por lo que contó.
            CashMovementKindR.DeliveryReceived =>
            [
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, caja),
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, movimiento.Amount, await DimensionesDeCajaAsync(contraparte!.CashBoxId, movimiento.FromMeansId, ct)),
            ],
            CashMovementKindR.TransferBetweenBoxes =>
            [
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, await DimensionesDeCajaAsync(contraparte!.CashBoxId, movimiento.FromMeansId, ct)),
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, movimiento.Amount, caja),
            ],
            // 2026-11-23, caja única: el efectivo del punto de venta vinculado entra a la caja; la contrapartida es el puente (la misma cuenta que la caja
            // fuerte de Comercial, a donde el punto de venta lo retiró al cerrar).
            CashMovementKindR.FromPointOfSale =>
            [
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, caja),
                Linea(RolesDeRecaudo.PuenteDelPuntoDeVenta, RolesDeRecaudo.Credito, movimiento.Amount, await DimensionesDeOficinaAsync(oficinaId, ct)),
            ],
            // 2026-12-05: el traspaso inverso a la caja unida del punto de venta, el espejo del anterior (el punto de venta lo recibe de la caja fuerte).
            CashMovementKindR.ToPointOfSale =>
            [
                Linea(RolesDeRecaudo.PuenteDelPuntoDeVenta, RolesDeRecaudo.Debito, movimiento.Amount, await DimensionesDeOficinaAsync(oficinaId, ct)),
                Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, movimiento.Amount, caja),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(movimiento), movimiento.Kind, "Ese movimiento no emite MovimientoDeCajaRegistrado."),
        };
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            Kind = movimiento.Kind.ToString(),
            SessionPublicId = sesion.PublicId,
            CounterpartSessionPublicId = contraparte?.PublicId,
            VaultPublicId = boveda?.PublicId,
            Amount = movimiento.Amount,
            OperationDate = fecha,
            Reason = movimiento.Reason,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeCaja, codigoDelTipo, movimiento.Number, fecha, oficinaId, null, ct);
    }

    /// <summary>
    /// 2026-12-01: <c>MovimientoDeCajaRegistrado</c> de lo que la caja principal recibió de un retiro del punto de venta: <c>Caja</c> por lo contado contra
    /// <c>PuenteDelPuntoDeVenta</c> por lo retirado (la caja fuerte de Comercial, a donde el punto de venta lo llevó). Si contó menos, la diferencia va a
    /// <c>CuentaPorCobrarCajero</c> (tercero el cajero del punto de venta) o a <c>GastoFaltante</c>; si contó más, a <c>SobrantesDeCaja</c>. Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> RecepcionDelPuntoDeVentaAsync(CashMovement movimiento, CashSession sesion, decimal retirado, int cajeroDelPuntoUserId,
        bool faltanteAlCajero, DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var caja = await DimensionesDeCajaAsync(sesion.CashBoxId, movimiento.FromMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        var oficina = await DimensionesDeOficinaAsync(oficinaId, ct);
        var cajero = await PersonaDelCajeroAsync(cajeroDelPuntoUserId, ct);
        var lineas = new List<FactLineV1>();
        if (movimiento.Amount > 0m) lineas.Add(Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, caja));
        var diferencia = retirado - movimiento.Amount;
        if (diferencia > 0m)
            lineas.Add(faltanteAlCajero
                ? Linea(RolesDeRecaudo.CuentaPorCobrarCajero, RolesDeRecaudo.Debito, diferencia, oficina, cajero)
                : Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, diferencia, oficina));
        lineas.Add(Linea(RolesDeRecaudo.PuenteDelPuntoDeVenta, RolesDeRecaudo.Credito, retirado, oficina));
        if (diferencia < 0m) lineas.Add(Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Credito, -diferencia, oficina, cajero));
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            Kind = movimiento.Kind.ToString(),
            SessionPublicId = sesion.PublicId,
            Amount = movimiento.Amount,
            OperationDate = fecha,
            Reason = movimiento.Reason,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeCaja, codigoDelTipo, movimiento.Number, fecha, oficinaId, cajero, ct);
    }

    /// <summary>
    /// 2026-12-03: <c>MovimientoDeCajaRegistrado</c> de la recepción de la entrega con que una caja cerró (<see cref="Sessions.SalidaDelEfectivoAlCerrar"/>):
    /// la caja que recibe (<paramref name="sesion"/>) por lo que contó contra la caja que cerró (<paramref name="origen"/>) por lo que entregó, porque ésta ya
    /// cerró con su arqueo y la diferencia no vuelve a ella. Si se contó menos, la diferencia va a <c>CuentaPorCobrarCajero</c> (tercero el cajero que
    /// entregó) o a <c>GastoFaltante</c>; si se contó más, a <c>SobrantesDeCaja</c>. Sin guardar. (nuevo)
    /// </summary>
    public async Task<IntegrationMessage> RecepcionDeEntregaDeCierreAsync(CashMovement movimiento, CashSession sesion, CashSession origen, decimal entregado,
        bool faltanteAlCajero, DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var caja = await DimensionesDeCajaAsync(sesion.CashBoxId, movimiento.FromMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        var oficina = await DimensionesDeOficinaAsync(oficinaId, ct);
        var cajero = await PersonaDelCajeroAsync(origen.CashierUserId, ct);
        var lineas = new List<FactLineV1>();
        if (movimiento.Amount > 0m) lineas.Add(Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Debito, movimiento.Amount, caja));
        var diferencia = entregado - movimiento.Amount;
        if (diferencia > 0m)
            lineas.Add(faltanteAlCajero
                ? Linea(RolesDeRecaudo.CuentaPorCobrarCajero, RolesDeRecaudo.Debito, diferencia, oficina, cajero)
                : Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, diferencia, oficina));
        lineas.Add(Linea(RolesDeRecaudo.Caja, RolesDeRecaudo.Credito, entregado, await DimensionesDeCajaAsync(origen.CashBoxId, movimiento.FromMeansId, ct)));
        if (diferencia < 0m) lineas.Add(Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Credito, -diferencia, oficina, cajero));
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            Kind = movimiento.Kind.ToString(),
            SessionPublicId = sesion.PublicId,
            CounterpartSessionPublicId = origen.PublicId,
            Amount = movimiento.Amount,
            OperationDate = fecha,
            Reason = movimiento.Reason,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeCaja, codigoDelTipo, movimiento.Number, fecha, oficinaId, cajero, ct);
    }

    /// <summary>
    /// <c>MovimientoDeCajaRegistrado</c> de un movimiento de bóveda sin caja par: la remesa que sale (<c>EfectivoEnTransito</c> ← <c>Boveda</c>, que en
    /// contabilidad.md §3 es <c>RemesaDespachada</c> y llega con la remesa) no emite aquí; sí lo hace la entrada de una remesa devuelta. El conteo y el
    /// billete retenido no mueven dinero entre cuentas y no emiten. Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> MovimientoDeBovedaAsync(VaultMovement movimiento, Vault boveda, DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var oficina = await DimensionesDeOficinaAsync(boveda.BranchId, ct);
        var valor = Math.Abs(movimiento.Amount);
        IReadOnlyList<FactLineV1> lineas = movimiento.Amount >= 0m
            ? [Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Debito, valor, oficina), Linea(RolesDeRecaudo.EfectivoEnTransito, RolesDeRecaudo.Credito, valor, oficina)]
            : [Linea(RolesDeRecaudo.EfectivoEnTransito, RolesDeRecaudo.Debito, valor, oficina), Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Credito, valor, oficina)];
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            Kind = movimiento.Kind.ToString(),
            VaultPublicId = boveda.PublicId,
            Amount = valor,
            OperationDate = fecha,
            Reason = movimiento.Reason ?? string.Empty,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeBoveda, codigoDelTipo, movimiento.Number, fecha, boveda.BranchId, null, ct);
    }

    /// <summary>
    /// Feature 015, US19 (T0228): <c>RemesaDespachada</c> (RMD), la remesa de la bóveda al banco: débito <c>EfectivoEnTransito</c>, crédito <c>Boveda</c>, con la remesa de
    /// Tesorería en el contenido. Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> RemesaDespachadaAsync(VaultMovement movimiento, Vault boveda, Guid remesa, string numeroDeRemesa, Guid cuenta, DateOnly fecha,
        string codigoDelTipo, CancellationToken ct)
    {
        var oficina = await DimensionesDeOficinaAsync(boveda.BranchId, ct);
        var valor = Math.Abs(movimiento.Amount);
        var contenido = new RemesaDespachadaV1
        {
            MovementPublicId = movimiento.PublicId, Number = movimiento.Number, VaultPublicId = boveda.PublicId, RemittancePublicId = remesa, RemittanceNumber = numeroDeRemesa,
            OwnBankAccountPublicId = cuenta, Amount = valor, BagSeal = movimiento.BagSeal, DispatchedOn = fecha, RegisteredBy = await UsuarioAsync(ct),
            Lines =
            [
                Linea(RolesDeRecaudo.EfectivoEnTransito, RolesDeRecaudo.Debito, valor, oficina, cruce: numeroDeRemesa),
                Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Credito, valor, oficina, cruce: numeroDeRemesa),
            ],
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeBoveda, codigoDelTipo, movimiento.Number, fecha, boveda.BranchId, null, ct);
    }

    /// <summary><c>MedioReclasificado</c>: rol del medio de destino ← rol del medio de origen; el recibo no se toca (US2-7). Sin guardar.</summary>
    public async Task<IntegrationMessage> MedioReclasificadoAsync(CashMovement movimiento, CashSession sesion, Guid? recibo, DateOnly fecha, string codigoDelTipo,
        CancellationToken ct)
    {
        var origen = await DimensionesDeCajaAsync(sesion.CashBoxId, movimiento.FromMeansId, ct);
        var destino = await DimensionesDeCajaAsync(sesion.CashBoxId, movimiento.ToMeansId, ct);
        var contenido = new MedioReclasificadoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            SessionPublicId = sesion.PublicId,
            ReceiptPublicId = recibo,
            FromMeansCode = origen.MeansCode ?? string.Empty,
            ToMeansCode = destino.MeansCode ?? string.Empty,
            Amount = movimiento.Amount,
            OperationDate = fecha,
            Reason = movimiento.Reason,
            ApprovalRequestPublicId = movimiento.ApprovalRequestPublicId,
            RegisteredBy = await UsuarioAsync(ct),
            Lines =
            [
                Linea(RolDelMedio((PaymentMeansClass)(destino.MeansClass ?? 99)), RolesDeRecaudo.Debito, movimiento.Amount, destino),
                Linea(RolDelMedio((PaymentMeansClass)(origen.MeansClass ?? 99)), RolesDeRecaudo.Credito, movimiento.Amount, origen),
            ],
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeCaja, codigoDelTipo, movimiento.Number, fecha,
            await OficinaDeLaCajaAsync(sesion.CashBoxId, ct), null, ct);
    }

    /// <summary>
    /// <c>DiferenciaDeArqueoAprobada</c> de una línea con diferencia: faltante a <c>CuentaPorCobrarCajero</c> (tercero el cajero) o <c>GastoFaltante</c> contra
    /// el rol del medio; sobrante del rol del medio a <c>SobrantesDeCaja</c>, con el cajero como tercero (2026-11-28: la cuenta puede ser por pagar al
    /// cajero). Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> DiferenciaDeArqueoAsync(CashCountLine linea, CashSession sesion, Guid? cajeroPersonaPublicId, int aprobadorUserId,
        DateOnly fecha, CancellationToken ct)
    {
        var medio = await DimensionesDeCajaAsync(sesion.CashBoxId, linea.PaymentMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        var lineas = await LineasDeDiferenciaAsync(linea, sesion, cajeroPersonaPublicId, ct);
        var contenido = new DiferenciaDeArqueoDeRecaudoAprobadaV1
        {
            CountLinePublicId = linea.PublicId,
            SessionPublicId = sesion.PublicId,
            MeansCode = medio.MeansCode ?? string.Empty,
            Expected = linea.Expected,
            Counted = linea.Counted,
            Difference = linea.Difference,
            Treatment = linea.Treatment.ToString(),
            CashierPersonPublicId = cajeroPersonaPublicId,
            OperationDate = fecha,
            Reason = linea.Reason,
            ApprovalRequestPublicId = linea.ApprovalRequestPublicId,
            ApprovedBy = await UsuarioAsync(aprobadorUserId, ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, linea.PublicId, ClaseArqueo, TipoArqueo, sesion.PublicId.ToString("N")[..12], fecha, oficinaId, cajeroPersonaPublicId, ct);
    }

    /// <summary>
    /// Las líneas contables del efecto de una diferencia de arqueo según su tratamiento: el faltante a <c>CuentaPorCobrarCajero</c> (tercero el cajero) o a
    /// <c>GastoFaltante</c> contra el rol del medio; el sobrante del rol del medio a <c>SobrantesDeCaja</c> con el cajero como tercero. 2026-12-04: aparte,
    /// para que la corrección del arqueo por el cajero las netee con el espejo del efecto anterior en un solo hecho.
    /// </summary>
    public async Task<IReadOnlyList<FactLineV1>> LineasDeDiferenciaAsync(CashCountLine linea, CashSession sesion, Guid? cajeroPersonaPublicId, CancellationToken ct)
    {
        // 2026-12-04: la línea BancoRecaudo de un medio bancario lleva la cuenta propia del medio en la sesión. Quien aprueba la diferencia ya lo comprobó
        // (ArqueosDeSesion.ComprobarCuentaDelMedioAsync); si aquí falta, no se emite un hecho que Contabilidad rechazaría.
        var conCuenta = await DimensionesDelMedioEnLaSesionAsync(sesion, linea.PaymentMeansId, ct);
        if (conCuenta.IsFailure) throw new InvalidOperationException(conCuenta.Error.Message);
        var medio = conCuenta.Value;
        var oficina = await DimensionesDeOficinaAsync(await OficinaDeLaCajaAsync(sesion.CashBoxId, ct), ct);
        var rolDelMedio = RolDelMedio((PaymentMeansClass)(medio.MeansClass ?? 99));
        var valor = Math.Abs(linea.Difference);
        return linea.Treatment switch
        {
            CountTreatment.CashierReceivable =>
                [Linea(RolesDeRecaudo.CuentaPorCobrarCajero, RolesDeRecaudo.Debito, valor, oficina, cajeroPersonaPublicId), Linea(rolDelMedio, RolesDeRecaudo.Credito, valor, medio)],
            CountTreatment.Expense =>
                [Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, valor, oficina), Linea(rolDelMedio, RolesDeRecaudo.Credito, valor, medio)],
            CountTreatment.Surplus =>
                [Linea(rolDelMedio, RolesDeRecaudo.Debito, valor, medio), Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Credito, valor, oficina, cajeroPersonaPublicId)],
            _ => throw new ArgumentOutOfRangeException(nameof(linea), linea.Treatment, "Una línea sin diferencia no emite."),
        };
    }

    /// <summary>
    /// 2026-12-04, <c>Caja.CorreccionDelCuadre</c>: las líneas contables que hoy rigen por las diferencias de arqueo de un medio de la sesión, sumadas: las
    /// <c>DiferenciaDeArqueoAprobada</c> de las líneas de sus arqueos de cierre (también los reemplazados) y los <c>AjusteDeSesionRegistrado</c> de las
    /// correcciones del cajero y los reversos de reapertura. Leídas de los hechos emitidos, así respetan el tratamiento que se eligió al aprobar. Netas.
    /// </summary>
    public async Task<IReadOnlyList<FactLineV1>> EfectoDeLasDiferenciasAsync(CashSession sesion, int medioId, CancellationToken ct)
    {
        var lineasDeArqueo = await (from l in db.ReceiptsCashCountLines.AsNoTracking()
                                    join c in db.ReceiptsCashCounts.AsNoTracking() on l.CashCountId equals c.Id
                                    where c.CashSessionId == sesion.Id && c.Kind != CashCountKind.Surprise && l.PaymentMeansId == medioId
                                    select l.PublicId).ToListAsync(ct);
        var ajustes = await db.CashSessionAdjustments.AsNoTracking()
            .Where(a => a.CashSessionId == sesion.Id && a.PaymentMeansId == medioId
                        && (a.Kind == SessionAdjustmentKind.CashierCountCorrection || a.Kind == SessionAdjustmentKind.ReopeningReversal))
            .Select(a => a.PublicId).ToListAsync(ct);
        var cargas = await db.IntegrationMessages.AsNoTracking()
            .Where(m => (m.Type == DiferenciaDeArqueoDeRecaudoAprobadaV1.Type && lineasDeArqueo.Contains(m.OriginPublicId))
                        || (m.Type == AjusteDeSesionRegistradoV1.Type && ajustes.Contains(m.OriginPublicId)))
            .Select(m => m.PayloadJson).ToListAsync(ct);
        return Netear(cargas.SelectMany(LineasDelHecho));
    }

    private static readonly System.Text.Json.JsonSerializerOptions LecturaDeHechos = new(System.Text.Json.JsonSerializerDefaults.Web);

    private sealed record ConLineas(List<FactLineV1>? Lines);

    /// <summary>Las líneas del contenido de un hecho de Recaudo.</summary>
    internal static IReadOnlyList<FactLineV1> LineasDelHecho(string payloadJson) =>
        System.Text.Json.JsonSerializer.Deserialize<ConLineas>(payloadJson, LecturaDeHechos)?.Lines ?? [];

    /// <summary>Las mismas líneas con el lado contrario (el reverso exacto).</summary>
    public static IReadOnlyList<FactLineV1> Espejo(IEnumerable<FactLineV1> lineas) =>
        lineas.Select(l => l with { Side = l.Side == RolesDeRecaudo.Debito ? RolesDeRecaudo.Credito : RolesDeRecaudo.Debito }).ToList();

    /// <summary>
    /// Suma las líneas del mismo rol, tercero, cruce y dimensiones (débito positivo, crédito negativo) y deja una por grupo con su saldo, sin las que dan cero:
    /// el espejo del efecto anterior y el efecto nuevo quedan en sólo la diferencia.
    /// </summary>
    public static IReadOnlyList<FactLineV1> Netear(IEnumerable<FactLineV1> lineas) =>
        lineas.GroupBy(l => (l.Role, l.ThirdPartyPersonPublicId, l.CrossDocument, l.Dimensions))
            .Select(g => (Linea: g.First(), Saldo: g.Sum(l => l.Side == RolesDeRecaudo.Debito ? l.Amount : -l.Amount)))
            .Where(x => x.Saldo != 0m)
            .Select(x => x.Linea with
            {
                Side = x.Saldo > 0m ? RolesDeRecaudo.Debito : RolesDeRecaudo.Credito,
                Amount = Math.Abs(x.Saldo),
            })
            .ToList();

    /// <summary>
    /// 2026-12-04, <c>Caja.CorreccionDelCuadre</c>: <c>AjusteDeSesionRegistrado</c> con las líneas ya armadas (netas) de la corrección del cajero o del
    /// reverso de la reapertura. Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> AjusteDeSesionConLineasAsync(CashSessionAdjustment ajuste, CashSession sesion, IReadOnlyList<FactLineV1> lineas,
        DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var medio = await DimensionesDeCajaAsync(sesion.CashBoxId, ajuste.PaymentMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        var contenido = new AjusteDeSesionRegistradoV1
        {
            AdjustmentPublicId = ajuste.PublicId,
            Number = ajuste.Number,
            SessionPublicId = sesion.PublicId,
            Kind = ajuste.Kind.ToString(),
            MeansCode = medio.MeansCode ?? string.Empty,
            Amount = ajuste.Amount,
            OperationDate = fecha,
            Reason = ajuste.Reason,
            ApprovalRequestPublicId = ajuste.ApprovalRequestPublicId,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, ajuste.PublicId, ClaseAjuste, codigoDelTipo, ajuste.Number, fecha, oficinaId, null, ct);
    }

    /// <summary>
    /// <c>AjusteDeSesionRegistrado</c>: un ajuste que sube lo contado lleva el dinero del rol del medio a <c>SobrantesDeCaja</c>; uno que lo baja, de
    /// <c>GastoFaltante</c> al rol del medio. <paramref name="original"/> es el hecho de la diferencia que corrige, si lo hubo. Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> AjusteDeSesionAsync(CashSessionAdjustment ajuste, CashSession sesion, IntegrationMessage? original, DateOnly fecha,
        string codigoDelTipo, CancellationToken ct)
    {
        // 2026-12-04: con la cuenta propia del medio bancario, como la diferencia de arqueo (sin ella, igual que antes).
        var conCuenta = await DimensionesDelMedioEnLaSesionAsync(sesion, ajuste.PaymentMeansId, ct);
        var medio = conCuenta.IsSuccess ? conCuenta.Value : await DimensionesDeCajaAsync(sesion.CashBoxId, ajuste.PaymentMeansId, ct);
        var oficinaId = await OficinaDeLaCajaAsync(sesion.CashBoxId, ct);
        var oficina = await DimensionesDeOficinaAsync(oficinaId, ct);
        var rolDelMedio = RolDelMedio((PaymentMeansClass)(medio.MeansClass ?? 99));
        var valor = Math.Abs(ajuste.Amount);
        // 2026-11-28: el sobrante lleva al cajero como tercero, como el del arqueo.
        var cajero = ajuste.Amount >= 0m ? await PersonaDelCajeroAsync(sesion.CashierUserId, ct) : null;
        IReadOnlyList<FactLineV1> lineas = ajuste.Amount >= 0m
            ? [Linea(rolDelMedio, RolesDeRecaudo.Debito, valor, medio), Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Credito, valor, oficina, cajero)]
            : [Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, valor, oficina), Linea(rolDelMedio, RolesDeRecaudo.Credito, valor, medio)];
        var contenido = new AjusteDeSesionRegistradoV1
        {
            AdjustmentPublicId = ajuste.PublicId,
            Number = ajuste.Number,
            SessionPublicId = sesion.PublicId,
            Kind = ajuste.Kind.ToString(),
            MeansCode = medio.MeansCode ?? string.Empty,
            Amount = ajuste.Amount,
            OperationDate = fecha,
            Reason = ajuste.Reason,
            ApprovalRequestPublicId = ajuste.ApprovalRequestPublicId,
            Original = original is null ? null : new OriginalFactRefV1 { MessageId = original.PublicId, Type = original.Type, OriginPublicId = original.OriginPublicId, Number = original.OriginNumber ?? string.Empty },
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, ajuste.PublicId, ClaseAjuste, codigoDelTipo, ajuste.Number, fecha, oficinaId, null, ct);
    }

    /// <summary>
    /// <c>SobranteLlevadoAIngreso</c>: <c>IngresoSobrantes</c> ← <c>SobrantesDeCaja</c>, este con el cajero de la sesión como tercero, el mismo con que
    /// entró (2026-11-28). Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage> SobranteAIngresoAsync(CashSurplus sobrante, CashCountLine linea, int oficinaId, int aprobadorUserId, DateOnly fecha,
        int cajeroUserId, CancellationToken ct)
    {
        var oficina = await DimensionesDeOficinaAsync(oficinaId, ct);
        var cajero = await PersonaDelCajeroAsync(cajeroUserId, ct);
        var contenido = new SobranteLlevadoAIngresoV1
        {
            SurplusPublicId = sobrante.PublicId,
            CountLinePublicId = linea.PublicId,
            Amount = sobrante.Amount,
            OperationDate = fecha,
            ApprovalRequestPublicId = sobrante.ApprovalRequestPublicId,
            ApprovedBy = await UsuarioAsync(aprobadorUserId, ct),
            Lines =
            [
                Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Debito, sobrante.Amount, oficina, cajero),
                Linea(RolesDeRecaudo.IngresoSobrantes, RolesDeRecaudo.Credito, sobrante.Amount, oficina),
            ],
        };
        return await EmitirAsync(contenido, sobrante.PublicId, ClaseSobrante, TipoSobrante, sobrante.PublicId.ToString("N")[..12], fecha, oficinaId, null, ct);
    }

    /// <summary>
    /// 2026-12-19, <c>Caja.RechazoDeEntregasDelPuntoDeVenta</c> («está en la caja fuerte»): <c>MovimientoDeCajaRegistrado</c> de la entrega del punto de venta
    /// que la caja principal rechazó porque el dinero ya estaba en la caja fuerte: <c>Boveda</c> por lo contado contra <c>PuenteDelPuntoDeVenta</c> por lo
    /// retirado, con la diferencia como en la recepción (<see cref="RecepcionDelPuntoDeVentaAsync"/>). Sin guardar. (nuevo)
    /// </summary>
    public async Task<IntegrationMessage> RechazoALaCajaFuerteAsync(VaultMovement movimiento, Vault boveda, decimal retirado, int cajeroDelPuntoUserId,
        bool faltanteAlCajero, DateOnly fecha, string codigoDelTipo, CancellationToken ct)
    {
        var oficina = await DimensionesDeOficinaAsync(boveda.BranchId, ct);
        var cajero = await PersonaDelCajeroAsync(cajeroDelPuntoUserId, ct);
        var lineas = new List<FactLineV1>();
        if (movimiento.Amount > 0m) lineas.Add(Linea(RolesDeRecaudo.Boveda, RolesDeRecaudo.Debito, movimiento.Amount, oficina));
        var diferencia = retirado - movimiento.Amount;
        if (diferencia > 0m)
            lineas.Add(faltanteAlCajero
                ? Linea(RolesDeRecaudo.CuentaPorCobrarCajero, RolesDeRecaudo.Debito, diferencia, oficina, cajero)
                : Linea(RolesDeRecaudo.GastoFaltante, RolesDeRecaudo.Debito, diferencia, oficina));
        lineas.Add(Linea(RolesDeRecaudo.PuenteDelPuntoDeVenta, RolesDeRecaudo.Credito, retirado, oficina));
        if (diferencia < 0m) lineas.Add(Linea(RolesDeRecaudo.SobrantesDeCaja, RolesDeRecaudo.Credito, -diferencia, oficina, cajero));
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = movimiento.PublicId,
            Number = movimiento.Number,
            Kind = movimiento.Kind.ToString(),
            VaultPublicId = boveda.PublicId,
            Amount = movimiento.Amount,
            OperationDate = fecha,
            Reason = movimiento.Reason ?? string.Empty,
            RegisteredBy = await UsuarioAsync(ct),
            Lines = lineas,
        };
        return await EmitirAsync(contenido, movimiento.PublicId, ClaseMovimientoDeBoveda, codigoDelTipo, movimiento.Number, fecha, boveda.BranchId, cajero, ct);
    }

    /// <summary>
    /// 2026-12-19, <c>Caja.RechazoDeEntregasDelPuntoDeVenta</c> («a cargo del cajero»): <c>MovimientoDeCajaRegistrado</c> de la entrega del punto de venta que
    /// nadie tiene: <c>CuentaPorCobrarCajero</c> (tercero el cajero del punto de venta) contra <c>PuenteDelPuntoDeVenta</c> por lo retirado. Sin guardar. (nuevo)
    /// </summary>
    public async Task<IntegrationMessage> RechazoACargoDelCajeroAsync(PosDeliveryRejection rechazo, DateOnly fecha, CancellationToken ct)
    {
        var oficina = await DimensionesDeOficinaAsync(rechazo.BranchId, ct);
        var cajero = await PersonaDelCajeroAsync(rechazo.PosCashierUserId, ct);
        var numero = rechazo.PublicId.ToString("N")[..12];
        var contenido = new MovimientoDeCajaDeRecaudoRegistradoV1
        {
            MovementPublicId = rechazo.PublicId,
            Number = numero,
            Kind = nameof(PosDeliveryRejectionOutcome.ChargedToCashier),
            Amount = rechazo.Amount,
            OperationDate = fecha,
            Reason = rechazo.Reason,
            RegisteredBy = await UsuarioAsync(ct),
            Lines =
            [
                Linea(RolesDeRecaudo.CuentaPorCobrarCajero, RolesDeRecaudo.Debito, rechazo.Amount, oficina, cajero),
                Linea(RolesDeRecaudo.PuenteDelPuntoDeVenta, RolesDeRecaudo.Credito, rechazo.Amount, oficina),
            ],
        };
        return await EmitirAsync(contenido, rechazo.PublicId, ClaseRechazoDeEntrega, TipoRechazoDeEntrega, numero, fecha, rechazo.BranchId, cajero, ct);
    }

    /// <summary>La persona (PublicId) del usuario cajero, o nula si no tiene.</summary>
    private async Task<Guid?> PersonaDelCajeroAsync(int cajeroUserId, CancellationToken ct) =>
        await (from u in db.Users.AsNoTracking().IgnoreQueryFilters()
               join p in db.People.AsNoTracking().IgnoreQueryFilters() on u.PersonId equals (int?)p.Id
               where u.Id == cajeroUserId
               select (Guid?)p.PublicId).FirstOrDefaultAsync(ct);

    private async Task<int> OficinaDeLaCajaAsync(int cashBoxId, CancellationToken ct) =>
        await (from c in db.CashBoxes.AsNoTracking()
               join p in db.CollectionPoints.AsNoTracking() on c.CollectionPointId equals p.Id
               where c.Id == cashBoxId
               select p.BranchId).FirstAsync(ct);
}
