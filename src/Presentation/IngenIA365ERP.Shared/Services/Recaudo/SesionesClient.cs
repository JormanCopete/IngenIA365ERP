using System.Net.Http.Json;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Recaudo;

// Feature 015, US2 (T0098; contracts/api.md §3): lo que las pantallas de la caja leen y mandan. Los enums viajan como número (la API los devuelve así). (nuevo)

public sealed record DenominacionContadaRequest(Guid DenominationPublicId, int Quantity);

/// <summary>
/// Un medio sellado en la sesión. Feature 022 (T032): tecla rápida, si da vueltas, si pide referencia (y de qué clase: 1 aprobación, 2 recibo,
/// 3 consignación, 4 bono, 5 cheque, 99 otra), el orden y, en las tarjetas, los datáfonos que la caja puede elegir (vacío si no hay; nulo en los
/// demás medios). La cajera no ve el catálogo de medios: el panel arma todo desde aquí.
/// </summary>
public sealed record MedioDeSesionDto(Guid PaymentMeansPublicId, string Code, string Name, int Class, int CountMethod, decimal Tolerance,
    string? QuickKey = null, bool AllowsChange = false, bool RequiresReference = false, int? ReferenceKind = null, short DisplayOrder = 0,
    IReadOnlyList<DatafonoDeSesionDto>? CardTerminals = null);

/// <summary>Feature 022 (T032): un datáfono activo del adquirente del medio de tarjeta.</summary>
public sealed record DatafonoDeSesionDto(Guid CardTerminalPublicId, string Code, string CardAcquirerCode);

public sealed record SesionDeCajaDto(Guid PublicId, Guid CashBoxPublicId, string CashBoxCode, Guid CollectionPointPublicId, string CollectionPointCode,
    Guid CashierUserPublicId, string CashierName, DateOnly BusinessDate, int Status, DateTime OpenedAt, DateTime? ClosedAt, decimal OpeningBase,
    bool IsForgotten, bool BlindCount, bool DoubleCustody, decimal? CashWarnCap, decimal? CashBlockCap, IReadOnlyList<MedioDeSesionDto> Means)
{
    /// <summary>2026-12-07: sólo al abrir, con la caja única: por qué no se abrió la caja del punto de venta (la de Recaudo sí abrió). (nuevo)</summary>
    public string? PointOfSaleNotOpened { get; init; }
}

public sealed record EsperadoDeMedioDto(Guid PaymentMeansPublicId, string Code, decimal Base, decimal Receipts, decimal Voided, decimal In, decimal Out, decimal Expected);

/// <summary>Feature 015, R1 (T0374): un egreso de caja (clase 1 retiro, 2 saldo a favor de crédito, 3 saldo a favor de pagador, 4 vario, 5 cancelación). (nuevo)</summary>
public sealed record EgresoDeCajaDto(Guid PublicId, string Number, int Kind, Guid SessionPublicId, Guid BeneficiaryPersonPublicId, string BeneficiaryName,
    Guid? ReceivedByPersonPublicId, string? ReceivedByName, Guid? ProductPublicId, string? ProductNumber, string? ModuleVoucherNumber, decimal Amount, decimal? GmfAmount,
    bool GmfByOrigin, DateOnly OperationDate, DateTime RegisteredAt, int Status, string VerificationCode, string? Reason, string? VoidingNumber,
    decimal? VatAmount = null, Guid? SupportAttachmentPublicId = null);

/// <summary>2026-12-10: si la foto de la factura del egreso vario es obligatoria (Caja.SoporteDelEgreso). (nuevo)</summary>
public sealed record OpcionesDelEgresoVarioDto(bool SupportRequired);

/// <summary>2026-12-10 (pedido del dueño): un egreso de caja por legalizar en Contabilidad, con lo legalizado y lo que falta. (nuevo)</summary>
public sealed record EgresoPorLegalizarDto(Guid PublicId, string Number, DateOnly Date, string ConceptCode, string ConceptName, Guid BeneficiaryPersonPublicId,
    string BeneficiaryName, string? BeneficiaryTaxId, string CrossDocument, decimal Amount, decimal Settled, decimal Pending, int DaysOpen, string? Reason,
    Guid? SupportAttachmentPublicId, string? AccountCode, string? AccountName, Guid? AccountPublicId, string? CrossDocumentTypeCode, string CashBoxName);

/// <summary>2026-12-04 (Caja.ConsignacionDesdeLaCaja): una cuenta propia de recaudo de la oficina donde la caja consigna. (nuevo)</summary>
public sealed record CuentaParaConsignarDto(Guid PublicId, string Code, string BankName, string? BankTransferCode, string AccountType, string AccountNumberMasked);

/// <summary>2026-12-04: si la caja de la sesión consigna al banco, sus cuentas, su efectivo y la persona del cajero. (nuevo)</summary>
public sealed record OpcionesDeConsignacionDto(bool Allowed, string? NotAllowedReason, decimal? ExpectedCash, IReadOnlyList<CuentaParaConsignarDto> Accounts,
    Guid? CashierPersonPublicId, string? CashierPersonName, bool ConfirmWithBankSlipAllowed = false);

/// <summary>2026-12-04: la consignación de la caja al banco. (nuevo)</summary>
public sealed record ConsignacionRequest(Guid SessionPublicId, Guid OwnBankAccountPublicId, decimal Amount, Guid? CarriedByPersonPublicId, string? BagSeal,
    Guid? SupportAttachmentPublicId, string? Reason, bool ConfirmWithBankSlip = false);

public sealed record EgresoRequest(Guid SessionPublicId, int Kind, Guid BeneficiaryPersonPublicId, decimal Amount, Guid? ProductPublicId, Guid? PayerCreditBalancePublicId,
    Guid? MiscConceptPublicId, Guid? ReceivedByPersonPublicId, IReadOnlyList<Guid>? SignerPersonPublicIds, Guid? SignatureAttachmentPublicId, string? Reason,
    string? CrossDocument = null, Guid? SupportAttachmentPublicId = null);

public sealed record AnularEgresoRequest(Guid SessionPublicId, string Reason);

/// <summary>2026-11-23, caja única: la caja del punto de venta vinculada a la sesión y lo que lleva recibido (nulo con arqueo ciego). (nuevo)</summary>
public sealed record CajaUnicaDto(bool Enabled, Guid? PosCashRegisterPublicId, Guid? PosSessionPublicId, string? CashRegisterCode, string? PointOfSaleName,
    bool PosSessionOpen, IReadOnlyList<CajaUnicaMedioDto> Means, IReadOnlyList<CajaUnicaMedioDto>? Credits = null);

/// <summary>2026-12-01: la caja principal de la oficina y su sesión abierta del mismo día.</summary>
public sealed record CajaPrincipalDestinoDto(Guid CashBoxPublicId, string CashBoxCode, Guid? SessionPublicId, string? CashierName, bool IsThisSession,
    Guid? ClosingSessionPublicId = null, string? ClosingCashierName = null);

/// <summary>2026-12-01: un custodio vigente de la caja fuerte.</summary>
public sealed record CustodioDestinoDto(Guid UserPublicId, string UserName, DateOnly ValidFrom, DateOnly? ValidTo);

/// <summary>2026-12-01: la caja fuerte o bóveda de la oficina, con su saldo de referencia.</summary>
public sealed record BovedaDestinoDto(Guid VaultPublicId, decimal Balance, bool Usable, string? NotUsableReason, bool RequiresCustodian, bool IsCustodian,
    IReadOnlyList<CustodioDestinoDto> Custodians);

/// <summary>2026-12-01: a dónde lleva esta caja su efectivo. <see cref="Mode"/> nulo = la oficina no tiene bóveda (1 bóveda propia, 2 caja principal).</summary>
public sealed record DestinosDelEfectivoDto(int? Mode, CajaPrincipalDestinoDto? MainCashBox, BovedaDestinoDto? Vault, string? Message);

/// <summary>2026-12-01: un movimiento de efectivo de la sesión, con signo (positivo entra).</summary>
public sealed record MovimientoDeEfectivoDto(Guid PublicId, string Number, int Kind, string Description, decimal Amount, string? Counterpart, string Reason,
    DateTime MovedAt);

/// <summary>
/// 2026-12-01, Caja.EntregaConConfirmacion: una entrega entre cajas por recibir, vista desde una de las dos. <see cref="Incoming"/>: esta caja la recibe.
/// </summary>
public sealed record EntregaPorRecibirDto(Guid PublicId, string Number, bool Incoming, string? Counterpart, decimal Amount,
    IReadOnlyList<DenominacionDeEntregaDto> Denominations, string Reason, DateTime MovedAt, bool FromPointOfSale = false, bool FromClosing = false,
    bool ToVault = false);

/// <summary>2026-12-03: a dónde va el efectivo contado al cerrar: 1 a la caja principal, 2 a la caja fuerte; nulo, queda en la caja.</summary>
public sealed record SalidaDelEfectivoRequest(int Destination, Guid? CustodianUserPublicId = null);

/// <summary>2026-12-03: lo vendido con un medio en un punto de venta abierto.</summary>
public sealed record VentaDelPuntoPorMedioDto(string Code, string Name, int Class, decimal Sold, int PaymentsCount);

/// <summary>2026-12-03: una sesión abierta de una caja del punto de venta de la oficina.</summary>
public sealed record PuntoDeVentaAbiertoDto(Guid SessionPublicId, string CashRegisterCode, string PointOfSaleName, string CashierName, DateTime OpenedAt,
    int SalesCount, decimal SalesTotal, decimal CreditSalesTotal, decimal CashInRegister, decimal CashWithdrawn, IReadOnlyList<VentaDelPuntoPorMedioDto> ByMeans);

public sealed record PuntoDeVentaEnLaPrincipalDto(PuntoDeVentaAbiertoDto Point, decimal PendingToReceive);

/// <summary>2026-12-03: los puntos de venta abiertos de la oficina, para la caja principal. <see cref="Applies"/> falso: no es la caja principal.</summary>
public sealed record PuntosDeVentaAbiertosDto(bool Applies, IReadOnlyList<PuntoDeVentaEnLaPrincipalDto> Points, DateTime AsOf);

/// <summary>2026-12-04 (fase 2 de las cajas): el efectivo de una caja de Recaudo y, en la caja única, el de su caja del punto de venta. Nulo si es ciego.</summary>
public sealed record EfectivoDeLaCajaDto(Guid SessionPublicId, decimal? CashInReceipts, Guid? PosSessionPublicId, string? PosCashRegisterCode,
    string? PosPointOfSaleName, bool PosOpen, decimal? CashInPointOfSale, int PosSalesCount, decimal PosSalesTotal, decimal? Total);

/// <summary>2026-12-04 (fase 2 de las cajas): una caja suelta del punto de venta vista desde Recaudo.</summary>
public sealed record CajaSueltaDelPuntoDeVentaDto(Guid SessionPublicId, DateOnly OperatingDate, string PointOfSaleCode, string PointOfSaleName,
    string CashRegisterCode, string CashierName, bool Open, DateTime OpenedAt, DateTime? ClosedAt, decimal OpeningBase, int SalesCount,
    decimal SalesTotal, decimal? CashInRegister, decimal CashWithdrawn);

/// <summary>2026-12-04 (fase 2 de las cajas, Caja.PuntoDeVentaEnRecaudo): «No», «Ver» o «Concentrar», y lo que se ve en las Cajas del día.</summary>
public sealed record PanoramaDeCajasDto(string Mode, IReadOnlyList<EfectivoDeLaCajaDto> Boxes, IReadOnlyList<CajaSueltaDelPuntoDeVentaDto> PointOfSale)
{
    public bool SeVe => Mode is "Ver" or "Concentrar";
}

public sealed record DenominacionDeEntregaDto(Guid DenominationPublicId, decimal Value, int Quantity, decimal Amount);

/// <summary>2026-12-03: <paramref name="Total"/> = lo contado con un solo valor (sin billetes), según Caja.FormaDeConteoDelEfectivo.</summary>
public sealed record RecepcionDeEntregaRequest(IReadOnlyList<DenominacionContadaRequest> Denominations, string? Reason, decimal? Total = null);

public sealed record DevolucionDeEntregaRequest(string Reason);

/// <summary>
/// 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: el rechazo de una entrega del punto de venta. <paramref name="Outcome"/> es el nombre del enum de la API
/// («BackToRegister», «Vault», «ChargedToCashier»; ver <see cref="PoliticaDeRechazoDeEntregasDto.Salidas"/>). Desde Cajas del día va también la oficina.
/// </summary>
public sealed record RechazoDeEntregaRequest(string Outcome, string Reason, IReadOnlyList<DenominacionContadaRequest>? Denominations = null,
    Guid? BranchPublicId = null);

/// <summary>2026-12-19: un rechazo registrado.</summary>
public sealed record RechazoDeEntregaDto(Guid PublicId, Guid DeliveryPublicId, string DeliveryNumber, int Outcome, decimal Amount, decimal? CountedAmount,
    string Reason, string? VaultMovementNumber, DateTime RejectedAt);

/// <summary>2026-12-19: las salidas que admite hoy el rechazo (vacía: no se rechaza).</summary>
public sealed record PoliticaDeRechazoDeEntregasDto(IReadOnlyList<string> Outcomes)
{
    /// <summary>Los nombres de las salidas y cómo se ven, en el orden del parámetro.</summary>
    public static IReadOnlyList<(string Nombre, string Salida, string Rotulo, string Ayuda)> Salidas { get; } =
    [
        ("VuelveALaCaja", "BackToRegister", "Quedó en la caja del cajero",
            "El dinero nunca salió del cajón del punto de venta: vuelve a esa caja cuando se abra su siguiente sesión, aparte de la base."),
        ("CajaFuerte", "Vault", "Está en la caja fuerte",
            "El cajero lo llevó a la caja fuerte: entra a ella contado billete por billete. Lo hace un custodio de la caja fuerte."),
        ("ACargoDelCajero", "ChargedToCashier", "A cargo del cajero",
            "Nadie tiene el dinero: queda como faltante del cajero del punto de venta, para cobrárselo."),
    ];
}

/// <summary>2026-12-19: las entregas del punto de venta por recibir de una oficina con caja principal, para el supervisor.</summary>
public sealed record EntregasDelPuntoDeVentaDeLaOficinaDto(Guid BranchPublicId, string BranchName, IReadOnlyList<EntregaPorRecibirDto> Deliveries);

public sealed record CajaUnicaMedioDto(Guid PaymentMeansPublicId, string Code, decimal? Expected);

/// <summary>Lo esperado de la sesión. 2026-12-03: <see cref="CashHidden"/>, cierre ciego sólo del efectivo (van los demás medios, sin el efectivo ni el total).</summary>
public sealed record EsperadoDeSesionDto(Guid SessionPublicId, bool Hidden, IReadOnlyList<EsperadoDeMedioDto> Means, decimal? Total, bool CashWarnCapReached,
    bool CashHidden = false)
{
    /// <summary>Si algún medio se cuenta sin ver lo esperado.</summary>
    public bool AlgunoCiego => Hidden || CashHidden;
}

public sealed record MovimientoDeCajaDto(Guid PublicId, string Number, int Kind, decimal Amount, Guid? FromMeansPublicId, Guid? ToMeansPublicId,
    Guid? CounterpartSessionPublicId, Guid? VaultPublicId, string Reason, DateTime MovedAt);

public sealed record LineaDeArqueoDto(Guid PublicId, Guid PaymentMeansPublicId, string MeansCode, int Method, decimal Expected, decimal Counted, decimal Difference,
    decimal Tolerance, bool WithinTolerance, int Treatment, string? Reason, bool PendingApproval, DateTime? ApprovedAt, string? MeansName = null);

public sealed record ArqueoDto(Guid PublicId, int Kind, DateTime CountedAt, decimal TotalExpected, decimal TotalCounted, decimal TotalDifference,
    decimal AmountToApprove, int? SessionStatus, IReadOnlyList<LineaDeArqueoDto> Lines, DateTime? ReplacedAt = null);

/// <summary>
/// 2026-12-04, <c>Caja.CorreccionDelCuadre</c>: una solicitud para reabrir una caja cerrada (<c>Status</c>: 1 pendiente, 2 aprobada, 3 rechazada,
/// 4 retirada). <c>CanDecide</c>: quien consulta la puede aprobar o rechazar. (nuevo)
/// </summary>
public sealed record SolicitudDeReaperturaDto(Guid PublicId, Guid SessionPublicId, string CollectionPointCode, string CashBoxCode, string CashierName,
    DateOnly BusinessDate, string Reason, DateTime RequestedAt, int Status, DateTime? DecidedAt, string? DecidedBy, string? DecisionReason, bool CanDecide,
    decimal? PendingDeliveryToMainBox)
{
    public const int Pendiente = 1, Aprobada = 2, Rechazada = 3, Retirada = 4;

    public string EstadoEnPalabras => Status switch
    {
        Pendiente => "Pendiente",
        Aprobada => "Aprobada",
        Rechazada => "Rechazada",
        Retirada => "Retirada",
        _ => "—",
    };
}

/// <summary>2026-12-04: una caja cerrada del cajero en un día abierto y lo que puede hacer con su cuadre (<c>Blocker</c>: por qué no). (nuevo)</summary>
public sealed record CajaCerradaDto(Guid SessionPublicId, string CashBoxCode, string CollectionPointCode, DateOnly BusinessDate, int Status, DateTime? ClosedAt,
    decimal TotalCounted, decimal TotalDifference, bool CanCorrect, bool CanRequestReopening, string? Blocker, decimal? PendingDeliveryToMainBox,
    SolicitudDeReaperturaDto? LastRequest);

/// <summary>2026-12-04: lo contado de un medio en el arqueo de cierre que rige, para abrir la corrección con lo que se contó. (nuevo)</summary>
public sealed record MedioContadoDto(Guid PaymentMeansPublicId, decimal Expected, decimal Counted, decimal Difference, string? Reason,
    IReadOnlyList<DenominacionContadaRequest> Denominations, IReadOnlyList<LoteContadoRequest> TerminalBatches, IReadOnlyList<ReferenciaContadaRequest> References);

/// <summary>2026-12-04: la caja cerrada a corregir con su arqueo vigente. (nuevo)</summary>
public sealed record ArqueoACorregirDto(SesionDeCajaDto Session, CajaCerradaDto Correction, IReadOnlyList<MedioContadoDto> Means);

public sealed record CorregirArqueoRequest(IReadOnlyList<ConteoDeMedioRequest> Means, string Reason);

public sealed record PedirReaperturaRequest(string Reason);

public sealed record DecidirReaperturaRequest(bool Approve, string Reason);

public sealed record LoteContadoRequest(Guid CardTerminalPublicId, string BatchNumber, decimal Amount);

public sealed record ReferenciaContadaRequest(string Reference, decimal Amount, bool Confirmed);

public sealed record ConteoDeMedioRequest(Guid PaymentMeansPublicId, decimal? Total = null, IReadOnlyList<DenominacionContadaRequest>? Denominations = null,
    IReadOnlyList<LoteContadoRequest>? TerminalBatches = null, IReadOnlyList<ReferenciaContadaRequest>? References = null, string? Reason = null);

public sealed record AbrirSesionRequest(Guid CashBoxPublicId, IReadOnlyList<DenominacionContadaRequest> OpeningBase, decimal? OpeningBaseTotal = null);

/// <summary>2026-11-23: los valores de <c>Caja.FormaDeConteoDelEfectivo</c>. (nuevo)</summary>
public static class FormasDeConteo
{
    public const string AElegir = "AElegir", Denominaciones = "Denominaciones", ValorGlobal = "ValorGlobal";

    /// <summary>Si se cuenta billete por billete: lo exige la cooperativa, o quien cuenta lo eligió.</summary>
    public static bool PorBilletes(string forma, bool elegido) => forma == Denominaciones || (forma == AElegir && elegido);
}

/// <summary>2026-12-03: <paramref name="Total"/> = la entrega a otra caja con un solo valor (sin billetes); la caja fuerte se cuenta por billetes.</summary>
public sealed record MovimientoRequest(int Kind, IReadOnlyList<DenominacionContadaRequest> Denominations, string Reason, Guid? CounterpartSessionPublicId,
    Guid? SecondCustodianUserPublicId, string? BagSeal, decimal? Total = null);

public sealed record ReclasificacionRequest(Guid FromMeansPublicId, Guid ToMeansPublicId, decimal Amount, string Reason, Guid? SupportAttachmentPublicId);

public sealed record ConteoRequest(IReadOnlyList<ConteoDeMedioRequest> Means, SalidaDelEfectivoRequest? CashOut = null);

public sealed record AprobarDiferenciaRequest(string Reason, int? Treatment);

public sealed record CerrarOlvidadaRequest(Guid? WitnessUserPublicId, IReadOnlyList<ConteoDeMedioRequest> Means);

/// <summary>2026-11-24: <c>GET /api/receipts/sessions/count-policy</c>. (nuevo)</summary>
public sealed record PoliticaDeArqueoDto(string CashCountMode, bool Strict);

public sealed record AjusteRequest(int Kind, Guid PaymentMeansPublicId, decimal Amount, string Reason, Guid? SupportAttachmentPublicId);

public sealed record SorpresivoRequest(Guid SessionPublicId, Guid? MinutesAttachmentPublicId, IReadOnlyList<ConteoDeMedioRequest> Means, Guid? WitnessUserPublicId);

public sealed record AjusteDeSesionDto(Guid PublicId, string Number, int Kind, Guid PaymentMeansPublicId, decimal Amount, string Reason, DateTime AdjustedAt);

public sealed record LineaDelCierreDelDiaDto(Guid PaymentMeansPublicId, string MeansCode, decimal Expected, decimal Counted, decimal Difference,
    string? MeansName = null);

/// <summary>2026-12-04: un paso de la lista de verificación del cierre del día de la oficina. <c>State</c>: 0 listo, 1 falta, 2 aviso. (nuevo)</summary>
public sealed record PasoDelCierreDeLaOficinaDto(string Area, string Name, int State, string Detail);

/// <summary>2026-12-04 (Caja.CierreDelDiaUnico): la lista de verificación del cierre del día de la oficina. (nuevo)</summary>
public sealed record CierreDeLaOficinaDto(bool Applies, string? BranchName, DateOnly BusinessDate, bool Ready, IReadOnlyList<PasoDelCierreDeLaOficinaDto> Steps);

public sealed record CierreDelDiaDto(Guid PublicId, Guid CollectionPointPublicId, DateOnly BusinessDate, int SessionCount, int ReceiptCount, int VoidingCount,
    decimal Expected, decimal Counted, decimal Difference, DateTime ClosedAt, string VerificationCode, bool ByDelegate, IReadOnlyList<LineaDelCierreDelDiaDto> Lines,
    decimal FromPointOfSale = 0m, int Version = 1, DateTime? ReopenedAt = null, string? ReopenReason = null, string? ReopenedByName = null);

public sealed record MovimientoDeBovedaDto(Guid PublicId, string Number, int Kind, decimal Amount, string? BagSeal, string? Reason, DateTime MovedAt);

public sealed record SaldoDeBovedaDto(Guid DenominationPublicId, decimal Value, int Quantity, decimal Amount);

public sealed record DetalleDeBovedaDto(Guid PublicId, Guid BranchPublicId, string BranchName, int Mode, int Status, decimal Balance,
    IReadOnlyList<SaldoDeBovedaDto> Denominations, IReadOnlyList<MovimientoDeBovedaDto> Movements);

/// <summary>2026-12-01: una remesa del banco en camino a la bóveda.</summary>
public sealed record RemesaPorRecibirDto(Guid RemittancePublicId, string Number, decimal Amount, string? BagSeal, DateOnly DispatchDate);

public sealed record MovimientoDeBovedaRequest(int Kind, IReadOnlyList<DenominacionContadaRequest> Denominations, string Reason, Guid? SecondCustodianUserPublicId,
    string? BagSeal, Guid? MinutesAttachmentPublicId, Guid? RemittancePublicId);

public sealed record CuadreDiarioDto(Guid PublicId, Guid BranchPublicId, string BranchName, DateOnly BusinessDate, decimal CashInBoxes, decimal CashInVault,
    decimal CashInTransit, decimal? LedgerBalance, decimal EmittedPendingBatch, decimal Difference, int Status, bool VaultBalanceMatches, string? Explanation);

public sealed record FaltanteDeCajeroDto(Guid PublicId, Guid CashierPersonPublicId, decimal Amount, decimal Balance, bool HasPayrollAuthorization, int Status);

public sealed record SobranteDto(Guid PublicId, decimal Amount, DateOnly? ToIncomeFrom, int Status);

public sealed record DenominacionDeCajaDto(Guid CashDenominationPublicId, string Currency, int Kind, decimal Value, short DisplayOrder, bool IsActive, DateOnly ValidFrom, DateOnly? ValidTo);

/// <summary>
/// Cliente tipado de la sesión de caja de Recaudo (feature 015, US2, T0098; contracts/api.md §3): sesión, lo esperado, movimientos, reclasificación, lo contado,
/// diferencias, sesión olvidada, ajustes, arqueo sorpresivo, cierre del día, bóveda, faltantes, sobrantes, cuadre diario y documentos. Sin
/// <c>Authorization</c> a mano; las escrituras llevan <see cref="ClaveDeOperacion"/> y las que piden aprobador presente se repiten con
/// <c>X-Approval-Request</c>. (nuevo)
/// </summary>
public sealed class SesionesClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/receipts";
    public const string CabeceraDeAprobacion = "X-Approval-Request";

    /// <summary>2026-11-23: cómo se cuenta el efectivo (<see cref="FormasDeConteo"/>); ante un error, a elección.</summary>
    public async Task<string> FormaDeConteoAsync(CancellationToken ct = default)
    {
        var r = await Get<string>($"{Base}/sessions/cash-count-mode", ct);
        return r.IsSuccess && !string.IsNullOrEmpty(r.Value) ? r.Value : FormasDeConteo.AElegir;
    }

    /// <summary>
    /// 2026-11-24: la forma de contar el efectivo y si el arqueo es estricto (<c>Caja.ArqueoEstricto</c>); la piden las dos cajas. Ante un error, la
    /// forma a elección y el arqueo sencillo (el de fábrica): el servidor vuelve a exigir lo que corresponda al guardar.
    /// </summary>
    public async Task<IngenIA365ERP.Shared.Components.Comunes.PoliticaDeCaja> PoliticaAsync(CancellationToken ct = default)
    {
        var r = await Get<PoliticaDeArqueoDto>($"{Base}/sessions/count-policy", ct);
        return r.IsSuccess && r.Value is { } p
            ? new(string.IsNullOrEmpty(p.CashCountMode) ? FormasDeConteo.AElegir : p.CashCountMode, p.Strict)
            : IngenIA365ERP.Shared.Components.Comunes.PoliticaDeCaja.PorDefecto;
    }

    /// <summary>Una sesión por su id (<c>Receipts.Session.View</c>).</summary>
    public Task<ResultadoDeInventario<SesionDeCajaDto>> SesionAsync(Guid sesion, CancellationToken ct = default) =>
        Get<SesionDeCajaDto>($"{Base}/sessions/{sesion}", ct);

    /// <summary>2026-11-23, caja única: la caja del punto de venta de la sesión.</summary>
    public Task<ResultadoDeInventario<CajaUnicaDto>> CajaUnicaAsync(Guid sesion, CancellationToken ct = default) =>
        Get<CajaUnicaDto>($"{Base}/sessions/{sesion}/point-of-sale", ct);

    /// <summary>2026-11-23, caja única: vuelve a intentar abrir la caja del punto de venta vinculada.</summary>
    public Task<ResultadoDeInventario<object>> AbrirCajaDelPuntoDeVentaAsync(Guid sesion, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<object>(HttpMethod.Post, $"{Base}/sessions/{sesion}/point-of-sale/open", null, clave, null, ct);

    public Task<ResultadoDeInventario<SesionDeCajaDto?>> ActualAsync(CancellationToken ct = default) => Get<SesionDeCajaDto?>($"{Base}/sessions/current", ct);

    public Task<ResultadoDeInventario<IReadOnlyList<SesionDeCajaDto>>> SesionesAsync(int? estado = null, Guid? punto = null, DateOnly? dia = null,
        CancellationToken ct = default) =>
        Get<IReadOnlyList<SesionDeCajaDto>>(EnvioDeVentas.ConQuery($"{Base}/sessions",
            EnvioDeVentas.Query(("state", EnvioDeVentas.Texto(estado)), ("point", EnvioDeVentas.Texto(punto)), ("date", EnvioDeVentas.Texto(dia)))), ct);

    public Task<ResultadoDeInventario<SesionDeCajaDto>> AbrirAsync(AbrirSesionRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<SesionDeCajaDto>(HttpMethod.Post, $"{Base}/sessions", r, clave, null, ct);

    public Task<ResultadoDeInventario<EsperadoDeSesionDto>> EsperadoAsync(Guid sesion, CancellationToken ct = default) =>
        Get<EsperadoDeSesionDto>($"{Base}/sessions/{sesion}/expected", ct);

    /// <summary>2026-12-04 (fase 2 de las cajas): el efectivo de las cajas del día y las cajas sueltas del punto de venta.</summary>
    public Task<ResultadoDeInventario<PanoramaDeCajasDto>> PanoramaAsync(DateOnly dia, CancellationToken ct = default) =>
        Get<PanoramaDeCajasDto>(EnvioDeVentas.ConQuery($"{Base}/sessions/overview", EnvioDeVentas.Query(("day", EnvioDeVentas.Texto(dia)))), ct);

    /// <summary>2026-12-01: a dónde puede llevar o de dónde traer efectivo la caja (caja principal, caja fuerte).</summary>
    public Task<ResultadoDeInventario<DestinosDelEfectivoDto>> DestinosAsync(Guid sesion, CancellationToken ct = default) =>
        Get<DestinosDelEfectivoDto>($"{Base}/sessions/{sesion}/cash-destinations", ct);

    /// <summary>2026-12-01: los movimientos de efectivo de la sesión, para el arqueo.</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<MovimientoDeEfectivoDto>>> MovimientosDeEfectivoAsync(Guid sesion, CancellationToken ct = default) =>
        Get<IReadOnlyList<MovimientoDeEfectivoDto>>($"{Base}/sessions/{sesion}/cash-moves", ct);

    /// <summary>
    /// 2026-12-03: los puntos de venta abiertos de la oficina, para el panel de la caja principal. Con <paramref name="deFondo"/> (la pantalla lo refresca
    /// sola) va marcada <see cref="RenovadorDeSesion.DeFondo"/>: no cuenta como actividad de la persona.
    /// </summary>
    public async Task<ResultadoDeInventario<PuntosDeVentaAbiertosDto>> PuntosDeVentaAbiertosAsync(Guid sesion, bool deFondo, CancellationToken ct = default)
    {
        var url = $"{Base}/sessions/{sesion}/points-of-sale";
        if (!deFondo) return await Get<PuntosDeVentaAbiertosDto>(url, ct);
        if (auth.CurrentAccessToken is null) return ResultadoDeInventario<PuntosDeVentaAbiertosDto>.SinToken();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Options.Set(RenovadorDeSesion.DeFondo, true);
            using var resp = await http.SendAsync(req, ct);
            return await ResultadoDeInventario<PuntosDeVentaAbiertosDto>.DesdeAsync(resp, ct);
        }
        catch (HttpRequestException ex)
        {
            return ResultadoDeInventario<PuntosDeVentaAbiertosDto>.ErrorDeRed(ex.Message);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return ResultadoDeInventario<PuntosDeVentaAbiertosDto>.FormatoInesperado(ex.Message);
        }
    }

    /// <summary>2026-12-01: las entregas entre cajas que esta caja tiene por recibir o que entregó y nadie ha recibido.</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<EntregaPorRecibirDto>>> EntregasPorRecibirAsync(Guid sesion, CancellationToken ct = default) =>
        Get<IReadOnlyList<EntregaPorRecibirDto>>($"{Base}/sessions/{sesion}/pending-deliveries", ct);

    /// <summary>2026-12-01: la caja que recibe confirma la entrega con lo que contó.</summary>
    public Task<ResultadoDeInventario<MovimientoDeCajaDto>> RecibirEntregaAsync(Guid sesion, Guid entrega, RecepcionDeEntregaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<MovimientoDeCajaDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/deliveries/{entrega}/receive", r, clave, null, ct);

    /// <summary>2026-12-01: la entrega vuelve entera a quien la entregó (la devuelve quien recibe o la retira quien entregó).</summary>
    /// <summary>2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta: qué salidas admite hoy el rechazo.</summary>
    public Task<ResultadoDeInventario<PoliticaDeRechazoDeEntregasDto>> PoliticaDeRechazoAsync(CancellationToken ct = default) =>
        Get<PoliticaDeRechazoDeEntregasDto>($"{Base}/pos-deliveries/rejection-policy", ct);

    /// <summary>2026-12-19: las entregas del punto de venta por recibir de las oficinas del alcance (Cajas del día).</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>> EntregasDelPuntoDeVentaPorRecibirAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<EntregasDelPuntoDeVentaDeLaOficinaDto>>($"{Base}/pos-deliveries/pending", ct);

    /// <summary>2026-12-19: rechaza una entrega del punto de venta desde la sesión de la caja principal o, sin sesión, desde la oficina.</summary>
    public Task<ResultadoDeInventario<RechazoDeEntregaDto>> RechazarEntregaDelPuntoDeVentaAsync(Guid? sesion, Guid entrega, RechazoDeEntregaRequest r,
        ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<RechazoDeEntregaDto>(HttpMethod.Post, sesion is { } s ? $"{Base}/sessions/{s}/pos-deliveries/{entrega}/reject" : $"{Base}/pos-deliveries/{entrega}/reject",
            r, clave, null, ct);

    public Task<ResultadoDeInventario<MovimientoDeCajaDto>> DevolverEntregaAsync(Guid entrega, DevolucionDeEntregaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<MovimientoDeCajaDto>(HttpMethod.Post, $"{Base}/sessions/deliveries/{entrega}/return", r, clave, null, ct);

    public Task<ResultadoDeInventario<MovimientoDeCajaDto>> MoverAsync(Guid sesion, MovimientoRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<MovimientoDeCajaDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/movements", r, clave, null, ct);

    public Task<ResultadoDeInventario<MovimientoDeCajaDto>> ReclasificarAsync(Guid sesion, ReclasificacionRequest r, ClaveDeOperacion clave, Guid? aprobacion,
        CancellationToken ct = default) =>
        Enviar<MovimientoDeCajaDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/reclassifications", r, clave, aprobacion, ct);

    public Task<ResultadoDeInventario<ArqueoDto>> ContarAsync(Guid sesion, ConteoRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<ArqueoDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/count", r, clave, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<ArqueoDto>>> ArqueosAsync(Guid sesion, CancellationToken ct = default) =>
        Get<IReadOnlyList<ArqueoDto>>($"{Base}/sessions/{sesion}/counts", ct);

    public Task<ResultadoDeInventario<ArqueoDto>> AprobarDiferenciaAsync(Guid sesion, Guid linea, AprobarDiferenciaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<ArqueoDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/differences/{linea}/approve", r, clave, null, ct);

    /// <summary>2026-12-04, <c>Caja.CorreccionDelCuadre</c>: las cajas del cajero cerradas en días abiertos y si puede corregirlas o pedir reabrirlas.</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<CajaCerradaDto>>> MisCajasCerradasAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<CajaCerradaDto>>($"{Base}/sessions/mine/closed", ct);

    public Task<ResultadoDeInventario<ArqueoACorregirDto>> ArqueoACorregirAsync(Guid sesion, CancellationToken ct = default) =>
        Get<ArqueoACorregirDto>($"{Base}/sessions/{sesion}/count-correction", ct);

    public Task<ResultadoDeInventario<ArqueoDto>> CorregirArqueoAsync(Guid sesion, CorregirArqueoRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<ArqueoDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/count-correction", r, clave, null, ct);

    public Task<ResultadoDeInventario<SolicitudDeReaperturaDto>> PedirReaperturaAsync(Guid sesion, PedirReaperturaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<SolicitudDeReaperturaDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/reopen-requests", r, clave, null, ct);

    public Task<ResultadoDeInventario<object>> RetirarReaperturaAsync(Guid solicitud, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<object>(HttpMethod.Post, $"{Base}/sessions/reopen-requests/{solicitud}/withdraw", null, clave, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<SolicitudDeReaperturaDto>>> SolicitudesDeReaperturaAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<SolicitudDeReaperturaDto>>($"{Base}/sessions/reopen-requests", ct);

    public Task<ResultadoDeInventario<SolicitudDeReaperturaDto>> DecidirReaperturaAsync(Guid solicitud, DecidirReaperturaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<SolicitudDeReaperturaDto>(HttpMethod.Post, $"{Base}/sessions/reopen-requests/{solicitud}/decide", r, clave, null, ct);

    public Task<ResultadoDeInventario<ArqueoDto>> CerrarOlvidadaAsync(Guid sesion, CerrarOlvidadaRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<ArqueoDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/close-forgotten", r, clave, null, ct);

    public Task<ResultadoDeInventario<AjusteDeSesionDto>> AjustarAsync(Guid sesion, AjusteRequest r, ClaveDeOperacion clave, Guid? aprobacion,
        CancellationToken ct = default) =>
        Enviar<AjusteDeSesionDto>(HttpMethod.Post, $"{Base}/sessions/{sesion}/adjustments", r, clave, aprobacion, ct);

    public Task<ResultadoDeInventario<ArqueoDto>> ArqueoSorpresivoAsync(SorpresivoRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<ArqueoDto>(HttpMethod.Post, $"{Base}/surprise-counts", r, clave, null, ct);

    public Task<ResultadoDeInventario<CierreDelDiaDto>> CerrarDiaAsync(Guid punto, DateOnly dia, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<CierreDelDiaDto>(HttpMethod.Post, $"{Base}/collection-points/{punto}/days/{dia:yyyy-MM-dd}/close", null, clave, null, ct);

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas, Caja.CierreDelDiaUnico): la lista de verificación del día de la oficina del punto. Sin el cierre único viene con
    /// <c>Applies</c> en falso y el día se cierra punto por punto.
    /// </summary>
    public Task<ResultadoDeInventario<CierreDeLaOficinaDto>> CierreDeLaOficinaAsync(Guid punto, DateOnly dia, CancellationToken ct = default) =>
        Get<CierreDeLaOficinaDto>($"{Base}/collection-points/{punto}/days/{dia:yyyy-MM-dd}/office-close", ct);

    /// <summary>2026-11-26: reabre el día cerrado con su motivo (el supervisor, <c>Receipts.Day.Close</c>).</summary>
    public Task<ResultadoDeInventario<CierreDelDiaDto>> ReabrirDiaAsync(Guid punto, DateOnly dia, string motivo, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<CierreDelDiaDto>(HttpMethod.Post, $"{Base}/collection-points/{punto}/days/{dia:yyyy-MM-dd}/reopen", new { reason = motivo }, clave, null, ct);

    public Task<ResultadoDeInventario<DetalleDeBovedaDto>> BovedaAsync(Guid boveda, CancellationToken ct = default) =>
        Get<DetalleDeBovedaDto>($"{Base}/vaults/{boveda}", ct);

    /// <summary>2026-12-01: las remesas del banco a la bóveda que siguen en tránsito.</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<RemesaPorRecibirDto>>> RemesasPorRecibirAsync(Guid boveda, CancellationToken ct = default) =>
        Get<IReadOnlyList<RemesaPorRecibirDto>>($"{Base}/vaults/{boveda}/incoming-remittances", ct);

    public Task<ResultadoDeInventario<MovimientoDeBovedaDto>> MoverBovedaAsync(Guid boveda, MovimientoDeBovedaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<MovimientoDeBovedaDto>(HttpMethod.Post, $"{Base}/vaults/{boveda}/movements", r, clave, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<CuadreDiarioDto>>> CuadresAsync(Guid? oficina = null, DateOnly? dia = null, CancellationToken ct = default) =>
        Get<IReadOnlyList<CuadreDiarioDto>>(EnvioDeVentas.ConQuery($"{Base}/daily-squares",
            EnvioDeVentas.Query(("branch", EnvioDeVentas.Texto(oficina)), ("date", EnvioDeVentas.Texto(dia)))), ct);

    public Task<ResultadoDeInventario<CuadreDiarioDto>> ExplicarCuadreAsync(Guid cuadre, string explicacion, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<CuadreDiarioDto>(HttpMethod.Post, $"{Base}/daily-squares/{cuadre}/explain", new { explanation = explicacion }, clave, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<FaltanteDeCajeroDto>>> FaltantesAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<FaltanteDeCajeroDto>>($"{Base}/cashier-receivables", ct);

    public Task<ResultadoDeInventario<IReadOnlyList<SobranteDto>>> SobrantesAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<SobranteDto>>($"{Base}/cash-surpluses", ct);

    public Task<ResultadoDeInventario<SobranteDto>> SobranteAIngresoAsync(Guid sobrante, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<SobranteDto>(HttpMethod.Post, $"{Base}/cash-surpluses/{sobrante}/to-income", null, clave, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<DenominacionDeCajaDto>>> DenominacionesAsync(CancellationToken ct = default) =>
        Get<IReadOnlyList<DenominacionDeCajaDto>>("/api/core/cash-denominations", ct);

    // ---- Feature 015, R1, US4 (T0374): los egresos de caja ----
    public Task<ResultadoDeInventario<IReadOnlyList<EgresoDeCajaDto>>> EgresosAsync(Guid? sesion, DateOnly? dia = null, CancellationToken ct = default) =>
        Get<IReadOnlyList<EgresoDeCajaDto>>(EnvioDeVentas.ConQuery($"{Base}/cash-disbursements",
            EnvioDeVentas.Query(("session", EnvioDeVentas.Texto(sesion)), ("date", EnvioDeVentas.Texto(dia)))), ct);

    public Task<ResultadoDeInventario<EgresoDeCajaDto>> EgresarAsync(EgresoRequest r, ClaveDeOperacion clave, Guid? aprobacion, CancellationToken ct = default) =>
        Enviar<EgresoDeCajaDto>(HttpMethod.Post, $"{Base}/cash-disbursements", r, clave, aprobacion, ct);

    /// <summary>2026-12-10: si la foto de la factura del egreso vario es obligatoria.</summary>
    public Task<ResultadoDeInventario<OpcionesDelEgresoVarioDto>> OpcionesDelEgresoVarioAsync(CancellationToken ct = default) =>
        Get<OpcionesDelEgresoVarioDto>($"{Base}/cash-disbursements/misc-expense-options", ct);

    /// <summary>2026-12-10: los egresos de caja por legalizar (con <paramref name="todos"/>, también los legalizados).</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<EgresoPorLegalizarDto>>> EgresosPorLegalizarAsync(bool todos, CancellationToken ct = default) =>
        Get<IReadOnlyList<EgresoPorLegalizarDto>>($"{Base}/cash-disbursements/to-settle?all={(todos ? "true" : "false")}", ct);

    /// <summary>2026-12-04: lo que necesita la consignación de la caja al banco.</summary>
    public Task<ResultadoDeInventario<OpcionesDeConsignacionDto>> OpcionesDeConsignacionAsync(Guid sesion, CancellationToken ct = default) =>
        Get<OpcionesDeConsignacionDto>($"{Base}/cash-disbursements/bank-deposits/options?session={sesion}", ct);

    /// <summary>2026-12-04: la caja consigna efectivo al banco (deja la remesa en tránsito en Tesorería).</summary>
    public Task<ResultadoDeInventario<EgresoDeCajaDto>> ConsignarAsync(ConsignacionRequest r, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<EgresoDeCajaDto>(HttpMethod.Post, $"{Base}/cash-disbursements/bank-deposits", r, clave, null, ct);

    public Task<ResultadoDeInventario<EgresoDeCajaDto>> AnularEgresoAsync(Guid egreso, AnularEgresoRequest r, ClaveDeOperacion clave, Guid? aprobacion,
        CancellationToken ct = default) =>
        Enviar<EgresoDeCajaDto>(HttpMethod.Post, $"{Base}/cash-disbursements/{egreso}/void", r, clave, aprobacion, ct);

    public Task<InvitationApiResult<ArchivoDescargado>> DocumentoDeEgresoAsync(Guid egreso, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Base}/cash-disbursements/{egreso}/document", "egreso.pdf", ct);

    /// <summary>2026-12-03: el comprobante de un movimiento de efectivo de la sesión (entrega, recepción, caja fuerte).</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> DocumentoDeMovimientoAsync(Guid sesion, Guid movimiento, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Base}/sessions/{sesion}/cash-moves/{movimiento}/document", "movimiento-de-efectivo.pdf", ct);

    public Task<InvitationApiResult<ArchivoDescargado>> InformeDeCierreAsync(Guid sesion, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Base}/sessions/{sesion}/close-report", "cierre-de-sesion.pdf", ct);

    public Task<InvitationApiResult<ArchivoDescargado>> InformeDelDiaAsync(Guid punto, DateOnly dia, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Base}/collection-points/{punto}/days/{dia:yyyy-MM-dd}/report", "cierre-del-dia.pdf", ct);

    /// <summary>El desafío para que el aprobador presente decida en el equipo del cajero (api.md §1.4).</summary>
    public Task<ResultadoDeInventario<DesafioDePresenciaDto>> DesafioDePresenciaAsync(Guid solicitud, string correo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<DesafioDePresenciaDto>(HttpMethod.Post, $"{Base}/approvals/{solicitud}/presence-challenge", new DesafioDePresenciaRequest(correo), clave, null, ct);

    /// <summary>La decisión del aprobador presente con su llave o su código.</summary>
    public Task<ResultadoDeInventario<ResultadoDeDecisionDto>> DecidirEnPersonaAsync(Guid solicitud, DecisionEnPersonaRequest r, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<ResultadoDeDecisionDto>(HttpMethod.Post, $"{Base}/approvals/{solicitud}/decide", r, clave, null, ct);

    /// <summary><c>CashSessionState.ClosedWithDifferencePending</c>: cerrada con una diferencia sobre la tolerancia que falta aprobar.</summary>
    public const int EstadoConDiferenciaPorAprobar = 3;

    /// <summary><c>CashSessionState.ForgottenOpen</c>: quedó abierta después de la hora de corte; la cierra el supervisor con testigo.</summary>
    public const int EstadoOlvidada = 5;

    /// <summary>
    /// 2026-11-14: la lista del supervisor (las de hoy más las pendientes de otros días), sin repetir una sesión que venga en dos consultas y
    /// de la más reciente a la más antigua. (nuevo)
    /// </summary>
    public static IReadOnlyList<SesionDeCajaDto> DelDiaYPendientes(IEnumerable<SesionDeCajaDto> sesiones) =>
        sesiones.DistinctBy(s => s.PublicId).OrderByDescending(s => s.BusinessDate).ThenBy(s => s.CollectionPointCode).ThenBy(s => s.CashBoxCode).ToList();

    /// <summary>El estado de una sesión en palabras.</summary>
    public static string Estado(int estado) => estado switch
    {
        1 => "Abierta",
        2 => "Cerrándose",
        3 => "Cerrada con diferencia por aprobar",
        4 => "Cerrada",
        5 => "Olvidada",
        _ => "—",
    };

    /// <summary>La clase de un arqueo en palabras (<c>CashCountKind</c>).</summary>
    public static string ClaseDeArqueo(int clase) => clase switch
    {
        1 => "Cierre",
        2 => "Sorpresivo",
        3 => "Cierre de la caja olvidada",
        4 => "Corrección del cajero",
        _ => "Arqueo",
    };

    /// <summary>El tratamiento de una diferencia en palabras.</summary>
    public static string Tratamiento(int tratamiento) => tratamiento switch
    {
        1 => "A cargo del cajero",
        2 => "Gasto",
        3 => "Sobrante",
        _ => "—",
    };

    private Task<ResultadoDeInventario<T>> Get<T>(string url, CancellationToken ct) => EnvioDeVentas.EnviarAsync<T>(http, auth, HttpMethod.Get, url, null, null, ct);

    private async Task<ResultadoDeInventario<T>> Enviar<T>(HttpMethod metodo, string url, object? cuerpo, ClaveDeOperacion clave, Guid? aprobacion,
        CancellationToken ct)
    {
        if (aprobacion is null) return await EnvioDeVentas.EnviarAsync<T>(http, auth, metodo, url, cuerpo, clave, ct);
        if (auth.CurrentAccessToken is null) return ResultadoDeInventario<T>.SinToken();
        try
        {
            using var req = new HttpRequestMessage(metodo, url);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo, cuerpo.GetType());
            clave.Aplicar(req, new { metodo = metodo.Method, url, cuerpo });
            req.Headers.Add(CabeceraDeAprobacion, aprobacion.Value.ToString());
            using var resp = await http.SendAsync(req, ct);
            var resultado = await ResultadoDeInventario<T>.DesdeAsync(resp, ct);
            if (resultado.IsSuccess) clave.Exito();
            return resultado;
        }
        catch (HttpRequestException ex)
        {
            return ResultadoDeInventario<T>.ErrorDeRed(ex.Message);
        }
    }
}
