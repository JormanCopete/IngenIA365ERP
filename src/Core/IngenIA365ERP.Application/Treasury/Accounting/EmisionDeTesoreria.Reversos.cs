using System.Text.Json;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Treasury.Resultados;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Accounting;

/// <summary>Un hecho contable del pago de una orden, para su espejo (feature 034, D-04): el mensaje, su modo de paso y en qué va su entrega a Contabilidad. (nuevo)</summary>
public sealed record HechoDelPago(IntegrationMessage Mensaje, DeliveryMode Modo, DeliveryStatus Estado);

// Feature 034, D-04 (2026-12-04, pedido del dueño): el espejo contable del reverso controlado de un pago confirmado por error. Sin guardar: nace en el mismo
// guardado que el resultado «reversado».
public sealed partial class EmisionDeTesoreria
{
    /// <summary>La clase de documento del origen del reverso: el resultado «reversado» de la orden. (nuevo)</summary>
    public const string ClaseReversoDelPago = "PaymentOrderReversal";

    /// <summary>Los hechos que deja el «girada» de una orden y que el reverso deshace. (nuevo)</summary>
    public static IReadOnlySet<string> TiposDelPago { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        PagoDeOrdenGiradoV1.Type, PagoDeCuentaPorPagarGiradoV1.Type, PagoDeProveedorGiradoV1.Type, GmfDePagoCausadoV1.Type,
    };

    /// <summary>Los hechos del pago de las órdenes (la orden y, si es agrupadora, sus agrupadas), con su entrega a Contabilidad, en el orden en que nacieron.</summary>
    public async Task<IReadOnlyList<HechoDelPago>> HechosDelPagoAsync(IReadOnlyCollection<Guid> ordenes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ordenes);
        var ids = ordenes.Distinct().ToList();
        var tipos = TiposDelPago.ToList();
        var filas = await (from m in db.IntegrationMessages.AsNoTracking()
                           join d in db.IntegrationMessageDeliveries.AsNoTracking() on m.Id equals d.MessageId
                           where ids.Contains(m.OriginPublicId) && tipos.Contains(m.Type) && d.Destination == IntegrationDestinations.Accounting
                           orderby m.Id
                           select new { Mensaje = m, d.Mode, d.Status }).ToListAsync(ct);
        return filas.Select(f => new HechoDelPago(f.Mensaje, f.Mode, f.Status)).ToList();
    }

    /// <summary>Las líneas de un hecho del pago con el lado contrario y su tipo original: el espejo exacto, línea por línea.</summary>
    public static IReadOnlyList<LineaReversadaV1> Espejo(string tipo, string payloadJson)
    {
        var leido = string.IsNullOrWhiteSpace(payloadJson) ? null : JsonSerializer.Deserialize<ConLineas>(payloadJson, OpcionesDeMensajes.Opciones);
        return (leido?.Lines ?? []).Select(l => new LineaReversadaV1
        {
            Role = l.Role, Side = ReversoDelPago.LadoContrario(l.Side), Amount = l.Amount, ThirdPartyPersonPublicId = l.ThirdPartyPersonPublicId,
            CrossDocument = l.CrossDocument, Dimensions = l.Dimensions, OriginalFactType = tipo,
        }).ToList();
    }

    /// <summary>El modo del espejo: el de los originales. Si ninguno pasó a Contabilidad, el reverso tampoco; si alguno pasó, en línea.</summary>
    public static DeliveryMode ModoDelEspejo(IReadOnlyCollection<HechoDelPago> hechos) =>
        hechos.All(h => h.Modo == DeliveryMode.NotPosted) ? DeliveryMode.NotPosted : DeliveryMode.Online;

    /// <summary>
    /// <c>PagoGiradoReversado</c> (PGR): el espejo de los hechos del pago, con el resultado «reversado» como origen, la orden como documento relacionado (Contabilidad
    /// no lo toma antes de contabilizar el pago) y las agrupadas como cadenas de las que depende. Hereda el modo de los originales; la fecha es la del reverso, o el primer
    /// día del primer mes abierto si su mes está cerrado. Nulo si el pago no dejó hechos (pagado sin cuenta propia). Sin guardar.
    /// </summary>
    public async Task<IntegrationMessage?> PagoGiradoReversadoAsync(PaymentOrder orden, DisbursementResult reverso, DisbursementResult girado,
        IReadOnlyList<HechoDelPago> hechos, IReadOnlyCollection<Guid> agrupadas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(orden);
        ArgumentNullException.ThrowIfNull(reverso);
        ArgumentNullException.ThrowIfNull(girado);
        ArgumentNullException.ThrowIfNull(hechos);
        ArgumentNullException.ThrowIfNull(agrupadas);
        var lineas = hechos.SelectMany(h => Espejo(h.Mensaje.Type, h.Mensaje.PayloadJson)).ToList();
        if (lineas.Count == 0) return null;

        var (fecha, _) = await FechaYModoAsync(reverso.OccurredOn, ct);
        var beneficiario = await BeneficiarioAsync(orden, ct);
        var contenido = new PagoGiradoReversadoV1
        {
            PaymentOrderPublicId = orden.PublicId, OrderNumber = orden.Number, OrderOrigin = orden.Origin.ToString(), OrderKind = orden.OrderKind,
            BeneficiaryPersonPublicId = beneficiario, Amount = girado.Amount, PaidOn = girado.OccurredOn, ReversedOn = reverso.OccurredOn, Reason = reverso.Reason ?? string.Empty,
            ReversedMessagePublicIds = hechos.Select(h => h.Mensaje.PublicId).ToList(), RegisteredBy = await UsuarioAsync(ct), Lines = lineas,
        };
        var mensajes = await emisor.EmitirAsync(new SolicitudDeEmision(
            new OrigenDeEmision(MessageOriginKind.Document, reverso.PublicId, ClaseReversoDelPago, TipoDeOrden, orden.Number, fecha, hechos[0].Mensaje.BranchPublicId,
                PersonPublicId: beneficiario),
            ClavesDeEvento.Confirmacion,
            [contenido],
            new ModoDeEntrega.Sellado(ModoDelEspejo(hechos)),
            CadenasDeLasQueDepende: agrupadas.ToList(),
            Relacionado: new DocumentoRelacionado(orden.PublicId, ClasePagoGirado, orden.Number)), ct);
        return mensajes[0];
    }

    private sealed class ConLineas
    {
        public List<TreasuryFactLineV1> Lines { get; init; } = [];
    }
}
