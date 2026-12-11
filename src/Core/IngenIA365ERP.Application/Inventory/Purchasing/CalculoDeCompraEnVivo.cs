using FluentValidation;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// 2026-12-10 (pedido del dueño): los impuestos, las retenciones y los totales de una compra mientras se digita, sin guardarla. La recepción
/// y la factura del proveedor los mostraban sólo después de guardar el borrador, y la compra directa sólo después de confirmar (una compra
/// se anuló porque el IVA salió distinto y se vio tarde). Lo atiende el mismo guardado del ciclo común
/// (<see cref="SaveInventoryDraftCommandHandler"/>), que corre las mismas reglas —también el cálculo tributario de compras— y descarta todo
/// antes de escribir: el cálculo no puede diferir del que daría guardar. Con <see cref="DocumentPublicId"/> parte del borrador guardado sin
/// tocarlo. Es el mismo mecanismo que <c>CalcularBorradorDeVentaQuery</c> (la cotización). (nuevo)
/// </summary>
public sealed record CalcularBorradorDeCompraQuery(Guid? DocumentPublicId, SaveInventoryDraftRequest Draft) : IRequest<Result<CalculoDeCompraDto>>;

/// <summary>La misma forma que exige guardar el borrador (<see cref="SaveInventoryDraftCommandValidator"/>). (nuevo)</summary>
public sealed class CalcularBorradorDeCompraQueryValidator : AbstractValidator<CalcularBorradorDeCompraQuery>
{
    public CalcularBorradorDeCompraQueryValidator()
    {
        RuleFor(x => new SaveInventoryDraftCommand(x.DocumentPublicId, DocumentClassGroup.Purchases, x.Draft))
            .SetValidator(new SaveInventoryDraftCommandValidator())
            .OverridePropertyName("Draft");
    }
}

/// <summary>
/// Lo calculado: los totales (subtotal, descuentos, impuestos, total, retenciones y lo que queda a pagar), los renglones de impuestos y
/// retenciones con su explicación (<see cref="DocumentTaxLineDto.LineNumber"/> es la posición de la línea en lo enviado: 1, 2, …) y lo que hoy
/// impediría confirmar (el mismo <c>warnings[]</c> que devolvería guardar; entre ellos, el proveedor no responsable de IVA). (nuevo)
/// </summary>
public sealed record CalculoDeCompraDto(DocumentTotalsDto Totals, IReadOnlyList<DocumentTaxLineDto> TaxLines, IReadOnlyList<AvisoDto> Warnings);

/// <summary>Arma el cálculo con el documento en memoria tal como quedaría guardado. (nuevo)</summary>
public static class CalculoDeCompraEnVivo
{
    public static CalculoDeCompraDto Armar(InventoryDocument documento, ResultadoDelBorrador delGrupo) => new(
        new DocumentTotalsDto(documento.Subtotal, documento.DiscountTotal, documento.TaxTotal, documento.WithholdingTotal, documento.Total,
            documento.AmountDue, null),
        delGrupo.ImpuestosPrevistos,
        delGrupo.Avisos.Select(ReglasDelDocumento.ComoAviso).ToList());
}
