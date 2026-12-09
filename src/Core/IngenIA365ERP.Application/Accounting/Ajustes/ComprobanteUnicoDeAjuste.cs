using IngenIA365ERP.Application.Accounting.Inventory.Lotes;
using IngenIA365ERP.Application.Accounting.Lending.Contabilizacion;
using IngenIA365ERP.Application.Accounting.Lending.Reglas;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Ajustes;

/// <summary>Una unidad de hechos que entra al comprobante único: de qué módulo es, sus mensajes y, si no lleva líneas, por qué. (nuevo)</summary>
public sealed record UnidadDelComprobanteUnico(string Modulo, IReadOnlyList<MensajeEntrante> Mensajes, string? SinComprobante);

/// <summary>Lo armado: la solicitud al contrato contable (las líneas propias y, detrás, las de cada hecho), las unidades y qué línea es de qué. (nuevo)</summary>
public sealed record ComprobanteUnicoArmado(PostingRequest Solicitud, IReadOnlyList<UnidadDelComprobanteUnico> Unidades, int LineasPropias)
{
    /// <summary>Las líneas que trajeron los hechos de los módulos (sin las propias).</summary>
    public IReadOnlyList<PostingLine> LineasDeLosModulos => Solicitud.Lines.Skip(LineasPropias).ToList();
}

/// <summary>
/// 2026-12-08 (feature 035, entrega D; parámetro de Cartera <c>Ajustes.UnSoloComprobante</c>): <b>la nota de ajuste de cartera en un solo comprobante</b>. La
/// nota aplica sus recibos sin caja y sus saldos por los puertos de Recaudo, y Recaudo y Cartera dejan sus hechos en la bandeja (<c>ReciboEmitido</c>,
/// <c>SaldoAFavorAjustado</c>, <c>PagoAplicado</c>, las consignaciones…). Aquí, en la misma transacción, se arma cada hecho con el constructor de siempre
/// (<see cref="ConstructorDeComprobanteDeModulo"/> para Recaudo, <see cref="ConstructorDeLineasDeCartera"/> para Cartera), se ponen detrás de las líneas propias de la
/// nota (sus cuentas contables y el puente) y todo sale en <b>un</b> comprobante del tipo de la nota por <see cref="AccountingPoster"/>; cada línea se valida con el
/// módulo que la manda (<see cref="PostingLine.Module"/>). Los recibos de <c>ACC_ReceiptsPostings</c> y <c>ACC_LendingPostings</c> nombran ese comprobante, así
/// el despachador, cuando llegue a esos hechos, los da por procesados. Molde: <c>PostCashReceiptVoucherCommand</c> (el recibo de caja en un solo comprobante),
/// sin esperar al despachador. Sólo junta Recaudo y Cartera: un hecho de otro módulo sigue su camino. No guarda. (nuevo)
/// </summary>
public sealed class ComprobanteUnicoDeAjuste(
    IApplicationDbContext db,
    IMensajesEntrantes entrantes,
    ConsumoDeModulo consumoDeRecaudo,
    ConsumoDeCartera consumoDeCartera,
    AccountingPoster poster,
    ResolutorDeLaMatriz resolutorDeRecaudo,
    ResolutorDeReglasDeCartera resolutorDeCartera,
    TiposDeComprobanteDeCartera tiposDeCartera,
    IDateTimeService reloj)
{
    public const string CodigoNoSeArma = "Accounting.Adjustment.SingleVoucher";
    private static readonly ModuloDeLaMatriz Recaudo = MatricesDeRecaudoYTesoreria.Recaudo;

    /// <summary>
    /// Arma el comprobante: <paramref name="propio"/> (tipo, fecha, descripción, origen y las líneas de la nota) con las líneas de los hechos
    /// <paramref name="mensajes"/> de Recaudo y Cartera detrás. Los hechos deben estar guardados (en la transacción del que llama). Falla si alguno no se arma, ya
    /// está procesado o tiene otra fecha contable.
    /// </summary>
    public async Task<Result<ComprobanteUnicoArmado>> ArmarAsync(PostingRequest propio, IReadOnlyList<Guid> mensajes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(propio);
        ArgumentNullException.ThrowIfNull(mensajes);
        var lineas = propio.Lines.ToList();
        var unidades = new List<UnidadDelComprobanteUnico>();
        if (mensajes.Count > 0)
        {
            var leidos = await entrantes.LeerAsync(mensajes, IntegrationDestinations.Accounting, ct);
            if (leidos.IsFailure) return Falla(leidos.Error.Message);
            foreach (var (unidad, deLaUnidad) in AgrupadorDeResumidos.Unidades(leidos.Value, IntegrationDestinations.Accounting))
            {
                if (unidad.OriginModule == ModulosDeOrigen.Recaudo)
                {
                    if (await consumoDeRecaudo.RevisarAsync(Recaudo, deLaUnidad, ct) is { } alto) return Falla($"un hecho de Recaudo no está listo ({Motivo(alto)}).");
                    var hechos = deLaUnidad.Select(HechoContableDeModulo.De).ToList();
                    var hecha = ConstructorDeComprobanteDeModulo.Construir(Recaudo, hechos, await consumoDeRecaudo.CatalogosAsync(Recaudo, resolutorDeRecaudo, hechos, ct));
                    if (!hecha.EsValida) return Falla(ConsumoDeModulo.RechazoDe(hecha).Reason);
                    if (hecha.SinLineas)
                    {
                        unidades.Add(new UnidadDelComprobanteUnico(ModulosDeOrigen.Recaudo, deLaUnidad, hecha.SinComprobante ?? "Informational"));
                        continue;
                    }
                    if (hecha.Fecha != propio.Date) return Falla($"un hecho de Recaudo es del {hecha.Fecha:yyyy-MM-dd} y la nota del {propio.Date:yyyy-MM-dd}.");
                    lineas.AddRange(hecha.Request!.Lines.Select(l => l with { Module = ModuloContable.Recaudo }));
                    unidades.Add(new UnidadDelComprobanteUnico(ModulosDeOrigen.Recaudo, deLaUnidad, null));
                }
                else if (unidad.OriginModule == ModulosDeOrigen.Cartera)
                {
                    if (await consumoDeCartera.RevisarAsync(deLaUnidad, ct) is { } alto) return Falla($"un hecho de Cartera no está listo ({Motivo(alto)}).");
                    var hechos = deLaUnidad.Select(HechoDeCartera.De).ToList();
                    if (ConstructorDeLineasDeCartera.EsInformativa(hechos))
                    {
                        unidades.Add(new UnidadDelComprobanteUnico(ModulosDeOrigen.Cartera, deLaUnidad, LendingPosting.SinComprobanteInformativo));
                        continue;
                    }
                    var catalogos = await CatalogosDeCartera.CargarAsync(db, resolutorDeCartera, tiposDeCartera, [hechos], reloj.HoyLocal, ct);
                    var hecha = ConstructorDeLineasDeCartera.Construir(hechos, catalogos);
                    if (!hecha.EsValida) return Falla(ConsumoDeCartera.RechazoDe(hecha).Reason);
                    if (hecha.SinLineas)
                    {
                        unidades.Add(new UnidadDelComprobanteUnico(ModulosDeOrigen.Cartera, deLaUnidad, hecha.SinComprobante));
                        continue;
                    }
                    if (hecha.Fecha != propio.Date) return Falla($"un hecho de Cartera es del {hecha.Fecha:yyyy-MM-dd} y la nota del {propio.Date:yyyy-MM-dd}.");
                    lineas.AddRange(hecha.Request!.Lines.Select(l => l with { Module = ModuloContable.Cartera }));
                    unidades.Add(new UnidadDelComprobanteUnico(ModulosDeOrigen.Cartera, deLaUnidad, null));
                }
                // Otro módulo (Comercial, por ejemplo): sigue su camino por el despachador.
            }
        }
        return Result.Success(new ComprobanteUnicoArmado(propio with { Lines = lineas }, unidades, propio.Lines.Count));
    }

    /// <summary>Lo que diría el contrato contable del comprobante armado, sin contabilizar.</summary>
    public Task<ValidacionDeComprobante> ValidarAsync(ComprobanteUnicoArmado armado, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(armado);
        return poster.ValidarAsync(armado.Solicitud, ct);
    }

    /// <summary>Contabiliza el comprobante armado y anota sus hechos como procesados en él. No guarda.</summary>
    public async Task<Result<AccountingDocument>> ContabilizarAsync(ComprobanteUnicoArmado armado, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(armado);
        if (armado.Solicitud.Lines.Count == 0) return Result.Failure<AccountingDocument>(new Error(CodigoNoSeArma, "La nota no tiene nada que contabilizar."));
        var documento = await poster.PrepareAsync(armado.Solicitud, ct);
        if (documento.IsFailure) return documento;
        await AnotarAsync(armado.Unidades, documento.Value, ct);
        return documento;
    }

    /// <summary>
    /// La anulación de una nota que salió en un solo comprobante (<paramref name="original"/>): si los hechos de la anulación (<paramref name="mensajes"/>) espejan,
    /// cuenta por cuenta, lo que el original trajo de los módulos, el espejo exacto del original (<see cref="AccountingPoster.PrepareReversalAsync"/>) con esos
    /// hechos anotados en él; si no, un comprobante nuevo con el espejo de las líneas propias (<paramref name="propiasDelOriginal"/>) y las líneas de esos hechos.
    /// Siempre uno. No guarda.
    /// </summary>
    public async Task<Result<AccountingDocument>> AnularAsync(AccountingDocument original, IReadOnlyList<PostingLine> propiasDelOriginal, PostingRequest anulacion,
        IReadOnlyList<Guid> mensajes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(propiasDelOriginal);
        ArgumentNullException.ThrowIfNull(anulacion);
        var espejoPropio = propiasDelOriginal.Select(l => l with { Debit = l.Credit, Credit = l.Debit }).ToList();
        var armado = await ArmarAsync(anulacion with { Lines = espejoPropio }, mensajes, ct);
        if (armado.IsFailure) return Result.Failure<AccountingDocument>(armado.Error);

        var traidoDeLosModulos = Neto(original.Lines.Where(l => !l.IsDeleted).Select(l => (l.AccountId, l.Debit - l.Credit)))
            .Restar(Neto(propiasDelOriginal.Select(l => (l.AccountId ?? 0, l.Debit - l.Credit))));
        var deLaAnulacion = Neto(armado.Value.LineasDeLosModulos.Select(l => (l.AccountId ?? 0, l.Debit - l.Credit)));
        var espeja = propiasDelOriginal.All(l => l.AccountId is not null) && armado.Value.LineasDeLosModulos.All(l => l.AccountId is not null)
                     && deLaAnulacion.EsEspejoDe(traidoDeLosModulos);

        Result<AccountingDocument> documento = espeja
            ? await poster.PrepareReversalAsync(original, anulacion.Date, anulacion.Description, anulacion.Origin, ct)
            : armado.Value.Solicitud.Lines.Count == 0
                ? Result.Failure<AccountingDocument>(new Error(CodigoNoSeArma, "La anulación no tiene nada que contabilizar."))
                : await poster.PrepareAsync(armado.Value.Solicitud, ct);
        if (documento.IsFailure) return documento;
        await AnotarAsync(armado.Value.Unidades, documento.Value, ct);
        return documento;
    }

    /// <summary>¿Los recibos <paramref name="recibos"/> están contabilizados en el comprobante <paramref name="comprobante"/>? (la nota salió en uno solo). Sólo lee.</summary>
    public async Task<bool> EnElMismoComprobanteAsync(Guid comprobante, IReadOnlyCollection<Guid> recibos, CancellationToken ct)
    {
        var id = await db.AccountingDocuments.AsNoTracking().Where(d => d.PublicId == comprobante).Select(d => (long?)d.Id).FirstOrDefaultAsync(ct);
        if (id is not { } documento) return false;
        // Sin recibos (sólo saldos), basta con que algún hecho de Recaudo o de Cartera esté en él.
        return recibos.Count == 0
            ? await db.ReceiptsPostings.AsNoTracking().AnyAsync(p => p.AccountingDocumentId == documento, ct)
              || await db.LendingPostings.AsNoTracking().AnyAsync(p => p.AccountingDocumentId == documento, ct)
            : await db.ReceiptsPostings.AsNoTracking().AnyAsync(p => recibos.Contains(p.SourcePublicId) && p.AccountingDocumentId == documento, ct);
    }

    private async Task AnotarAsync(IReadOnlyList<UnidadDelComprobanteUnico> unidades, AccountingDocument documento, CancellationToken ct)
    {
        foreach (var u in unidades)
        {
            if (u.Modulo == ModulosDeOrigen.Recaudo)
                await consumoDeRecaudo.AgregarRecibosAsync(Recaudo, u.Mensajes, u.SinComprobante is null ? documento : null, u.SinComprobante, null, ct);
            else
                await consumoDeCartera.AgregarRecibosAsync(u.Mensajes, u.SinComprobante is null ? documento : null, u.SinComprobante, null, ct);
        }
    }

    private static Result<ComprobanteUnicoArmado> Falla(string motivo) =>
        Result.Failure<ComprobanteUnicoArmado>(new Error(CodigoNoSeArma, $"La nota no se contabiliza en un solo comprobante: {motivo}"));

    private static string Motivo(ResultadoDeConsumo r) => r switch
    {
        ResultadoDeConsumo.Rejected x => x.Reason,
        ResultadoDeConsumo.AlreadyProcessed => "ya está contabilizado",
        ResultadoDeConsumo.Retry x => x.Reason,
        _ => r.GetType().Name,
    };

    /// <summary>El neto (débito menos crédito) por cuenta, sin las que quedan en cero.</summary>
    internal static NetoPorCuenta Neto(IEnumerable<(int Cuenta, decimal Neto)> lineas) =>
        new(lineas.GroupBy(x => x.Cuenta).Select(g => (g.Key, g.Sum(x => x.Neto))).Where(x => x.Item2 != 0m).ToDictionary(x => x.Key, x => x.Item2));
}

/// <summary>El neto por cuenta de un conjunto de líneas: para saber si una anulación espeja lo que el original trajo de los módulos. Puro. (nuevo)</summary>
public sealed record NetoPorCuenta(IReadOnlyDictionary<int, decimal> Valores)
{
    public NetoPorCuenta Restar(NetoPorCuenta otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        var r = Valores.ToDictionary(x => x.Key, x => x.Value);
        foreach (var (cuenta, valor) in otro.Valores) r[cuenta] = r.GetValueOrDefault(cuenta) - valor;
        return new NetoPorCuenta(r.Where(x => x.Value != 0m).ToDictionary(x => x.Key, x => x.Value));
    }

    /// <summary>¿Suman, cuenta por cuenta, exactamente lo contrario?</summary>
    public bool EsEspejoDe(NetoPorCuenta otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        return Valores.Count == otro.Valores.Count && Valores.All(x => otro.Valores.TryGetValue(x.Key, out var v) && v == -x.Value);
    }
}
