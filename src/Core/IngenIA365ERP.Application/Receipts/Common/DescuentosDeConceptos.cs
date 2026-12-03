using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Common;

/// <summary>Una opción de descuento de un concepto vario como la ve la caja y la configuración (feature 032). (nuevo)</summary>
public sealed record OpcionDeDescuentoDeConceptoDto(Guid PublicId, string Code, string Name, decimal Fraction, decimal? Amount, bool OnlyAssociates,
    DateOnly ValidFrom, DateOnly? ValidTo, ReceiptsCatalogStatus Status);

/// <summary>
/// Feature 032 (2026-12-03, pedido del dueño: las tarifas de descuento del SOAT también en la caja): el único sitio que calcula el descuento de una opción de un
/// concepto vario. Lo usan el paso de ítems de la caja y la confirmación del recibo, así los dos dicen lo mismo. (nuevo)
/// </summary>
public static class DescuentosDeConceptos
{
    public const string CodigoInvalido = "Receipts.MiscConcept.DiscountInvalid";
    public const string CodigoCambiado = "Receipts.MiscConcept.DiscountChanged";

    public static OpcionDeDescuentoDeConceptoDto Dto(MiscConceptDiscountOption o) =>
        new(o.PublicId, o.Code, o.Name, o.Fraction, o.Amount, o.OnlyAssociates, o.ValidFrom, o.ValidTo, o.Status);

    /// <summary>Las opciones vigentes a <paramref name="fecha"/> de cada concepto, por el Id del concepto, en orden de código.</summary>
    public static async Task<IReadOnlyDictionary<int, List<OpcionDeDescuentoDeConceptoDto>>> VigentesAsync(IApplicationDbContext db,
        IReadOnlyCollection<int> conceptos, DateOnly fecha, CancellationToken ct)
    {
        if (conceptos.Count == 0) return new Dictionary<int, List<OpcionDeDescuentoDeConceptoDto>>();
        var filas = await db.MiscConceptDiscountOptions.AsNoTracking()
            .Where(o => conceptos.Contains(o.MiscConceptId) && o.Status == ReceiptsCatalogStatus.Active && o.ValidFrom <= fecha
                        && (o.ValidTo == null || o.ValidTo >= fecha))
            .OrderBy(o => o.Code).ToListAsync(ct);
        return filas.GroupBy(o => o.MiscConceptId).ToDictionary(g => g.Key, g => g.Select(Dto).ToList());
    }

    /// <summary>
    /// El descuento de la opción <paramref name="codigo"/> del concepto sobre <paramref name="valor"/> a <paramref name="fecha"/>, con la opción: que exista y esté
    /// vigente, que el concepto no sea de anticipo, que el titular sea asociado si la opción lo pide y que no cubra todo el valor.
    /// </summary>
    public static async Task<Result<(decimal Descuento, MiscConceptDiscountOption Opcion)>> CalcularAsync(IApplicationDbContext db, MiscConcept concepto,
        string codigo, decimal valor, DateOnly fecha, int titularPersonaId, CancellationToken ct)
    {
        var c = codigo.Trim().ToUpperInvariant();
        if (concepto.IsAdvance) return Falla($"El concepto {concepto.Code} es un anticipo: no admite descuento.");
        var opcion = await db.MiscConceptDiscountOptions.AsNoTracking()
            .Where(o => o.MiscConceptId == concepto.Id && o.Code == c && o.Status == ReceiptsCatalogStatus.Active && o.ValidFrom <= fecha
                        && (o.ValidTo == null || o.ValidTo >= fecha))
            .OrderByDescending(o => o.ValidFrom).FirstOrDefaultAsync(ct);
        if (opcion is null) return Falla($"El concepto {concepto.Code} no tiene la opción de descuento {c} vigente al {fecha:dd/MM/yyyy}.");
        if (opcion.OnlyAssociates && !await db.People.AsNoTracking().AnyAsync(p => p.Id == titularPersonaId && p.IsAssociate, ct))
            return Falla($"La opción de descuento {opcion.Code} · {opcion.Name} es sólo para asociados.");
        var descuento = opcion.Descuento(valor);
        if (descuento >= valor) return Falla($"El descuento de la opción {opcion.Code} ({descuento:N0}) cubriría todo el valor ({valor:N0}).");
        return Result.Success((descuento, opcion));

        static Result<(decimal, MiscConceptDiscountOption)> Falla(string mensaje) =>
            Result.Failure<(decimal, MiscConceptDiscountOption)>(new Error(CodigoInvalido, mensaje));
    }

    /// <summary>Por qué los datos de una opción no sirven, o nulo: código y nombre, porcentaje en [0, 1), valor fijo positivo y no los dos, y algún descuento.</summary>
    public static string? Problema(string codigo, string nombre, decimal fraccion, decimal? valor, DateOnly desde, DateOnly? hasta)
    {
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Trim().Length > 10 || !codigo.Trim().All(char.IsLetterOrDigit))
            return "El código de la opción es de hasta 10 letras o números, sin espacios.";
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Trim().Length > 80) return "El nombre de la opción es obligatorio (hasta 80 caracteres).";
        if (fraccion is < 0m or >= 1m) return "El porcentaje es una fracción entre 0 y menos de 1 (el 50 % es 0,5).";
        if (valor is < 0m) return "El valor fijo no puede ser negativo.";
        if (valor > 0m && fraccion > 0m) return "Una opción es un porcentaje o un valor fijo, no los dos.";
        if (!(valor > 0m) && fraccion == 0m) return "La opción tiene que descontar algo: un porcentaje o un valor fijo.";
        if (hasta is { } h && h < desde) return "La vigencia termina antes de empezar.";
        return null;
    }
}
