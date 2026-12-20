using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Approvals;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Documents;
using IngenIA365ERP.Domain.Sales.Payments;
using MediatR;
using Microsoft.EntityFrameworkCore;

using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;

using IngenIA365ERP.Application.Inventory.Sales.CicloComercial;

namespace IngenIA365ERP.Application.Inventory.Sales;

// ------------------------------------------------------------------------------------------------ los DTO --

/// <summary>Un pago en la lista (§18.1). (nuevo)</summary>
/// <remarks>2026-11-30 (pedido del dueño): lleva el nombre del medio de la cooperativa, que es lo que se muestra; el código queda para cruzar.</remarks>
public sealed record SalesPaymentSummaryDto(string MeansCode, PaymentMeansClass MeansClass, decimal Amount, string? MeansName = null);

/// <summary><c>SalesDocumentSummaryDto</c> (§18.1). (nuevo)</summary>
public sealed record SalesDocumentSummaryDto(
    Guid DocumentPublicId,
    DocumentClass Class,
    string DocumentTypeCode,
    string Prefix,
    long? Number,
    DocumentStatus Status,
    DateOnly OperationDate,
    string? PointOfSaleCode,
    string? CashRegisterCode,
    string CounterpartyName,
    string? SalespersonName,
    decimal Total,
    decimal AmountDue,
    IReadOnlyList<SalesPaymentSummaryDto> Payments,
    PostingMode? PostingMode,
    string? ElectronicStatus,
    bool PendingDelivery,
    bool PendingValidation,
    Guid? CounterpartyPersonPublicId = null,
    DateOnly? ValidUntil = null,
    int UseCount = 0,
    string? InvoicingState = null,
    string? CreatedByName = null,
    string? AnnulledByNote = null,
    bool DianPrintable = false,
    DateTime? ConfirmedAt = null);

/// <summary>
/// 2026-11-12: un documento que nació de éste por el ciclo comercial —la venta o el pedido en que se cargó una cotización (<c>FromOrder</c>)—,
/// con su clase, número, estado y fecha. Los descartados no cuentan. (nuevo)
/// </summary>
public sealed record SalesDocumentUseDto(Guid DocumentPublicId, DocumentClass Class, string? DisplayNumber, DocumentStatus Status, DateOnly OperationDate);

/// <summary>
/// 2026-11-12: el estado de facturación de una remisión confirmada, derivado de sus vínculos (<see cref="VinculosDelCiclo.PendientePorFacturarAsync"/>,
/// sin contadores): <see cref="Pendiente"/> (nada facturado), <see cref="Parcial"/> o <see cref="Facturada"/>; <see cref="PorFacturar"/> filtra las
/// dos primeras. (nuevo)
/// </summary>
public static class EstadoDeFacturacion
{
    public const string Pendiente = "Pending";
    public const string Parcial = "Partial";
    public const string Facturada = "Invoiced";
    public const string PorFacturar = "Open";

    /// <summary>El estado por línea: (cantidad base, lo que le queda por facturar). Sin líneas, facturada.</summary>
    public static string De(IReadOnlyCollection<(decimal Cantidad, decimal Pendiente)> lineas)
    {
        if (lineas.Count == 0 || lineas.All(l => l.Pendiente <= 0m)) return Facturada;
        return lineas.All(l => l.Pendiente >= l.Cantidad) ? Pendiente : Parcial;
    }

    /// <summary>¿El estado cumple el filtro pedido (uno de los tres o <see cref="PorFacturar"/>)?</summary>
    public static bool Cumple(string estado, string filtro) =>
        string.Equals(filtro, PorFacturar, StringComparison.OrdinalIgnoreCase)
            ? estado is Pendiente or Parcial
            : string.Equals(estado, filtro, StringComparison.OrdinalIgnoreCase);
}

/// <summary>2026-11-12: la vigencia de una cotización confirmada para filtrar la lista: <see cref="Vigente"/> o <see cref="Vencida"/>. (nuevo)</summary>
public static class VigenciaDeCotizacion
{
    public const string Vigente = "Valid";
    public const string Vencida = "Expired";
}

/// <summary>La contraparte: la copia fiscal vigente en un confirmado, el maestro en un borrador (§18.1). (nuevo)</summary>
public sealed record SalesCounterpartyDto(Guid PersonPublicId, bool IsFinalConsumer, string Name, string? IdType, string? IdNumber, string? Address, string? Email);

/// <summary>La aprobación de un descuento (§18.1). (nuevo)</summary>
public sealed record SalesDiscountApprovalDto(Guid ApprovalRequestPublicId, string Status);

/// <summary>
/// Un descuento de la línea (§18.1; nuevo). I6 (T875): con <c>source = Promotion</c>, <see cref="PromotionPublicId"/> y el nombre de la
/// promoción (FR-055 «el documento muestra cuál se aplicó»).
/// </summary>
public sealed record SalesLineDiscountDto(DiscountSource Source, decimal? Percent, decimal Amount, bool FromDocumentDiscount, bool IsPriceOverride,
    SalesDiscountApprovalDto? Approval, Guid? PromotionPublicId = null, string? PromotionName = null);

/// <summary>Un impuesto de la línea o una retención del documento (§18.1). (nuevo)</summary>
public sealed record SalesTaxDto(string TaxRateCode, TaxKind Kind, decimal? Rate, decimal? AmountPerUnit, decimal Base, decimal Amount, TaxTreatment Treatment);

/// <summary>
/// Una línea de la venta (§18.1). <see cref="BelowCost"/> no expone el costo. (nuevo) I6 (T893–T897): <see cref="OriginLinePublicId"/> es la
/// línea de la que nace (cotización, pedido o remisión; la pantalla la reenvía al volver a guardar el borrador) y <see cref="Pending"/>, en
/// unidad base, lo que falta por despachar o facturar de la línea de un pedido confirmado o por facturar de la de una remisión confirmada
/// (nulo en las demás clases).
/// </summary>
public sealed record SalesLineDto(
    Guid LinePublicId,
    int LineNumber,
    ReferenciaDto Product,
    UnidadDto Unit,
    decimal Factor,
    decimal Quantity,
    decimal QuantityBase,
    decimal RoundingQuantity,
    decimal ListPrice,
    decimal UnitPrice,
    bool IncludesTaxes,
    ReferenciaDto? PriceList,
    IReadOnlyList<SalesLineDiscountDto> Discounts,
    IReadOnlyList<SalesTaxDto> Taxes,
    decimal Subtotal,
    decimal Total,
    bool BelowCost,
    Guid? OriginLinePublicId = null,
    decimal? Pending = null,
    bool PriceEnteredAtSale = false,
    string? ItemReference = null,
    bool MovesStock = false);

/// <summary>Los totales (§18.1, T26). (nuevo)</summary>
public sealed record SalesTotalsDto(decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal WithholdingTotal, decimal Total, decimal AmountDue);

/// <summary><c>DocumentPaymentDto</c> (§22.4): lo pedido más lo que el servidor deja. Nunca el número de la tarjeta. (nuevo)</summary>
public sealed record DocumentPaymentDto(
    Guid DocumentPaymentPublicId,
    int LineNumber,
    PaymentDirection Direction,
    decimal Amount,
    decimal? Tendered,
    decimal Change,
    string MeansCode,
    PaymentMeansClass MeansClass,
    string? NetworkCode,
    string? AcquirerCode,
    Guid? BankPublicId,
    string? Reference,
    string? AuthorizationCode,
    string? Last4,
    string? BatchNumber,
    Guid? CashSessionPublicId,
    bool PendingValidation,
    CreditOrigin? CreditOrigin,
    VoucherRedemptionStatus? VoucherRedemptionStatus,
    Guid? OwnBankAccountPublicId = null,
    string? OwnBankAccountLabel = null,
    DocumentPaymentCheckDto? Check = null,
    string? MeansName = null);

/// <summary>Feature 022 (T044; FR-048): los datos del cheque guardados en el pago. (nuevo)</summary>
public sealed record DocumentPaymentCheckDto(Guid? BankPublicId, string? BankName, string? Number, string? AccountNumber, DateOnly? IssueDate, bool SamePlace,
    string? DrawerName);

/// <summary>Un mensaje del documento, para ver en qué va sin ir a la bandeja (§18.1). (nuevo)</summary>
public sealed record SalesMessageDto(Guid MessagePublicId, string Type, string Destination, string DeliveryStatus, long? BatchNumber);

/// <summary>Los vínculos (§18.1). (nuevo)</summary>
public sealed record SalesLinksDto(
    DocumentoReferidoDto? Origin,
    DocumentoReferidoDto? Voids,
    DocumentoReferidoDto? VoidedBy,
    IReadOnlyList<DocumentoReferidoDto> Notes,
    DocumentoReferidoDto? ReplacementOf,
    DocumentoReferidoDto? ReplacedBy);

/// <summary>Lo que impediría confirmar un borrador (§18.1). (nuevo)</summary>
public sealed record SalesIssueDto(string Code, string Message, int? LineNumber);

/// <summary>
/// <c>SalesDocumentDto</c> (contracts/api.md §18.1). <c>electronic</c> lo llena I4. (nuevo) I6 (T893–T898): <see cref="ValidUntil"/> es la
/// vigencia de la cotización o el vencimiento de la reserva del pedido; <see cref="CorrectionConceptCode"/>, el concepto de la nota débito;
/// <see cref="Origins"/>, todos los documentos de los que nace (una factura desde remisiones tiene varios; <c>links.origin</c> sólo el
/// primero). <see cref="DocumentDiscountRate"/> (2026-11-13): el descuento al total como fracción (0,05 = 5 %), la de sus filas
/// <c>FromDocumentDiscount</c>; nulo sin descuento al total. La factura de oficina lo vuelve a mostrar al reabrir el borrador: antes no venía
/// y el guardado automático siguiente lo borraba.
/// </summary>
public sealed record SalesDocumentDto(
    Guid DocumentPublicId,
    DocumentClass Class,
    ReferenciaDto DocumentType,
    string Prefix,
    long? Number,
    DocumentStatus Status,
    DateOnly OperationDate,
    DateTime? ConfirmedAt,
    ReferenciaDto? Warehouse,
    ReferenciaDto Branch,
    ReferenciaDto? PointOfSale,
    ReferenciaDto? CashRegister,
    Guid? CashSessionPublicId,
    ReferenciaDto? SalesChannel,
    PostingMode? PostingMode,
    SalesCounterpartyDto? Counterparty,
    ReferenciaDto? Salesperson,
    IReadOnlyList<SalesLineDto> Lines,
    IReadOnlyList<SalesTaxDto> Withholdings,
    SalesTotalsDto Totals,
    IReadOnlyList<DocumentPaymentDto> Payments,
    IReadOnlyList<SalesMessageDto> Messages,
    object? Electronic,
    SalesLinksDto Links,
    UsuarioDto CreatedBy,
    UsuarioDto? ConfirmedBy,
    IReadOnlyList<SalesIssueDto> Issues,
    byte[] RowVersion,
    DateOnly? ValidUntil = null,
    string? CorrectionConceptCode = null,
    IReadOnlyList<DocumentoReferidoDto>? Origins = null,
    IReadOnlyList<SalesDocumentUseDto>? Uses = null,
    bool CanVoid = false,
    decimal? DocumentDiscountRate = null,
    string? Reason = null,
    bool ReturnsGoods = false,
    bool IsFullReversal = false);

// ---------------------------------------------------------------------------------------------- consultas --

/// <summary>
/// La lista de documentos de venta (<c>GET /api/inventory/sales/documents</c>, §18.1; feature 012, I3, T613) con los filtros de la
/// sección; <see cref="PendingDelivery"/> con <see cref="CashSession"/> es la lista «pendientes de entrega» de la caja (§20.3) y
/// <see cref="PendingValidation"/> las que tienen un pago de crédito provisional. Se filtra por alcance: bodega del documento o punto
/// de venta (<see cref="IAlcanceDeInventario"/>). (nuevo)
/// </summary>
public sealed record ListSalesDocumentsQuery(
    DocumentClass? Class = null,
    Guid? DocumentType = null,
    DocumentStatus? Status = null,
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? PointOfSale = null,
    Guid? CashRegister = null,
    Guid? CashSession = null,
    Guid? Person = null,
    Guid? Salesperson = null,
    long? Number = null,
    string? ElectronicStatus = null,
    bool? PendingDelivery = null,
    bool? PendingValidation = null,
    int Page = 1,
    int PageSize = 20,
    string? Validity = null,
    string? Invoicing = null,
    string? Customer = null,
    string? CreatedBy = null,
    Guid? PaymentMeans = null,
    decimal? MinTotal = null,
    decimal? MaxTotal = null,
    IReadOnlyList<DocumentClass>? Classes = null,
    bool? Mine = null,
    Guid? Document = null) : IRequest<Result<PagedResult<SalesDocumentSummaryDto>>>;

/// <summary>
/// 2026-11-12: <see cref="ListSalesDocumentsQuery.Validity"/> filtra las cotizaciones confirmadas vigentes o vencidas a hoy
/// (<see cref="VigenciaDeCotizacion"/>; «Vencida» es derivada, no un estado guardado) y <see cref="ListSalesDocumentsQuery.Invoicing"/> las
/// remisiones confirmadas por su estado de facturación (<see cref="EstadoDeFacturacion"/>, calculado de los vínculos). Cada fila dice además
/// la vigencia, cuántas veces se usó (ventas y pedidos que nacieron de ella, sin los descartados) y el estado de facturación de una remisión.
/// </summary>
/// <remarks>
/// 2026-12-01 (pedido del dueño, «Ventas para reimprimir» del POS): <see cref="ListSalesDocumentsQuery.Classes"/> filtra por varias clases a la vez
/// (<see cref="ListSalesDocumentsQuery.Document"/>: uno solo, la última venta de la caja) y <see cref="ListSalesDocumentsQuery.Mine"/> por quien hizo el documento —el usuario de la petición, por su <c>SEC_Users.Id</c>, no por el
/// nombre—; cada fila dice si su representación DIAN ya se puede imprimir (<see cref="SalesDocumentSummaryDto.DianPrintable"/>: validada y
/// con la representación gráfica guardada) y cuándo se confirmó.
/// </remarks>
public sealed class ListSalesDocumentsQueryHandler(IApplicationDbContext db, IAlcanceDeInventario alcanceDeLaPeticion, IDateTimeService? reloj = null,
    IActorActual? actorActual = null)
    : IRequestHandler<ListSalesDocumentsQuery, Result<PagedResult<SalesDocumentSummaryDto>>>
{
    public async Task<Result<PagedResult<SalesDocumentSummaryDto>>> Handle(ListSalesDocumentsQuery request, CancellationToken ct)
    {
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var ventas = ClasesDeDocumento.DelGrupo(DocumentClassGroup.Sales);
        var consulta = db.InventoryDocuments.AsNoTracking()
            .Where(d => ventas.Contains(d.Class) || (d.Class == DocumentClass.Voiding && db.InventoryDocuments.Any(o => o.Id == d.VoidsDocumentId && ventas.Contains(o.Class))))
            .DocumentosVisibles(alcance, db.DocumentLinks.AsNoTracking(), db.InventoryDocuments.AsNoTracking());

        if (request.Class is { } clase) consulta = consulta.Where(d => d.Class == clase);
        if (request.Document is { } unico) consulta = consulta.Where(d => d.PublicId == unico);
        if (request.Classes is { Count: > 0 } clases)
        {
            var lista = clases.Distinct().ToList();
            consulta = consulta.Where(d => lista.Contains(d.Class));
        }
        if (request.Mine == true)
        {
            var actor = actorActual is null ? null : await actorActual.ObtenerAsync(ct);
            if (actor?.UserId is int yo) consulta = consulta.Where(d => d.CreatedByUserId == yo);
            else consulta = consulta.Where(_ => false);
        }
        if (request.DocumentType is { } tipo) consulta = consulta.Where(d => d.DocumentType!.PublicId == tipo);
        if (request.Status is { } estado) consulta = consulta.Where(d => d.Status == estado);
        if (request.From is { } desde) consulta = consulta.Where(d => d.OperationDate >= desde);
        if (request.To is { } hasta) consulta = consulta.Where(d => d.OperationDate <= hasta);
        if (request.PointOfSale is { } punto) consulta = consulta.Where(d => db.PointsOfSale.Any(p => p.Id == d.PointOfSaleId && p.PublicId == punto));
        if (request.CashRegister is { } caja) consulta = consulta.Where(d => db.CashRegisters.Any(c => c.Id == d.CashRegisterId && c.PublicId == caja));
        if (request.CashSession is { } sesion) consulta = consulta.Where(d => db.CashSessions.Any(s => s.PublicId == sesion
            && (s.Id == d.CashSessionId || db.DocumentPayments.Any(p => p.DocumentId == d.Id && p.CashSessionId == s.Id && !p.IsDeleted))));
        if (request.Person is { } persona) consulta = consulta.Where(d => db.People.Any(p => p.Id == d.CounterpartyPersonId && p.PublicId == persona));
        if (request.Salesperson is { } vendedor) consulta = consulta.Where(d => db.Salespeople.IgnoreQueryFilters().Any(s => s.Id == d.SalespersonId && s.PublicId == vendedor));
        if (request.Number is { } numero) consulta = consulta.Where(d => d.Number == numero);
        // 2026-11-18 (pedido del dueño, buscador de cotizaciones): el cliente por documento o nombre, y quien hizo el documento por su
        // usuario; los dos «contiene», sin distinguir mayúsculas. 2026-11-24: el cliente con la búsqueda común (BusquedaDeClienteDeVenta:
        // los términos en cualquier orden y sin tildes, y también la copia fiscal del documento).
        consulta = consulta.DelCliente(db, request.Customer);
        if (!string.IsNullOrWhiteSpace(request.CreatedBy))
        {
            // 2026-12-20: el usuario por su clave (lo que manda el selector) o, si se escribe, por correo, usuario o nombre (ClavesDeUsuario).
            var quienes = await new IngenIA365ERP.Application.Common.Identidad.ClavesDeUsuario(db).IdsDeFiltroAsync(request.CreatedBy, ct);
            consulta = consulta.Where(d => quienes.Contains(d.CreatedByUserId));
        }
        if (request.PendingValidation is { } pendiente)
            consulta = consulta.Where(d => db.DocumentPayments.Any(p => p.DocumentId == d.Id && !p.IsDeleted && p.PendingValidation) == pendiente);
        // 2026-11-24 (pedido del dueño, filtros de Ventas): los documentos con algún pago del medio elegido y el total en un rango.
        if (request.PaymentMeans is { } medio)
            consulta = consulta.Where(d => db.DocumentPayments.Any(p => p.DocumentId == d.Id && !p.IsDeleted
                && db.PaymentMeans.IgnoreQueryFilters().Any(m => m.Id == p.PaymentMeansId && m.PublicId == medio)));
        if (request.MinTotal is { } minimo) consulta = consulta.Where(d => d.Total >= minimo);
        if (request.MaxTotal is { } maximo) consulta = consulta.Where(d => d.Total <= maximo);
        // I4 (T743): el estado electrónico por la fuente (SourceModule = INV); un estado que no existe no devuelve nada.
        if (!string.IsNullOrWhiteSpace(request.ElectronicStatus))
        {
            if (Enum.TryParse<ElectronicDocumentStatus>(request.ElectronicStatus, ignoreCase: true, out var estadoElectronico))
                consulta = consulta.Where(d => db.ElectronicDocuments.Any(e => e.SourceModule == FuenteDeEmisionDeInventario.Modulo
                    && e.SourceDocumentPublicId == d.PublicId && e.Status == estadoElectronico));
            else
                consulta = consulta.Where(_ => false);
        }

        var hoy = reloj?.HoyLocal ?? DateOnly.FromDateTime(DateTime.Today);
        if (string.Equals(request.Validity, VigenciaDeCotizacion.Vigente, StringComparison.OrdinalIgnoreCase))
            consulta = consulta.Where(d => d.Class == DocumentClass.SalesQuote && d.Status == DocumentStatus.Confirmed && d.ValidUntil != null && d.ValidUntil >= hoy);
        else if (string.Equals(request.Validity, VigenciaDeCotizacion.Vencida, StringComparison.OrdinalIgnoreCase))
            consulta = consulta.Where(d => d.Class == DocumentClass.SalesQuote && d.Status == DocumentStatus.Confirmed && d.ValidUntil != null && d.ValidUntil < hoy);

        var pagina = request.Page < 1 ? 1 : request.Page;
        var tamano = request.PageSize is < 1 or > PageRequest.MaxPageSize ? 20 : request.PageSize;
        List<InventoryDocument> filas;
        long total;
        HashSet<int> entregados;
        Dictionary<int, string>? facturacion = null;
        if (!string.IsNullOrWhiteSpace(request.Invoicing))
        {
            // 2026-11-12: el estado de facturación sale de los vínculos (no hay contadores): se filtra en memoria sobre las remisiones confirmadas.
            var candidatos = await consulta.Where(d => d.Class == DocumentClass.Shipment && d.Status == DocumentStatus.Confirmed)
                .Include(d => d.Lines).OrderByDescending(d => d.OperationDate).ThenByDescending(d => d.Id).Take(2_000).ToListAsync(ct);
            facturacion = await FacturacionAsync(candidatos, ct);
            var filtrados = candidatos.Where(d => EstadoDeFacturacion.Cumple(facturacion[d.Id], request.Invoicing)).ToList();
            total = filtrados.Count;
            filas = filtrados.Skip((pagina - 1) * tamano).Take(tamano).ToList();
            entregados = await EntregadosAsync(filas, ct);
        }
        else if (request.PendingDelivery is { } porEntregar)
        {
            // La primera entrega queda en la auditoría (§20.3): se filtra en memoria sobre los confirmados del POS.
            var candidatos = await consulta.Where(d => d.Status == DocumentStatus.Confirmed && d.PointOfSaleId != null)
                .OrderByDescending(d => d.OperationDate).ThenByDescending(d => d.Id).Take(2_000).ToListAsync(ct);
            entregados = await EntregadosAsync(candidatos, ct);
            var filtrados = candidatos.Where(d => entregados.Contains(d.Id) != porEntregar).ToList();
            total = filtrados.Count;
            filas = filtrados.Skip((pagina - 1) * tamano).Take(tamano).ToList();
        }
        else
        {
            total = await consulta.LongCountAsync(ct);
            filas = await consulta.OrderByDescending(d => d.OperationDate).ThenByDescending(d => d.Id).Skip((pagina - 1) * tamano).Take(tamano).ToListAsync(ct);
            entregados = await EntregadosAsync(filas, ct);
        }

        var ids = filas.Select(d => d.Id).ToList();
        var tipoIds = filas.Select(d => d.DocumentTypeId).Distinct().ToList();
        var tipos = await db.InventoryDocumentTypes.AsNoTracking().Where(t => tipoIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var pagos = (await db.DocumentPayments.AsNoTracking().Where(p => ids.Contains(p.DocumentId) && !p.IsDeleted).ToListAsync(ct)).ToLookup(p => p.DocumentId);
        var nombresDeMedios = await NombresDeMedios.DeAsync(db, pagos.SelectMany(g => g).Select(p => p.PaymentMeansId), ct);
        var puntoIds = filas.Select(d => d.PointOfSaleId).OfType<int>().Distinct().ToList();
        var puntos = await db.PointsOfSale.AsNoTracking().Where(p => puntoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var cajaIds = filas.Select(d => d.CashRegisterId).OfType<int>().Distinct().ToList();
        var cajas = await db.CashRegisters.AsNoTracking().Where(c => cajaIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var personaIds = filas.Select(d => d.CounterpartyPersonId).OfType<int>().Distinct().ToList();
        var personas = await db.People.AsNoTracking().Where(p => personaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => (Nombre: BorradorDelPos.Nombre(p), p.PublicId), ct);
        var vendedorIds = filas.Select(d => d.SalespersonId).OfType<int>().Distinct().ToList();
        var vendedores = await db.Salespeople.IgnoreQueryFilters().AsNoTracking().Where(s => vendedorIds.Contains(s.Id)).Include(s => s.Person)
            .ToDictionaryAsync(s => s.Id, s => BorradorDelPos.Nombre(s.Person), ct);

        var creadorIds = filas.Select(d => d.CreatedByUserId).Distinct().ToList();
        var creadores = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => creadorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);

        var publicos = filas.Select(d => d.PublicId).ToList();
        var estados = await db.ElectronicDocuments.AsNoTracking()
            .Where(e => e.SourceModule == FuenteDeEmisionDeInventario.Modulo && publicos.Contains(e.SourceDocumentPublicId))
            .Select(e => new
            {
                e.SourceDocumentPublicId,
                e.Status,
                ConRepresentacion = db.ElectronicDocumentVersions.Where(v => v.ElectronicDocumentId == e.Id)
                    .OrderByDescending(v => v.VersionNumber).Select(v => v.GraphicPdfAttachmentPublicId).FirstOrDefault() != null,
            }).ToListAsync(ct);
        var estadoDe = estados.GroupBy(e => e.SourceDocumentPublicId).ToDictionary(g => g.Key, g => g.First().Status.ToString());
        var imprimibleDian = estados.Where(e => e.ConRepresentacion && RepresentacionDianDisponible.Validado(e.Status))
            .Select(e => e.SourceDocumentPublicId).ToHashSet();

        // 2026-11-12: cuántas veces se usó cada cotización (ventas y pedidos vivos que nacieron de ella) y el estado de facturación de las remisiones.
        var cotizaciones = filas.Where(d => d.Class == DocumentClass.SalesQuote).Select(d => d.Id).ToList();
        var usos = cotizaciones.Count == 0
            ? new Dictionary<int, int>()
            : (await db.DocumentLinks.AsNoTracking()
                    .Where(l => !l.IsDeleted && l.Kind == DocumentLinkKind.FromOrder && cotizaciones.Contains(l.SourceDocumentId)
                        && l.TargetDocument!.Status != DocumentStatus.Discarded)
                    .Select(l => new { l.SourceDocumentId, l.TargetDocumentId }).ToListAsync(ct))
                .GroupBy(l => l.SourceDocumentId).ToDictionary(g => g.Key, g => g.Select(x => x.TargetDocumentId).Distinct().Count());
        if (facturacion is null)
        {
            var remisiones = filas.Where(d => d.Class == DocumentClass.Shipment && d.Status == DocumentStatus.Confirmed).Select(d => d.Id).ToList();
            facturacion = remisiones.Count == 0
                ? new Dictionary<int, string>()
                : await FacturacionAsync(await db.InventoryDocuments.AsNoTracking().Include(d => d.Lines).Where(d => remisiones.Contains(d.Id)).ToListAsync(ct), ct);
        }

        // 2026-11-30 (pedido del dueño): una venta electrónica no cambia de estado al anularse —la anula su nota crédito total confirmada— y la lista
        // la seguía mostrando sólo «Confirmada». Ahora dice con qué nota quedó anulada.
        var confirmadas = filas.Where(d => d.Status == DocumentStatus.Confirmed).Select(d => d.Id).ToList();
        var anuladaCon = confirmadas.Count == 0
            ? new Dictionary<int, string>()
            : (await db.DocumentLinks.AsNoTracking()
                    .Where(l => !l.IsDeleted && l.Kind == DocumentLinkKind.NoteOf && confirmadas.Contains(l.SourceDocumentId)
                        && l.TargetDocument!.Status == DocumentStatus.Confirmed && l.TargetDocument.IsFullReversal)
                    .Select(l => new { l.SourceDocumentId, NotaId = l.TargetDocument!.Id, l.TargetDocument.Prefix, l.TargetDocument.Number }).ToListAsync(ct))
                .GroupBy(x => x.SourceDocumentId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.NotaId).Select(x => VistaDeDocumentos.NumeroVisible(x.Prefix, x.Number) ?? string.Empty).First());

        var items = filas.Select(d => new SalesDocumentSummaryDto(
            d.PublicId, d.Class, tipos.GetValueOrDefault(d.DocumentTypeId) ?? string.Empty, d.Prefix, d.Number, d.Status, d.OperationDate,
            d.PointOfSaleId is int p ? puntos.GetValueOrDefault(p) : null,
            d.CashRegisterId is int c ? cajas.GetValueOrDefault(c) : null,
            d.CounterpartyPersonId is int per ? (personas.TryGetValue(per, out var nombre) ? nombre.Nombre : string.Empty) : "Consumidor final",
            d.SalespersonId is int v ? vendedores.GetValueOrDefault(v) : null,
            d.Total, d.AmountDue,
            pagos[d.Id].Where(x => x.Direction == PaymentDirection.Received || d.Class != DocumentClass.Voiding).OrderBy(x => x.LineNumber)
                .Select(x => new SalesPaymentSummaryDto(x.MeansCode, x.MeansClass, x.Amount, nombresDeMedios.GetValueOrDefault(x.PaymentMeansId))).ToList(),
            d.PostingMode, estadoDe.GetValueOrDefault(d.PublicId),
            d.Status == DocumentStatus.Confirmed && d.PointOfSaleId is not null && !entregados.Contains(d.Id),
            pagos[d.Id].Any(x => x.PendingValidation),
            d.CounterpartyPersonId is int cp && personas.TryGetValue(cp, out var persona) ? persona.PublicId : null,
            d.ValidUntil, usos.GetValueOrDefault(d.Id), facturacion.GetValueOrDefault(d.Id), creadores.GetValueOrDefault(d.CreatedByUserId),
            anuladaCon.GetValueOrDefault(d.Id), imprimibleDian.Contains(d.PublicId), d.ConfirmedAt)).ToList();
        return Result.Success(new PagedResult<SalesDocumentSummaryDto>(items, pagina, tamano, total));
    }

    /// <summary>
    /// 2026-11-12: el estado de facturación de cada remisión (<see cref="EstadoDeFacturacion"/>) por lo que le queda por facturar a cada línea
    /// (<see cref="VinculosDelCiclo.PendientePorFacturarAsync"/>: facturas vigentes, más lo que devolvieron las notas crédito).
    /// </summary>
    private async Task<Dictionary<int, string>> FacturacionAsync(IReadOnlyList<InventoryDocument> remisiones, CancellationToken ct)
    {
        var lineas = remisiones.SelectMany(r => r.Lines).Where(l => !l.IsDeleted).ToList();
        var pendiente = await new VinculosDelCiclo(db, null!).PendientePorFacturarAsync(lineas, 0, ct);
        return remisiones.ToDictionary(r => r.Id, r => EstadoDeFacturacion.De(r.Lines.Where(l => !l.IsDeleted)
            .Select(l => (l.QuantityBase, pendiente.GetValueOrDefault(l.Id))).ToList()));
    }

    /// <summary>
    /// Los documentos que ya tuvieron su primera entrega. Un documento electrónico (I4, T743) se entrega cuando su documento electrónico lo
    /// anota (<c>DeliveredAt</c>: el cobro que validó en línea o la primera entrega después); uno rechazado o cancelado no se entrega nunca y
    /// no queda pendiente. Los demás, por el evento <c>Inventory.Document.Delivered</c> de la auditoría.
    /// </summary>
    private async Task<HashSet<int>> EntregadosAsync(IReadOnlyList<InventoryDocument> documentos, CancellationToken ct)
    {
        if (documentos.Count == 0) return [];
        var publicos = documentos.Select(d => d.PublicId).ToList();
        var electronicos = await db.ElectronicDocuments.AsNoTracking()
            .Where(e => e.SourceModule == FuenteDeEmisionDeInventario.Modulo && publicos.Contains(e.SourceDocumentPublicId))
            .Select(e => new { e.SourceDocumentPublicId, e.DeliveredAt, e.Status }).ToListAsync(ct);
        var porElectronico = electronicos.GroupBy(e => e.SourceDocumentPublicId).ToDictionary(g => g.Key, g => g.First());
        var resueltos = documentos.Where(d => porElectronico.TryGetValue(d.PublicId, out var e)
                && (e.DeliveredAt is not null || e.Status is ElectronicDocumentStatus.Rejected or ElectronicDocumentStatus.CancelledWithoutReplacement))
            .Select(d => d.Id).ToHashSet();
        documentos = documentos.Where(d => !porElectronico.ContainsKey(d.PublicId)).ToList();
        if (documentos.Count == 0) return resueltos;
        // !Forwarded: ver AuditoriaDelPuntoDeVenta.ExisteAsync (sólo las pendientes conservan la carga; usa el índice de pendientes).
        var cargas = await db.AuditOutbox.AsNoTracking()
            .Where(e => !e.Forwarded && e.Module == ModuloDeAuditoria.Inventory && e.PayloadJson != null && e.PayloadJson.Contains(AuditEventTypes.InventoryDocumentDelivered))
            .Select(e => e.PayloadJson!).ToListAsync(ct);
        var entregados = cargas.Select(AuditoriaEncadenada.LeerCarga).Where(e => e.Action == AuditEventTypes.InventoryDocumentDelivered)
            .Select(e => e.EntityPublicId).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        resueltos.UnionWith(documentos.Where(d => entregados.Contains(d.PublicId.ToString())).Select(d => d.Id));
        return resueltos;
    }
}

/// <summary>
/// El documento de venta (<c>GET /api/inventory/sales/documents/{id}</c>, §18.1; feature 012, I3, T613): cabecera, contraparte (la
/// copia fiscal vigente si está confirmado), vendedor, líneas con descuentos y su aprobación, impuestos, retenciones, pagos
/// (<see cref="DocumentPaymentDto"/>), el estado de cada mensaje leído de <c>COR_IntegrationMessageDeliveries</c>, vínculos e
/// <c>issues</c>. <c>belowCost</c> no expone el costo: el costo exige <c>Inventory.Costs.Read</c> y aquí no viaja. Fuera del alcance
/// (<see cref="IAlcanceDeInventario"/>) o de otro grupo, el mismo 404. (nuevo)
/// </summary>
public sealed record GetSalesDocumentQuery(Guid DocumentPublicId) : IRequest<Result<SalesDocumentDto>>;

public sealed class GetSalesDocumentQueryHandler(IApplicationDbContext db, VistaDeDocumentos vista, IAlcanceDeInventario alcanceDeLaPeticion)
    : IRequestHandler<GetSalesDocumentQuery, Result<SalesDocumentDto>>
{
    public async Task<Result<SalesDocumentDto>> Handle(GetSalesDocumentQuery request, CancellationToken ct)
    {
        _ = alcanceDeLaPeticion;
        var d = await vista.BuscarAsync(request.DocumentPublicId, DocumentClassGroup.Sales, seguir: false, ct);
        if (d is null) return Result.Failure<SalesDocumentDto>(InventoryErrors.DocumentNotFound());

        var tipo = d.DocumentType ?? await db.InventoryDocumentTypes.AsNoTracking().FirstAsync(t => t.Id == d.DocumentTypeId, ct);
        var bodega = d.WarehouseId is int w ? await db.Warehouses.AsNoTracking().Where(x => x.Id == w).Select(x => new ReferenciaDto(x.PublicId, x.Code, x.Name)).FirstOrDefaultAsync(ct) : null;
        var sucursal = await db.Branches.AsNoTracking().Where(b => b.Id == d.BranchId).Select(b => new ReferenciaDto(b.PublicId, b.LegacyCode ?? string.Empty, b.Name)).FirstOrDefaultAsync(ct)
            ?? new ReferenciaDto(Guid.Empty, string.Empty, string.Empty);
        var punto = d.PointOfSaleId is int p ? await db.PointsOfSale.AsNoTracking().Where(x => x.Id == p).Select(x => new ReferenciaDto(x.PublicId, x.Code, x.Name)).FirstOrDefaultAsync(ct) : null;
        var caja = d.CashRegisterId is int c ? await db.CashRegisters.AsNoTracking().Where(x => x.Id == c).Select(x => new ReferenciaDto(x.PublicId, x.Code, x.Name)).FirstOrDefaultAsync(ct) : null;
        Guid? sesion = d.CashSessionId is int s ? await db.CashSessions.AsNoTracking().Where(x => x.Id == s).Select(x => (Guid?)x.PublicId).FirstOrDefaultAsync(ct) : null;
        var canal = d.SalesChannelId is int sc ? await db.SalesChannels.AsNoTracking().Where(x => x.Id == sc).Select(x => new ReferenciaDto(x.PublicId, x.Code, x.Name)).FirstOrDefaultAsync(ct) : null;
        var vendedor = d.SalespersonId is int v
            ? await db.Salespeople.IgnoreQueryFilters().AsNoTracking().Include(x => x.Person).Where(x => x.Id == v).FirstOrDefaultAsync(ct)
            : null;

        var contraparte = await ContraparteAsync(d, ct);
        var lineas = await LineasAsync(d, ct);
        var impuestos = await db.DocumentTaxLines.AsNoTracking().Where(t => t.DocumentId == d.Id).ToListAsync(ct);
        var retenciones = impuestos.Where(t => t.Treatment is TaxTreatment.WithholdingSuffered or TaxTreatment.WithholdingApplied)
            .Select(t => new SalesTaxDto(t.TaxRateCode, t.Kind, t.Rate, t.AmountPerUnit, t.Base, t.Amount, t.Treatment)).ToList();
        var pagos = await PagosAsync(d, ct);
        var mensajes = (await vista.MensajesAsync(d.PublicId, ct))
            .Select(m => new SalesMessageDto(m.MessagePublicId, m.Type, m.Destination, m.DeliveryStatus.ToString(), null)).ToList();
        var creador = await Usuario(d.CreatedByUserId, ct);
        var confirmador = d.ConfirmedByUserId is int cu ? await Usuario(cu, ct) : null;

        return Result.Success(new SalesDocumentDto(
            d.PublicId, d.Class, new ReferenciaDto(tipo.PublicId, tipo.Code, tipo.Name), d.Prefix, d.Number, d.Status, d.OperationDate, d.ConfirmedAt,
            bodega, sucursal, punto, caja, sesion, canal, d.PostingMode, contraparte,
            vendedor is null ? null : new ReferenciaDto(vendedor.PublicId, string.Empty, BorradorDelPos.Nombre(vendedor.Person)),
            lineas, retenciones, new SalesTotalsDto(d.Subtotal, d.DiscountTotal, d.TaxTotal, d.WithholdingTotal, d.Total, d.AmountDue),
            pagos, mensajes,
            await EstadoElectronicoDeInventario.DeAsync(db, d.PublicId, ct) is { } electronico ? Pos.EsperaEnLineaDelPos.Bloque(electronico, 0, null) : null,
            await VinculosAsync(d, ct), creador, confirmador, await IssuesAsync(d, vendedor, pagos, ct), d.RowVersion ?? [],
            d.ValidUntil, d.CorrectionConceptCode, await OrigenesAsync(d, ct), await UsosAsync(d, ct),
            // 2026-11-12: «Anular» lo decide la regla de la clase (un fiscal electrónico se corrige con su nota), no la pantalla.
            d.Status == DocumentStatus.Confirmed && ClasesDeDocumento.SeAnulaConAnulacion(d.Class),
            TasaDelDescuentoAlTotal(lineas),
            // 2026-11-30: la nota en borrador vuelve a la pantalla con lo que ya tenía (motivo, anulación total y devolución): antes se perdía.
            d.Reason, d.ReturnsGoods, d.IsFullReversal));
    }

    /// <summary>
    /// 2026-11-13: la fracción del descuento al total. Todas sus filas llevan la misma (<c>DescuentoPorTotal.Rate</c>: el descuento sobre la
    /// suma de los netos de las líneas que lo reciben); nulo si no hay.
    /// </summary>
    public static decimal? TasaDelDescuentoAlTotal(IReadOnlyList<SalesLineDto> lineas) =>
        lineas.SelectMany(l => l.Discounts).Where(x => x.FromDocumentDiscount && x.Percent is > 0m).Select(x => x.Percent).FirstOrDefault();

    /// <summary>
    /// 2026-11-12: dónde se usó una cotización —las ventas y los pedidos que nacieron de ella (<c>FromOrder</c>)—, sin los descartados. Vacío
    /// en las demás clases.
    /// </summary>
    private async Task<IReadOnlyList<SalesDocumentUseDto>> UsosAsync(InventoryDocument d, CancellationToken ct)
    {
        if (d.Class != DocumentClass.SalesQuote) return [];
        var destinos = await db.DocumentLinks.AsNoTracking()
            .Where(l => !l.IsDeleted && l.SourceDocumentId == d.Id && l.Kind == DocumentLinkKind.FromOrder)
            .Select(l => l.TargetDocumentId).Distinct().ToListAsync(ct);
        if (destinos.Count == 0) return [];
        return (await db.InventoryDocuments.AsNoTracking().Where(o => destinos.Contains(o.Id) && o.Status != DocumentStatus.Discarded)
                .OrderBy(o => o.Id).ToListAsync(ct))
            .Select(o => new SalesDocumentUseDto(o.PublicId, o.Class, VistaDeDocumentos.NumeroVisible(o.Prefix, o.Number), o.Status, o.OperationDate)).ToList();
    }

    private async Task<SalesCounterpartyDto?> ContraparteAsync(InventoryDocument d, CancellationToken ct)
    {
        if (d.CounterpartyPersonId is not int personaId) return null;
        var persona = await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == personaId, ct);
        if (persona is null) return null;
        var final = await BorradorDeVenta.EsConsumidorFinalAsync(db, d, ct);
        if (d.Status is DocumentStatus.Confirmed or DocumentStatus.Voided
            && await db.DocumentPartySnapshots.AsNoTracking().Where(x => x.DocumentId == d.Id).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct) is { } foto)
            return new SalesCounterpartyDto(persona.PublicId, final, foto.LegalName, foto.DianIdTypeCode, foto.TaxId, foto.Address, foto.Email);
        return new SalesCounterpartyDto(persona.PublicId, final, BorradorDelPos.Nombre(persona), persona.IdType, persona.TaxId, persona.Address, persona.Email);
    }

    private async Task<IReadOnlyList<SalesLineDto>> LineasAsync(InventoryDocument d, CancellationToken ct)
    {
        var vivas = d.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var productoIds = vivas.Select(l => l.ProductId).Distinct().ToList();
        var productos = await db.Products.AsNoTracking().Where(p => productoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new ReferenciaDto(p.PublicId, p.Code, p.Name), ct);
        // 2026-11-17: la pantalla relee el precio de una línea de precio digitado en la venta desde su precio de lista (no hay descuento).
        // 2026-11-30: y sabe qué líneas mueven existencias (todo menos los servicios), para avisar al anular sin devolución.
        var marcas = await db.Products.AsNoTracking().Where(p => productoIds.Contains(p.Id))
            .Select(p => new { p.Id, p.PriceEnteredAtSale, p.Kind }).ToListAsync(ct);
        var dePrecioLibre = marcas.Where(p => p.PriceEnteredAtSale).Select(p => p.Id).ToHashSet();
        var mueveExistencias = marcas.Where(p => p.Kind != ProductKind.Service).Select(p => p.Id).ToHashSet();
        var unidadIds = vivas.Select(l => l.UnitId).Distinct().ToList();
        var unidades = await db.UnitsOfMeasure.AsNoTracking().Where(u => unidadIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => new UnidadDto(u.PublicId, u.Code), ct);
        var listaIds = vivas.Select(l => l.PriceListId).OfType<int>().Distinct().ToList();
        var listas = await db.PriceLists.AsNoTracking().Where(p => listaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new ReferenciaDto(p.PublicId, p.Code, p.Name), ct);
        var lineaIds = vivas.Select(l => l.Id).ToList();
        var descuentos = await db.DocumentLineDiscounts.AsNoTracking().Where(x => lineaIds.Contains(x.DocumentLineId) && !x.IsDeleted).ToListAsync(ct);
        var fuentes = descuentos.Where(x => x.RequiresApproval).Select(x => x.PublicId).ToList();
        var promocionIds = descuentos.Select(x => x.PromotionId).OfType<int>().Distinct().ToList();
        var promociones = await db.Promotions.AsNoTracking().Where(p => promocionIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.PublicId, p.Name), ct);
        var solicitudes = await db.ApprovalRequests.AsNoTracking()
            .Where(r => r.SourceType == ApprovalSourceTypes.DocumentLineDiscount && fuentes.Contains(r.SourcePublicId) && r.Status != ApprovalRequestStatus.Cancelled)
            .Select(r => new { r.SourcePublicId, r.PublicId, r.Status, r.Id }).ToListAsync(ct);
        var impuestos = await db.DocumentTaxLines.AsNoTracking().Where(t => t.DocumentId == d.Id && t.DocumentLineId != null).ToListAsync(ct);

        // Bajo costo: confirmada, contra el costo con que salió; en borrador, contra el promedio vigente. Nunca se expone el costo.
        var costos = await db.CostStates.AsNoTracking().Where(x => productoIds.Contains(x.ProductId) && x.ScopeWarehouseId == 0)
            .ToDictionaryAsync(x => x.ProductId, x => x.AverageCost, ct);
        // I6: la línea origen de cada una y lo pendiente de las líneas de un pedido o una remisión confirmados.
        var origenDeLinea = (await db.DocumentLineLinks.AsNoTracking()
                .Where(x => !x.IsDeleted && lineaIds.Contains(x.TargetLineId) && !x.DocumentLink!.IsDeleted)
                .Select(x => new { x.TargetLineId, x.SourceLine!.PublicId, x.DocumentLink!.Id })
                .ToListAsync(ct))
            .GroupBy(x => x.TargetLineId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First().PublicId);
        var pendiente = await PendienteAsync(d, vivas, ct);

        return vivas.Select(l =>
        {
            var costo = l.UnitCost ?? costos.GetValueOrDefault(l.ProductId);
            var bajo = costo > 0m && l.QuantityBase > 0m && l.NetAmount / l.QuantityBase < costo;
            var deLinea = impuestos.Where(t => t.DocumentLineId == l.Id).Select(t => new SalesTaxDto(t.TaxRateCode, t.Kind, t.Rate, t.AmountPerUnit, t.Base, t.Amount, t.Treatment)).ToList();
            return new SalesLineDto(l.PublicId, l.LineNumber, productos[l.ProductId], unidades[l.UnitId], l.Factor, l.Quantity, l.QuantityBase, l.RoundingQuantity,
                l.ListPrice ?? l.UnitPrice, l.UnitPrice, l.ListPriceIncludesTaxes, l.PriceListId is int li ? listas.GetValueOrDefault(li) : null,
                descuentos.Where(x => x.DocumentLineId == l.Id).OrderBy(x => x.Sequence).Select(x =>
                {
                    var solicitud = solicitudes.Where(r => r.SourcePublicId == x.PublicId).OrderByDescending(r => r.Id).FirstOrDefault();
                    var promocion = x.PromotionId is int pid ? promociones.GetValueOrDefault(pid) : default;
                    return new SalesLineDiscountDto(x.Source, x.Rate, x.Amount, x.FromDocumentDiscount, x.IsPriceOverride,
                        solicitud is null ? null : new SalesDiscountApprovalDto(solicitud.PublicId, solicitud.Status.ToString()),
                        promocion.PublicId == Guid.Empty ? null : promocion.PublicId, promocion.Name);
                }).ToList(),
                deLinea, l.NetAmount, l.NetAmount + deLinea.Where(t => t.Treatment == TaxTreatment.Generated).Sum(t => t.Amount), bajo,
                origenDeLinea.TryGetValue(l.Id, out var origen) ? origen : null,
                pendiente?.TryGetValue(l.Id, out var queda) == true ? queda : null,
                dePrecioLibre.Contains(l.ProductId), l.ItemReference, mueveExistencias.Contains(l.ProductId));
        }).ToList();
    }

    /// <summary>
    /// I6: lo pendiente de cada línea por los vínculos del ciclo (<see cref="VinculosDelCiclo"/>, que no guarda contadores): por despachar o
    /// facturar en un pedido confirmado, por facturar en una remisión confirmada; nulo en las demás. El reloj no hace falta para leer.
    /// </summary>
    private async Task<IReadOnlyDictionary<int, decimal>?> PendienteAsync(InventoryDocument d, IReadOnlyCollection<InventoryDocumentLine> lineas, CancellationToken ct)
    {
        if (d.Status != DocumentStatus.Confirmed || lineas.Count == 0) return null;
        var vinculos = new VinculosDelCiclo(db, null!);
        return d.Class switch
        {
            DocumentClass.SalesOrder => await vinculos.PendientePorDespacharAsync(lineas, 0, ct),
            DocumentClass.Shipment => await vinculos.PendientePorFacturarAsync(lineas, 0, ct),
            _ => null,
        };
    }

    /// <summary>I6: todos los documentos de los que nace éste (cotización, pedidos, remisiones o la factura de la nota débito).</summary>
    private async Task<IReadOnlyList<DocumentoReferidoDto>> OrigenesAsync(InventoryDocument d, CancellationToken ct)
    {
        var kinds = new[] { DocumentLinkKind.FromOrder, DocumentLinkKind.DispatchOf, DocumentLinkKind.FromShipment, DocumentLinkKind.NoteOf };
        var ids = await db.DocumentLinks.AsNoTracking().Where(l => !l.IsDeleted && l.TargetDocumentId == d.Id && kinds.Contains(l.Kind))
            .Select(l => l.SourceDocumentId).Distinct().ToListAsync(ct);
        if (ids.Count == 0) return [];
        return (await db.InventoryDocuments.AsNoTracking().Where(o => ids.Contains(o.Id)).OrderBy(o => o.Id).ToListAsync(ct))
            .Select(o => new DocumentoReferidoDto(o.PublicId, VistaDeDocumentos.NumeroVisible(o.Prefix, o.Number))).ToList();
    }

    private async Task<IReadOnlyList<DocumentPaymentDto>> PagosAsync(InventoryDocument d, CancellationToken ct)
    {
        var pagos = await db.DocumentPayments.AsNoTracking().Where(p => p.DocumentId == d.Id && !p.IsDeleted).OrderBy(p => p.LineNumber).ToListAsync(ct);
        var ids = pagos.Select(p => p.Id).ToList();
        var bonos = (await db.VoucherRedemptions.AsNoTracking().Where(v => ids.Contains(v.DocumentPaymentId)).ToListAsync(ct))
            .GroupBy(v => v.DocumentPaymentId).ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Id).First().Status);
        var sesionIds = pagos.Select(p => p.CashSessionId).OfType<int>().Distinct().ToList();
        var sesiones = await db.CashSessions.AsNoTracking().Where(s => sesionIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.PublicId, ct);
        var bancoIds = pagos.Select(p => p.BankId).Concat(pagos.Select(p => p.CheckBankId)).OfType<int>().Distinct().ToList();
        var bancos = await db.Banks.AsNoTracking().Where(b => bancoIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.PublicId, ct);
        var nombresDeMedios = await NombresDeMedios.DeAsync(db, pagos.Select(p => p.PaymentMeansId), ct);
        return pagos.Select(p => new DocumentPaymentDto(p.PublicId, p.LineNumber, p.Direction, p.Amount, p.AmountTendered, p.ChangeGiven ?? 0m, p.MeansCode,
            p.MeansClass, p.CardNetworkCode, p.CardAcquirerCode, p.BankId is int b ? bancos.GetValueOrDefault(b) : null, p.Reference, p.AuthorizationCode,
            p.Last4, p.TerminalBatchNumber, p.CashSessionId is int s ? sesiones.GetValueOrDefault(s) : null, p.PendingValidation, p.CreditOrigin,
            bonos.TryGetValue(p.Id, out var estado) ? estado : null, p.OwnBankAccountPublicId, p.OwnBankAccountLabel,
            p.MeansClass == PaymentMeansClass.Check
                ? new DocumentPaymentCheckDto(p.CheckBankId is int cb ? bancos.GetValueOrDefault(cb) : null, p.CheckBankName, p.CheckNumber, p.CheckAccountNumber,
                    p.CheckIssueDate, p.CheckSamePlace ?? false, p.CheckDrawerName)
                : null,
            nombresDeMedios.GetValueOrDefault(p.PaymentMeansId))).ToList();
    }

    private async Task<SalesLinksDto> VinculosAsync(InventoryDocument d, CancellationToken ct)
    {
        var vinculos = await db.DocumentLinks.AsNoTracking().Where(l => !l.IsDeleted && (l.SourceDocumentId == d.Id || l.TargetDocumentId == d.Id))
            .Select(l => new { l.SourceDocumentId, l.TargetDocumentId, l.Kind }).ToListAsync(ct);
        var ids = vinculos.SelectMany(l => new[] { l.SourceDocumentId, l.TargetDocumentId }).Append(d.VoidsDocumentId ?? 0).Append(d.VoidedByDocumentId ?? 0)
            .Where(i => i != 0 && i != d.Id).Distinct().ToList();
        var otros = await db.InventoryDocuments.AsNoTracking().Where(o => ids.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => new DocumentoReferidoDto(o.PublicId, VistaDeDocumentos.NumeroVisible(o.Prefix, o.Number)), ct);
        DocumentoReferidoDto? De(int? id) => id is int i && otros.TryGetValue(i, out var r) ? r : null;
        return new SalesLinksDto(
            De(vinculos.FirstOrDefault(l => l.TargetDocumentId == d.Id && l.Kind is DocumentLinkKind.NoteOf or DocumentLinkKind.FromShipment or DocumentLinkKind.FromOrder)?.SourceDocumentId),
            De(d.VoidsDocumentId),
            De(d.VoidedByDocumentId),
            vinculos.Where(l => l.SourceDocumentId == d.Id && l.Kind == DocumentLinkKind.NoteOf).Select(l => De(l.TargetDocumentId)).OfType<DocumentoReferidoDto>().Distinct().ToList(),
            De(vinculos.FirstOrDefault(l => l.TargetDocumentId == d.Id && l.Kind == DocumentLinkKind.ReplacementOf)?.SourceDocumentId),
            De(vinculos.FirstOrDefault(l => l.SourceDocumentId == d.Id && l.Kind == DocumentLinkKind.ReplacementOf)?.TargetDocumentId));
    }

    /// <summary>Lo que hoy impediría confirmar un borrador: el vendedor, los pagos (sin su sesión) y lo común del tipo.</summary>
    private async Task<IReadOnlyList<SalesIssueDto>> IssuesAsync(InventoryDocument d, Domain.Entities.Inventory.Salesperson? vendedor,
        IReadOnlyList<DocumentPaymentDto> pagos, CancellationToken ct)
    {
        if (d.Status != DocumentStatus.Draft) return [];
        var issues = new List<SalesIssueDto>();
        if (vendedor is { } v && (v.IsDeleted || v.Person.IsDeleted))
            issues.Add(new SalesIssueDto(ErroresDelPos.SalespersonInvalidCode, ErroresDelPos.SalespersonInvalid().Message, null));
        if (d.Lines.All(l => l.IsDeleted)) issues.Add(new SalesIssueDto(InventoryErrors.Empty().Code, InventoryErrors.Empty().Message, null));
        // La cotización, el pedido y la remisión no cobran: confirmarlos no mira pagos y el aviso tampoco (antes la cotización decía
        // «los pagos no suman» sin tener dónde registrarlos).
        // 2026-11-12: sin pagos registrados el aviso no dice nada que la persona no sepa —todavía no cobró— y tapaba los avisos que sí
        // importan mientras armaba la factura. Confirmar sin pagos sigue rechazado (ValidadorDePagos, Payments.TotalMismatch).
        if (RutasDeVenta.Cobra(d.Class))
        {
            var direccion = NotasDeVenta.EsNota(d.Class) ? PaymentDirection.Refunded : PaymentDirection.Received;
            var registrados = pagos.Where(p => p.Direction == direccion).ToList();
            if (registrados.Count > 0 && registrados.Sum(p => p.Amount) != d.AmountDue)
                issues.Add(new SalesIssueDto(ValidadorDePagos.TotalMismatch, "Los pagos no suman exactamente el valor a pagar.", null));
        }
        if (d.Class == DocumentClass.SalesQuote && d.ValidUntil is null)
            issues.Add(new SalesIssueDto(InventoryErrors.FieldRequired(Documents.Efectos.EfectoDeCotizacion.CampoVigencia).Code, "Falta «Vigente hasta».", null));
        await Task.CompletedTask;
        return issues;
    }

    private async Task<UsuarioDto> Usuario(int userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => new UsuarioDto(u.PublicId, u.Username)).FirstOrDefaultAsync(ct)
        ?? new UsuarioDto(null, string.Empty);
}

// ------------------------------------------------------------------------------------------ el crédito (US6) --

/// <summary>La aprobación del crédito de un pago (§23.2). (nuevo)</summary>
public sealed record CreditPaymentApprovalDto(Guid ApprovalRequestPublicId, string Status, string? ApprovedByName, int? Level, DateTime? DecidedAt);

/// <summary>Un pago de crédito con sus condiciones, su aprobación y su sello (§23.2). (nuevo)</summary>
public sealed record CreditPaymentDto(
    Guid DocumentPaymentPublicId,
    string MeansCode,
    PaymentMeansClass MeansClass,
    decimal Amount,
    short? Installments,
    short? TermDays,
    short? PeriodicityDays,
    DateOnly? FirstDueDate,
    DateOnly? FinalDueDate,
    string? SuggestedLineCode,
    bool PendingValidation,
    CreditOrigin? CreditOrigin,
    CreditPaymentApprovalDto? Approval)
{
    /// <summary>Feature 013 (T0598): el número reservado en Cartera al confirmar (nulo si no hubo reserva, D26).</summary>
    public string? ReservedLoanNumber { get; init; }

    /// <summary>Feature 013 (T0598, T18): la última respuesta de Cartera para este pago; nula mientras no llegue.</summary>
    public LendingObligationResponseDto? LendingObligation { get; init; }

    /// <summary>2026-11-30 (pedido del dueño): el nombre del medio de la cooperativa, que es lo que se muestra; nulo, se muestra el código.</summary>
    public string? MeansName { get; init; }
}

/// <summary>
/// La última respuesta de Cartera a un pago de crédito (<c>INV_LendingObligationResponses</c>; feature 013, T0598): número y estado de la obligación, o el
/// motivo del rechazo. <b>Nunca</b> saldos ni cuotas (enmienda de FR-062 de la 012). <c>Outcome</c> es <c>Created</c> o <c>Rejected</c>;
/// <c>ValidationStatus</c>, <c>Validated</c>, <c>ValidationFailed</c>, <c>Migrated</c>, <c>CancelledBeforeCutoff</c> o <c>NotIncorporated</c>. (nuevo)
/// </summary>
public sealed record LendingObligationResponseDto(
    string MessageType,
    string Outcome,
    Guid? ObligationPublicId,
    string? ObligationNumber,
    string? ValidationStatus,
    string? ReasonCode,
    string? Reason,
    bool Retryable,
    DateTime ReceivedAt);

/// <summary><c>validation</c> de un mensaje a Cartera: <c>Pending</c>, <c>Validated</c> o <c>Failed</c> (§23.2). (nuevo)</summary>
public sealed record LendingValidationDto(string Status, DateTime? EvaluatedAt, string? Reason);

/// <summary>Un mensaje a Cartera de la venta (el suyo y los ajustes de sus notas y anulación) con su entrega (§23.2). (nuevo)</summary>
public sealed record LendingMessageDto(Guid MessagePublicId, string Type, string DeliveryStatus, bool DestinationAvailable, LendingValidationDto Validation);

/// <summary>La pestaña «Crédito» de una venta (§23.2). Nunca trae saldos de Cartera (FR-062). (nuevo)</summary>
public sealed record SalesDocumentCreditDto(
    IReadOnlyList<CreditPaymentDto> Payments,
    string? AccountsReceivableRecordedBy,
    IReadOnlyList<LendingMessageDto> LendingMessages);

/// <summary>
/// El crédito de una venta (<c>GET /api/inventory/sales/documents/{id}/credit</c>; feature 012, I3, T657; contracts/api.md §23.2;
/// FR-062) (nuevo nombre): sus pagos de crédito con condiciones, aprobación y sello, y sus mensajes a Cartera —la
/// <c>VentaACreditoRegistrada</c> de cada pago y los <c>AjusteDeVentaACredito</c> de sus notas y anulación— con el estado de la entrega
/// (<c>COR_IntegrationMessageDeliveries</c>, destino <c>Lending</c>). <c>destinationAvailable</c> lo dice el registro de participantes
/// (feature 013, T0076, T16: el destino <c>Lending</c> habilitado a hoy, que abre la activación de Cartera), no la sola existencia del
/// consumidor; mientras no lo esté, la validación dice «Pendiente: el destino aún no está disponible»
/// (<c>IConsultasDeCartera.EstadoDeValidacionAsync</c>).
/// </summary>
public sealed record GetSalesDocumentCreditQuery(Guid DocumentPublicId) : IRequest<Result<SalesDocumentCreditDto>>;

public sealed class GetSalesDocumentCreditQueryHandler(
    IApplicationDbContext db,
    VistaDeDocumentos vista,
    IAlcanceDeInventario alcanceDeLaPeticion,
    IngenIA365ERP.Application.Common.Integration.Lending.IConsultasDeCartera cartera,
    IngenIA365ERP.Application.Common.Integration.IRegistroDeIntegracion registro,
    IDateTimeService reloj)
    : IRequestHandler<GetSalesDocumentCreditQuery, Result<SalesDocumentCreditDto>>
{
    public async Task<Result<SalesDocumentCreditDto>> Handle(GetSalesDocumentCreditQuery request, CancellationToken ct)
    {
        // El alcance lo aplica la vista del documento (bodega y punto de quien consulta).
        _ = alcanceDeLaPeticion;
        var d = await vista.BuscarAsync(request.DocumentPublicId, DocumentClassGroup.Sales, seguir: false, ct);
        if (d is null) return Result.Failure<SalesDocumentCreditDto>(InventoryErrors.DocumentNotFound());

        var pagos = await db.DocumentPayments.AsNoTracking()
            .Where(p => p.DocumentId == d.Id && !p.IsDeleted && p.Direction == PaymentDirection.Received
                && (p.MeansClass == PaymentMeansClass.AssociateCredit || p.MeansClass == PaymentMeansClass.CustomerCredit))
            .OrderBy(p => p.LineNumber).ToListAsync(ct);
        var nombresDeMedios = await NombresDeMedios.DeAsync(db, pagos.Select(p => p.PaymentMeansId), ct);
        var fuentes = pagos.Select(p => p.PublicId).ToList();
        var solicitudes = await db.ApprovalRequests.AsNoTracking().Include(r => r.Decisions)
            .Where(r => r.SourceType == ApprovalSourceTypes.DocumentPayment && fuentes.Contains(r.SourcePublicId) && r.Status != ApprovalRequestStatus.Cancelled)
            .ToListAsync(ct);

        var tipos = new[] { IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.VentaACreditoRegistradaV1.Type, IngenIA365ERP.Application.Common.Integration.Contracts.Inventory.AjusteDeVentaACreditoV1.Type };
        var mensajes = await (from m in db.IntegrationMessages.AsNoTracking()
                              join e in db.IntegrationMessageDeliveries.AsNoTracking() on m.Id equals e.MessageId
                              where tipos.Contains(m.Type) && e.Destination == IntegrationDestinations.Lending
                                    && (m.OriginPublicId == d.PublicId || m.RelatedPublicId == d.PublicId)
                              orderby m.Id
                              select new { m.PublicId, m.Type, e.Status })
            .ToListAsync(ct);
        var disponible = await registro.DestinoHabilitadoAsync(IntegrationDestinations.Lending, reloj.HoyLocal, ct);

        // Feature 013 (T0598): la última respuesta de Cartera por pago (DestinoInventario), sin saldos ni cuotas.
        var idsDePago = pagos.Select(p => p.Id).ToList();
        var respuestas = (await db.LendingObligationResponses.AsNoTracking().Where(r => idsDePago.Contains(r.DocumentPaymentId)).ToListAsync(ct))
            .GroupBy(r => r.DocumentPaymentId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.Id).First());

        var lendingMessages = new List<LendingMessageDto>(mensajes.Count);
        foreach (var m in mensajes)
        {
            var validacion = await cartera.EstadoDeValidacionAsync(m.PublicId, ct);
            lendingMessages.Add(new LendingMessageDto(m.PublicId, m.Type, m.Status.ToString(), disponible,
                new LendingValidationDto(validacion.Status, validacion.EvaluatedAt, validacion.Reason)));
        }

        return Result.Success(new SalesDocumentCreditDto(
            pagos.Select(p =>
            {
                var solicitud = solicitudes.Where(r => r.SourcePublicId == p.PublicId).OrderByDescending(r => r.Id).FirstOrDefault();
                var aprobo = solicitud?.Decisions.Where(x => x.Decision == ApprovalDecisionKind.Approve).OrderByDescending(x => x.Level).FirstOrDefault();
                return new CreditPaymentDto(p.PublicId, p.MeansCode, p.MeansClass, p.Amount, p.InstallmentCount, p.CreditTermDays, p.InstallmentPeriodDays,
                    p.FirstDueDate, p.FinalDueDate, p.SuggestedCreditLineCode, p.PendingValidation, p.CreditOrigin,
                    solicitud is null ? null : new CreditPaymentApprovalDto(solicitud.PublicId, solicitud.Status.ToString(), aprobo?.DecidedByName,
                        aprobo?.Level, aprobo?.DecidedAt))
                {
                    ReservedLoanNumber = p.ReservedLoanNumber,
                    LendingObligation = respuestas.TryGetValue(p.Id, out var r)
                        ? new LendingObligationResponseDto(r.MessageType, r.Outcome.ToString(), r.ObligationPublicId, r.ObligationNumber, r.ValidationStatus?.ToString(),
                            r.ReasonCode, r.Reason, r.Retryable, r.ReceivedAt)
                        : null,
                    MeansName = nombresDeMedios.GetValueOrDefault(p.PaymentMeansId),
                };
            }).ToList(),
            pagos.Select(p => p.AccountsReceivableRecordedBy).FirstOrDefault(s => s is not null),
            lendingMessages));
    }
}

/// <summary>
/// 2026-11-30 (pedido del dueño): el nombre de cada medio de pago de la cooperativa, para mostrar «Efectivo» y no «EFE» en las ventas. El pago guarda
/// el código sellado; el nombre se lee del medio, también si ya se dio de baja. (nuevo)
/// </summary>
internal static class NombresDeMedios
{
    public static async Task<IReadOnlyDictionary<int, string>> DeAsync(IApplicationDbContext db, IEnumerable<int> medioIds, CancellationToken ct)
    {
        var ids = medioIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name, ct);
    }
}
