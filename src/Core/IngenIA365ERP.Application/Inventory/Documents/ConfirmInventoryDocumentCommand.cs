using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;

namespace IngenIA365ERP.Application.Inventory.Documents;

/// <summary>
/// Confirma un borrador desde la ruta de su grupo (feature 012, T146; contracts/api.md §9.3, <c>POST /{id}/confirm</c>
/// con <c>{ rowVersion }</c>): el flujo canónico de <see cref="ConfirmacionDeDocumento"/>. Con niveles de aprobación
/// responde <c>PendingApproval</c> sin número. (nuevo)
/// </summary>
public sealed record ConfirmInventoryDocumentCommand(Guid DocumentPublicId, DocumentClassGroup ExpectedGroup)
    : IRequest<Result<ConfirmationResultDto>>, IOperacionIdempotente
{
    public byte[]? RowVersion { get; init; }

    /// <summary>
    /// Ventas (§18.2, T611): lo que la persona vio a pagar. Si el documento dice otra cosa → <c>Inventory.Document.TotalChanged</c>
    /// (<c>data.amountDue</c>). Nulo = no se compara (las demás rutas).
    /// </summary>
    public decimal? ExpectedAmountDue { get; init; }

    /// <summary>
    /// Compras (2026-12-10): quien compra aceptó que va sin IVA porque el proveedor no es responsable. <c>false</c> = se mira y, si el cálculo
    /// deja el IVA por fuera, responde <c>Inventory.Purchase.SupplierNotVatResponsible</c>; nulo = no se mira (las demás rutas).
    /// </summary>
    public bool? AcknowledgeWithoutVat { get; init; }

    /// <summary>Compras (2026-12-10): lo leído del XML del proveedor, para controlar la factura como en la compra directa. Nulo = sin XML.</summary>
    public Purchasing.DirectPurchaseXmlRequest? PurchaseXml { get; init; }

    public Guid OperationKey { get; init; }
}

public sealed class ConfirmInventoryDocumentCommandValidator : AbstractValidator<ConfirmInventoryDocumentCommand>
{
    public ConfirmInventoryDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentPublicId).NotEmpty();
        RuleFor(x => x.ExpectedGroup).IsInEnum();
        RuleFor(x => x.PurchaseXml!.ClarificationNote).MaximumLength(Purchasing.ConfirmDirectPurchaseCommand.LargoDeLaNota).When(x => x.PurchaseXml is not null);
        RuleForEach(x => x.PurchaseXml!.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductPublicId).NotEmpty();
            l.RuleFor(x => x.SupplierItemCode).MaximumLength(Domain.Entities.Inventory.Purchasing.SupplierItemCode.LargoDelCodigo);
            l.RuleFor(x => x.Description).MaximumLength(1000);
        }).When(x => x.PurchaseXml is not null);
    }
}

/// <summary>
/// Todo en una transacción (la de <c>IdempotencyBehavior</c> si la abrió; si no, una propia). 2026-12-10: en compras, antes las reglas del
/// proveedor sin IVA y del XML que mande la pantalla (<see cref="Purchasing.Common.ReglasDeConfirmacionDeCompra"/>).
/// </summary>
public sealed class ConfirmInventoryDocumentCommandHandler(IApplicationDbContext db, ConfirmacionDeDocumento confirmacion,
    Purchasing.Common.ReglasDeConfirmacionDeCompra? compras = null)
    : IRequestHandler<ConfirmInventoryDocumentCommand, Result<ConfirmationResultDto>>
{
    public Task<Result<ConfirmationResultDto>> Handle(ConfirmInventoryDocumentCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            if (await Sales.ReglasDeConfirmacionDeVenta.TotalCambioAsync(db, request.DocumentPublicId, request.ExpectedAmountDue, ct) is { } cambio)
                return Result.Failure<ConfirmationResultDto>(cambio);
            var deCompras = request.ExpectedGroup == DocumentClassGroup.Purchases ? compras : null;
            if (deCompras is not null
                && await deCompras.AntesAsync(request.DocumentPublicId, request.AcknowledgeWithoutVat, request.PurchaseXml, ct) is { } previo)
                return Result.Failure<ConfirmationResultDto>(previo);
            var r = await confirmacion.ConfirmarAsync(new PedidoDeConfirmacion(request.DocumentPublicId, request.ExpectedGroup, request.RowVersion), ct);
            if (r.IsSuccess && deCompras is not null) await deCompras.DespuesAsync(request.DocumentPublicId, request.PurchaseXml, ct);
            return r;
        }, ct);
}
