using FluentValidation;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// 2026-12-11 (decisión del dueño): «Recibir y confirmar» de la factura del proveedor (<c>POST /purchases/invoices/receive-and-confirm</c>). La
/// compra se puede hacer por partes —el almacén recibe y compras registra la factura después, o compras convierte el XML y el almacén recibe
/// después— o completa. Cuando la factura trae mercancía que nadie recibió todavía y quien compra la recibe en ese momento, esta operación
/// hace lo que haría la compra directa con lo que falta: <b>una</b> transacción que recibe en <paramref name="WarehousePublicId"/> las líneas de
/// mercancía sin recepción (con su precio y su descuento), enlaza esas líneas a la recepción nueva, guarda el borrador de la factura —nuevo o
/// <paramref name="InvoicePublicId"/>— y, con la recepción confirmada, confirma la factura. Lo ya recibido conserva su recepción y los
/// servicios van sólo a la factura. Pide lo mismo que la compra directa: la aceptación del proveedor sin IVA y, con el XML, la nota
/// aclaratoria de lo que no cuadra (que la pantalla ya dejó en las notas). Si la recepción queda en aprobación, la factura queda en borrador
/// enlazada y la confirma la última aprobación (<see cref="CompraDirectaEncadenada"/>). Un error no deja nada guardado. (nuevo)
/// </summary>
public sealed record ReceiveAndConfirmSupplierInvoiceCommand(
    Guid? InvoicePublicId,
    SaveInventoryDraftRequest Invoice,
    Guid ReceiptTypePublicId,
    Guid WarehousePublicId,
    bool AcknowledgeWithoutVat = false,
    DirectPurchaseXmlRequest? Xml = null)
    : IRequest<Result<DirectPurchaseResultDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ReceiveAndConfirmSupplierInvoiceCommandValidator : AbstractValidator<ReceiveAndConfirmSupplierInvoiceCommand>
{
    public ReceiveAndConfirmSupplierInvoiceCommandValidator()
    {
        RuleFor(x => x.Invoice).NotNull();
        RuleFor(x => x.Invoice.DocumentTypePublicId).NotEmpty().WithMessage("Indicá el tipo de la factura del proveedor.");
        RuleFor(x => x.Invoice.Contraparte).NotEmpty().WithMessage("Indicá el proveedor.");
        RuleFor(x => x.Invoice.Supplier).NotNull().WithMessage("Indicá el número de la factura del proveedor.");
        RuleFor(x => x.Invoice.Lines).NotEmpty().WithMessage("La factura lleva al menos una línea.");
        RuleFor(x => x.ReceiptTypePublicId).NotEmpty().WithMessage("Indicá el tipo de la recepción.");
        RuleFor(x => x.WarehousePublicId).NotEmpty().WithMessage("Indicá la bodega que recibe.");
        RuleFor(x => x.Xml!.ClarificationNote).MaximumLength(ConfirmDirectPurchaseCommand.LargoDeLaNota).When(x => x.Xml is not null);
    }
}

/// <summary>
/// En orden, dentro de una <see cref="TransaccionExplicita"/>: los tipos y la factura de origen; las líneas de mercancía sin recepción (sin
/// ninguna, <c>Inventory.Purchase.NothingToReceive</c>); el borrador de la recepción con ellas; el borrador de la factura con esas líneas
/// enlazadas; el proveedor sin IVA y el XML —todo antes de confirmar nada—; la confirmación de la recepción por el flujo canónico y, con ella
/// confirmada, la de la factura; y lo que el XML deja recordado.
/// </summary>
public sealed class ReceiveAndConfirmSupplierInvoiceCommandHandler(
    IApplicationDbContext db,
    SaveInventoryDraftCommandHandler guardar,
    ConfirmacionDeDocumento confirmacion,
    ContextoDeCompraDirecta contexto,
    VistaDeDocumentos vista,
    ILectorDeParametros? parametros = null,
    IAlertas? alertas = null)
    : IRequestHandler<ReceiveAndConfirmSupplierInvoiceCommand, Result<DirectPurchaseResultDto>>
{
    /// <summary>El largo de la remisión de la recepción, que lleva el número de la factura del proveedor.</summary>
    private const int LargoDeLaRemision = 60;

    public Task<Result<DirectPurchaseResultDto>> Handle(ReceiveAndConfirmSupplierInvoiceCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, () => RecibirAsync(request, ct), ct);

    private async Task<Result<DirectPurchaseResultDto>> RecibirAsync(ReceiveAndConfirmSupplierInvoiceCommand request, CancellationToken ct)
    {
        // (0) Los tipos y, si ya hay borrador, que sea una factura en borrador.
        var tipoRecepcion = await db.InventoryDocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.PublicId == request.ReceiptTypePublicId, ct);
        if (tipoRecepcion is null) return Falla(InventoryErrors.DocumentTypeNotFound());
        if (tipoRecepcion.Class != DocumentClass.PurchaseReceipt) return Falla(InventoryErrors.TypeNotForRoute(tipoRecepcion.Class, DocumentClassGroup.Purchases));
        var tipoFactura = await db.InventoryDocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.PublicId == request.Invoice.DocumentTypePublicId, ct);
        if (tipoFactura is null) return Falla(InventoryErrors.DocumentTypeNotFound());
        if (tipoFactura.Class != DocumentClass.SupplierInvoice) return Falla(InventoryErrors.TypeNotForRoute(tipoFactura.Class, DocumentClassGroup.Purchases));
        if (request.InvoicePublicId is { } facturaId)
        {
            var existente = await db.InventoryDocuments.AsNoTracking().Where(d => d.PublicId == facturaId)
                .Select(d => new { d.Class, d.Status }).FirstOrDefaultAsync(ct);
            if (existente is null) return Falla(InventoryErrors.DocumentNotFound());
            if (existente.Class != DocumentClass.SupplierInvoice) return Falla(InventoryErrors.TypeNotForRoute(existente.Class, DocumentClassGroup.Purchases));
            if (existente.Status != DocumentStatus.Draft) return Falla(InventoryErrors.NotDraft(existente.Status));
        }
        var proveedor = await db.People.AsNoTracking().Where(p => p.PublicId == request.Invoice.Contraparte).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (proveedor is null) return Falla(ErroresDelDocumento.PersonaInexistente());

        // (1) Lo que falta recibir: la mercancía sin línea de recepción, en el orden de la factura.
        var publicos = request.Invoice.Lines.Select(l => l.ProductPublicId).Where(p => p != Guid.Empty).Distinct().ToList();
        var clases = await db.Products.AsNoTracking().Where(p => publicos.Contains(p.PublicId)).ToDictionaryAsync(p => p.PublicId, p => p.Kind, ct);
        var porRecibir = request.Invoice.Lines
            .Select((l, i) => (Linea: l, Indice: i))
            .Where(x => x.Linea.Origen is null && clases.TryGetValue(x.Linea.ProductPublicId, out var clase) && clase != ProductKind.Service)
            .ToList();
        if (porRecibir.Count == 0) return Falla(ErroresDeCompras.NothingToReceive());

        // (2) La recepción: las mismas líneas a su precio, con el número de la factura como remisión.
        contexto.EnCurso = true;
        var factura = request.Invoice;
        var remision = factura.Supplier is { } documento ? $"{documento.Prefix}{documento.Number}".Trim() : null;
        var recepcionPedida = new SaveInventoryDraftRequest(tipoRecepcion.PublicId, factura.OperationDate, request.WarehousePublicId, null,
            factura.CostCenterPublicId, factura.Contraparte, string.IsNullOrEmpty(remision) ? null : remision[..Math.Min(remision.Length, LargoDeLaRemision)],
            null, null, factura.Notes, null, null, null,
            porRecibir.Select(x => new SaveInventoryDraftLine(null, x.Linea.ProductPublicId, x.Linea.UnitPublicId, x.Linea.Quantity,
                x.Linea.UnitPrice ?? 0m, x.Linea.DiscountPercent, x.Linea.DiscountAmount)).ToList(),
            OperationMunicipalityDaneCode: factura.OperationMunicipalityDaneCode);
        var recepcion = await guardar.Handle(new SaveInventoryDraftCommand(null, DocumentClassGroup.Purchases, recepcionPedida), ct);
        if (recepcion.IsFailure) return Falla(recepcion.Error);

        // (3) La factura: las líneas por recibir quedan enlazadas a las del borrador de la recepción (una a una, en el mismo orden). Todo lo
        // que se revisa va antes de confirmar nada.
        var recibidas = recepcion.Value.Lines.OrderBy(l => l.LineNumber).Select(l => l.LinePublicId).ToList();
        var lineas = factura.Lines.ToList();
        for (var i = 0; i < porRecibir.Count; i++)
            lineas[porRecibir[i].Indice] = porRecibir[i].Linea with { ReceiptLinePublicId = recibidas[i] };
        contexto.PermiteRecepcionPendiente = true;
        Result<InventoryDocumentDto> guardada;
        try
        {
            guardada = await guardar.Handle(new SaveInventoryDraftCommand(request.InvoicePublicId, DocumentClassGroup.Purchases,
                factura with { Lines = lineas }), ct);
        }
        finally
        {
            contexto.PermiteRecepcionPendiente = false;
        }
        if (guardada.IsFailure) return Falla(guardada.Error);

        // (4) Lo mismo que pide la compra directa: el proveedor sin IVA (lo avisa la recepción que arma esta operación o, por un servicio, la
        // factura) y lo que no cuadra con el XML.
        if (!request.AcknowledgeWithoutVat
            && recepcion.Value.Warnings.Concat(guardada.Value.Warnings).FirstOrDefault(a => a.Code == ErroresDeCompras.SupplierNotVatResponsibleCode) is { } sinIva)
            return Falla(new ErrorConDatos(sinIva.Code, sinIva.Message, sinIva.Data ?? new { }));
        var nota = request.Xml?.ClarificationNote?.Trim();
        if (request.Xml is { } xml && string.IsNullOrEmpty(nota)
            && await ControlDelXmlDeCompra.RevisarAsync(parametros, xml, guardada.Value.Totals.TaxTotal, guardada.Value.Totals.Total, factura.OperationDate, ct) is { } revision)
            return Falla(revision);

        // (5) La recepción se confirma (o queda en aprobación: la factura queda en borrador enlazada y la confirma la última aprobación) y, con
        // ella confirmada, la factura, en la misma transacción.
        var confirmada = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(recepcion.Value.PublicId, DocumentClassGroup.Purchases), ct);
        if (confirmada.IsFailure) return Falla(confirmada.Error);
        ConfirmationResultDto? facturaConfirmada = null;
        if (confirmada.Value.Status == DocumentStatus.Confirmed)
        {
            var r = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(guardada.Value.PublicId, DocumentClassGroup.Purchases), ct);
            if (r.IsFailure) return Falla(r.Error);
            facturaConfirmada = r.Value;
        }

        if (request.Xml?.Lines is { Count: > 0 } lineasDelXml)
            await ControlDelXmlDeCompra.DespuesAsync(db, alertas, proveedor.Value, lineasDelXml, nota, factura.Supplier, ct);

        return Result.Success(await ConfirmDirectPurchaseCommandHandler.ResultadoAsync(db, vista, confirmada.Value, facturaConfirmada, guardada.Value,
            recepcion.Value.Warnings.Concat(guardada.Value.Warnings).ToList(), ct));
    }

    private static Result<DirectPurchaseResultDto> Falla(Error error) => Result.Failure<DirectPurchaseResultDto>(error);
}
