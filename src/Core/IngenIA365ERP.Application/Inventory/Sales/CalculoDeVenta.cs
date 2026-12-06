using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Sales;

/// <summary>
/// 2026-12-04 (pedido del dueño): los totales de un borrador de venta sin guardarlo, para que la cotización los muestre mientras se digita
/// (como la factura, que los ve porque se guarda sola) y F9 quede sólo para guardar el borrador si se quiere. Lo atiende el mismo guardado
/// del ciclo común (<see cref="SaveInventoryDraftCommandHandler"/>), que corre las mismas reglas y descarta todo antes de escribir: el cálculo
/// no puede diferir del que daría guardar. Con <see cref="DocumentPublicId"/> parte del borrador guardado (sin tocarlo). (nuevo)
/// </summary>
public sealed record CalcularBorradorDeVentaQuery(Guid? DocumentPublicId, SaveInventoryDraftRequest Draft) : IRequest<Result<CalculoDeVentaDto>>;

/// <summary>La misma forma que exige guardar el borrador (<see cref="SaveInventoryDraftCommandValidator"/>). (nuevo)</summary>
public sealed class CalcularBorradorDeVentaQueryValidator : AbstractValidator<CalcularBorradorDeVentaQuery>
{
    public CalcularBorradorDeVentaQueryValidator()
    {
        RuleFor(x => new SaveInventoryDraftCommand(x.DocumentPublicId, DocumentClassGroup.Sales, x.Draft))
            .SetValidator(new SaveInventoryDraftCommandValidator())
            .OverridePropertyName("Draft");
    }
}

/// <summary>Los totales calculados y lo de cada línea que la pantalla muestra (precio de lista, total y promociones). (nuevo)</summary>
public sealed record CalculoDeVentaDto(SalesTotalsDto Totals, IReadOnlyList<CalculoDeLineaDeVentaDto> Lines);

/// <summary>Una línea calculada; <see cref="LineNumber"/> es su posición en lo enviado (1, 2, …). (nuevo)</summary>
public sealed record CalculoDeLineaDeVentaDto(int LineNumber, decimal ListPrice, decimal UnitPrice, decimal Subtotal, decimal Total,
    IReadOnlyList<CalculoDePromocionDto> Promotions);

/// <summary>Una promoción aplicada a la línea, con lo que descontó. (nuevo)</summary>
public sealed record CalculoDePromocionDto(string? Name, decimal Amount);

/// <summary>Arma el cálculo con el documento en memoria tal como quedaría guardado (nuevo).</summary>
public static class CalculoDeVenta
{
    public static async Task<CalculoDeVentaDto> ArmarAsync(IApplicationDbContext db, InventoryDocument documento, ResultadoDelBorrador delGrupo, CancellationToken ct)
    {
        var vivas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var descuentos = delGrupo.DescuentosPorLinea ?? new Dictionary<int, IReadOnlyList<DocumentLineDiscount>>();
        var promocionIds = descuentos.Values.SelectMany(d => d).Where(d => d.Source == DiscountSource.Promotion && d.PromotionId is not null)
            .Select(d => d.PromotionId!.Value).Distinct().ToList();
        var nombres = promocionIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.Promotions.AsNoTracking().Where(p => promocionIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var lineas = vivas.Select(l =>
        {
            var impuestos = delGrupo.ImpuestosPrevistos.Where(t => t.LineNumber == l.LineNumber && t.Treatment == TaxTreatment.Generated).Sum(t => t.Amount);
            var promociones = descuentos.GetValueOrDefault(l.LineNumber, [])
                .Where(d => d.Source == DiscountSource.Promotion)
                .OrderBy(d => d.Sequence)
                .Select(d => new CalculoDePromocionDto(d.PromotionId is int id ? nombres.GetValueOrDefault(id) : null, d.Amount))
                .ToList();
            return new CalculoDeLineaDeVentaDto(l.LineNumber, l.ListPrice ?? l.UnitPrice, l.UnitPrice, l.NetAmount, l.NetAmount + impuestos, promociones);
        }).ToList();

        return new CalculoDeVentaDto(
            new SalesTotalsDto(documento.Subtotal, documento.DiscountTotal, documento.TaxTotal, documento.WithholdingTotal, documento.Total, documento.AmountDue),
            lineas);
    }
}
