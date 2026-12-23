using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Integration.Transactions;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Integration;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Accounting;

// Feature 039: el saldo a favor de un proveedor que paga otra factura suya, y su reverso. Sin guardar: nacen en el mismo guardado que la aplicación.
public sealed partial class EmisionDeTesoreria
{
    public const string ClaseSaldoAFavor = "SupplierCreditApplication";
    public const string ClaseReversoDeSaldoAFavor = "SupplierCreditApplicationReversal";

    /// <summary>El tipo de documento del origen de una aplicación de saldo a favor.</summary>
    public const string TipoDeSaldoAFavor = "SF";

    /// <summary>
    /// La aplicación (<paramref name="reverso"/> falso) o su reverso, que espera en Contabilidad a que la aplicación esté contabilizada y hereda su modo de
    /// paso. Nulo si se reversa una aplicación que no pasó.
    /// </summary>
    public async Task<IntegrationMessage?> SaldoAFavorDeProveedorAsync(SupplierCredit credito, SupplierCreditApplication aplicacion, PaymentOrder? orden, DateOnly fecha,
        bool reverso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(credito);
        ArgumentNullException.ThrowIfNull(aplicacion);
        var proveedor = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == credito.SupplierPersonId).Select(p => p.PublicId).FirstAsync(ct);
        var sucursal = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.PublicId == credito.BranchPublicId).Select(b => new { b.Id, b.LegacyCode }).FirstAsync(ct);
        var dim = new TreasuryFactDimensionsV1
        {
            BranchCode = CodigoDeOficina(sucursal.LegacyCode, sucursal.Id), OrderOrigin = orden?.Origin.ToString(), OrderKind = orden?.OrderKind,
        };
        var (deudaPagada, saldoUsado) = reverso ? (RolesDeTesoreria.Credito, RolesDeTesoreria.Debito) : (RolesDeTesoreria.Debito, RolesDeTesoreria.Credito);
        var contenido = new SaldoAFavorDeProveedorAplicadoV1
        {
            ApplicationPublicId = aplicacion.PublicId, NotePublicId = credito.NotePublicId, NoteNumber = credito.NoteNumber, SupplierPersonPublicId = proveedor,
            OriginCrossDocument = credito.CrossDocumentNumber, TargetCrossDocument = aplicacion.TargetCrossDocument, PaymentOrderPublicId = orden?.PublicId,
            OrderNumber = orden?.Number, Amount = aplicacion.Amount, OccurredOn = fecha, IsReversal = reverso, Reason = aplicacion.ReversalReason,
            RegisteredBy = await UsuarioAsync(ct),
            Lines =
            [
                Linea(aplicacion.IsAccountingPayable ? RolesDeTesoreriaT2.CuentaPorPagarContable : RolesDeTesoreriaT2.CuentasPorPagarProveedores, deudaPagada,
                    aplicacion.Amount, dim, proveedor, aplicacion.TargetCrossDocument),
                Linea(RolesDeTesoreriaT2.CuentasPorPagarProveedores, saldoUsado, aplicacion.Amount, dim, proveedor, credito.CrossDocumentNumber),
            ],
        };
        if (!reverso)
            return await EmitirAsync(contenido, aplicacion.PublicId, ClaseSaldoAFavor, TipoDeSaldoAFavor, credito.NoteNumber, fecha, sucursal.Id, proveedor,
                ClavesDeEvento.Confirmacion, ct);

        var modo = await (from m in db.IntegrationMessages.AsNoTracking()
                          join d in db.IntegrationMessageDeliveries.AsNoTracking() on m.Id equals d.MessageId
                          where m.OriginPublicId == aplicacion.PublicId && d.Destination == IntegrationDestinations.Accounting
                          select (DeliveryMode?)d.Mode).FirstOrDefaultAsync(ct);
        var (fechaContable, _) = await FechaYModoAsync(fecha, ct);
        var mensajes = await emisor.EmitirAsync(new SolicitudDeEmision(
            new OrigenDeEmision(MessageOriginKind.Document, aplicacion.ReversalPublicId!.Value, ClaseReversoDeSaldoAFavor, TipoDeSaldoAFavor, credito.NoteNumber, fechaContable,
                credito.BranchPublicId, PersonPublicId: proveedor),
            ClavesDeEvento.Confirmacion, [contenido], new ModoDeEntrega.Sellado(modo ?? DeliveryMode.NotPosted),
            Relacionado: new DocumentoRelacionado(aplicacion.PublicId, ClaseSaldoAFavor, credito.NoteNumber)), ct);
        return mensajes[0];
    }

    /// <summary>La regla contable del saldo a favor, antes de registrar nada.</summary>
    public Task<Result> ValidacionPreviaDelSaldoAFavorAsync(DateOnly fecha, CancellationToken ct) =>
        ValidacionPreviaAsync([SaldoAFavorDeProveedorAplicadoV1.Type], null, fecha, ct);
}
