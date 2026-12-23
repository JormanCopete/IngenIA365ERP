using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Entities.Core.Taxes;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Units;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// Una línea de la factura anterior (feature 039): producto, unidad, cantidad comprada, precio, descuento (fracción o valor, no los dos) y las
/// tarifas de IVA y de retención del catálogo tributario. (nuevo)
/// </summary>
public sealed record PriorSupplierInvoiceLineRequest(
    Guid? LinePublicId,
    Guid ProductPublicId,
    Guid UnitPublicId,
    decimal Quantity,
    decimal UnitPrice,
    decimal? DiscountPercent = null,
    decimal? DiscountAmount = null,
    Guid? VatTaxRatePublicId = null,
    bool VatAddedToCost = false,
    Guid? WithholdingTaxRatePublicId = null);

/// <summary>La factura anterior como se digita (feature 039). <see cref="CrossDocumentNumber"/> nulo = el número del proveedor. (nuevo)</summary>
public sealed record PriorSupplierInvoiceRequest(
    Guid SupplierPersonPublicId,
    string? Prefix,
    string Number,
    DateOnly IssueDate,
    string? Cufe,
    string? CrossDocumentNumber,
    string? Notes,
    IReadOnlyList<PriorSupplierInvoiceLineRequest> Lines,
    byte[]? RowVersion = null);

/// <summary>
/// Registra (<see cref="PublicId"/> nulo) o corrige una factura anterior del proveedor (feature 039). No es una compra: no mueve inventario ni
/// emite mensajes. Se corrige mientras no tenga devoluciones ni notas vigentes, con la factura bloqueada. (nuevo)
/// </summary>
public sealed record SavePriorSupplierInvoiceCommand(Guid? PublicId, PriorSupplierInvoiceRequest Invoice)
    : IRequest<Result<PriorSupplierInvoiceDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SavePriorSupplierInvoiceCommandValidator : AbstractValidator<SavePriorSupplierInvoiceCommand>
{
    public SavePriorSupplierInvoiceCommandValidator()
    {
        RuleFor(x => x.Invoice).NotNull();
        RuleFor(x => x.Invoice.SupplierPersonPublicId).NotEmpty().WithMessage("Elija el proveedor.");
        RuleFor(x => x.Invoice.Number).NotEmpty().WithMessage("Escriba el número de la factura.");
        RuleFor(x => x.Invoice.CrossDocumentNumber).MaximumLength(PriorSupplierInvoice.LargoDelCruce);
        RuleFor(x => x.Invoice.Notes).MaximumLength(500);
        RuleFor(x => x.Invoice.Lines).NotEmpty().WithMessage("La factura lleva al menos una línea.");
        RuleForEach(x => x.Invoice.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductPublicId).NotEmpty().WithMessage("Cada línea lleva su producto.");
            l.RuleFor(x => x.UnitPublicId).NotEmpty().WithMessage("Cada línea lleva su unidad.");
            l.RuleFor(x => x.Quantity).GreaterThan(0).Must(q => SaveInventoryDraftCommandValidator.Decimales(q) <= 4)
                .WithMessage("La cantidad va positiva y admite hasta 4 decimales.");
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).Must(p => SaveInventoryDraftCommandValidator.Decimales(p) <= 6)
                .WithMessage("El precio va sin signo y admite hasta 6 decimales.");
            l.RuleFor(x => x.DiscountPercent).InclusiveBetween(0m, 1m).WithMessage("El descuento por porcentaje va entre 0 % y 100 %.");
            l.RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0).Must(d => d is null || SaveInventoryDraftCommandValidator.Decimales(d.Value) <= 2)
                .WithMessage("El descuento en pesos admite hasta 2 decimales.");
            l.RuleFor(x => x.DiscountAmount).Must((x, d) => !(d > 0m && x.DiscountPercent > 0m)).WithMessage("El descuento va en porcentaje o en pesos, no en los dos.");
        });
    }
}

public sealed class SavePriorSupplierInvoiceCommandHandler(
    IApplicationDbContext db, IMaestrosDelDocumento maestros, ICerrojoDeInventario cerrojo, ConsumoDeFacturasAnteriores consumo, IDateTimeService reloj,
    IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor.IFacturasDeServiciosRegistradas? deServicios = null)
    : IRequestHandler<SavePriorSupplierInvoiceCommand, Result<PriorSupplierInvoiceDto>>
{
    public Task<Result<PriorSupplierInvoiceDto>> Handle(SavePriorSupplierInvoiceCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, () => GuardarAsync(request, ct), ct);

    private async Task<Result<PriorSupplierInvoiceDto>> GuardarAsync(SavePriorSupplierInvoiceCommand request, CancellationToken ct)
    {
        var pedido = request.Invoice;
        var proveedor = await db.People.AsNoTracking().Where(p => p.PublicId == pedido.SupplierPersonPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (proveedor is null) return Falla(ErroresDelDocumento.PersonaInexistente());
        if (pedido.IssueDate > reloj.HoyLocal) return Falla(ErroresDeFacturaAnterior.IssueDateInFuture());

        var prefijo = SupplierInvoiceDetail.NormalizarNumero(pedido.Prefix);
        var numero = SupplierInvoiceDetail.NormalizarNumero(pedido.Number);
        if (numero.Length == 0 || prefijo.Length > SupplierInvoiceDetail.LargoDelPrefijo || numero.Length > SupplierInvoiceDetail.LargoDelNumero)
            return Falla(new Error("Validation.Invalid", $"El prefijo admite {SupplierInvoiceDetail.LargoDelPrefijo} caracteres y el número {SupplierInvoiceDetail.LargoDelNumero}."));
        var cufe = SupplierInvoiceDetail.NormalizarCufe(pedido.Cufe);
        if (cufe is not null && (cufe.Length != SupplierInvoiceDetail.LargoDelCufe || !cufe.All(Uri.IsHexDigit))) return Falla(ErroresDeCompras.CufeInvalid());

        PriorSupplierInvoice factura;
        if (request.PublicId is { } id)
        {
            var existente = await db.PriorSupplierInvoices.AsNoTracking().Where(f => f.PublicId == id).Select(f => (int?)f.Id).FirstOrDefaultAsync(ct);
            if (existente is not int interno) return Falla(ErroresDeFacturaAnterior.NotFound());
            await cerrojo.BloquearAsync(new PedidoDeCerrojo { FacturasAnteriores = [interno] }, ct);
            factura = await db.PriorSupplierInvoices.Include(f => f.Lines).FirstAsync(f => f.Id == interno, ct);
            if (pedido.RowVersion is { Length: > 0 } leida && factura.RowVersion is { Length: > 0 } actual && !leida.AsSpan().SequenceEqual(actual))
                return Falla(Error.StaleRowVersion);
            var usos = await FacturasAnterioresEnUso.DocumentosAsync(db, interno, soloVigentes: true, ct);
            if (usos.Count > 0) return Falla(ErroresDeFacturaAnterior.InUse(usos));
        }
        else
        {
            factura = new PriorSupplierInvoice();
            db.PriorSupplierInvoices.Add(factura);
        }

        factura.SupplierPersonId = proveedor.Value;
        factura.SupplierPrefix = prefijo;
        factura.SupplierNumber = numero;
        factura.Cufe = cufe;
        factura.IssueDate = pedido.IssueDate;
        factura.CrossDocumentNumber = string.IsNullOrWhiteSpace(pedido.CrossDocumentNumber) ? $"{prefijo}{numero}" : pedido.CrossDocumentNumber.Trim();
        factura.Notes = string.IsNullOrWhiteSpace(pedido.Notes) ? null : pedido.Notes.Trim();

        var duplicada = await ColisionDeFacturaAnterior.BuscarAsync(db, factura, ct, deServicios);
        if (duplicada is not null) return Descartar(duplicada);

        var lineas = await LineasAsync(factura, pedido.Lines, ct);
        if (lineas.IsFailure) return Descartar(lineas.Error);
        factura.Totalizar();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ColisionDeFacturaAnterior.Es(ex))
        {
            // La carrera entre dos usuarios: el índice único decide y aquí se dice con palabras.
            return Descartar(ErroresDeFacturaAnterior.Duplicate(factura.NumeroVisible));
        }
        return Result.Success(await ConsultaDeFacturasAnteriores.DetalleAsync(db, consumo, factura.Id, ct));
    }

    private async Task<Result> LineasAsync(PriorSupplierInvoice factura, IReadOnlyList<PriorSupplierInvoiceLineRequest> pedidas, CancellationToken ct)
    {
        var productos = (await maestros.ProductosAsync(pedidas.Select(l => l.ProductPublicId).Distinct().ToList(), ct)).ToDictionary(p => p.PublicId);
        var idsDeTarifa = pedidas.SelectMany(l => new[] { l.VatTaxRatePublicId, l.WithholdingTaxRatePublicId }).OfType<Guid>().Distinct().ToList();
        var tarifas = await db.TaxRates.AsNoTracking().Include(t => t.TaxDefinition).Where(t => idsDeTarifa.Contains(t.PublicId)).ToDictionaryAsync(t => t.PublicId, ct);
        var existentes = factura.Lines.Where(l => !l.IsDeleted).ToDictionary(l => l.PublicId);
        var conservadas = new HashSet<Guid>();

        for (var i = 0; i < pedidas.Count; i++)
        {
            var p = pedidas[i];
            var n = i + 1;
            if (!productos.TryGetValue(p.ProductPublicId, out var producto)) return Result.Failure(ErroresDelDocumento.ProductoInexistente());
            if (producto.EsPlantilla || !producto.Inventariable) return Result.Failure(InventoryErrors.ProductNotInventoriable(n, producto.Code));
            var unidad = await maestros.UnidadAsync(producto.Id, p.UnitPublicId, ct);
            if (unidad is null) return Result.Failure(InventoryErrors.UnitNotForProduct(n, producto.Code, string.Empty));
            var conversion = ConversionDeUnidades.Convertir(new PedidoDeConversion(n, unidad.Code, p.Quantity, unidad.Factor, unidad.DecimalesPermitidos,
                unidad.BaseUnitCode ?? unidad.Code, unidad.DecimalesDeLaBase));
            if (conversion.Rechazo is { } rechazo)
                return Result.Failure(InventoryErrors.UnitDecimalsNotAllowed(n, producto.Code, rechazo.UnitCode, rechazo.AllowedDecimals, rechazo.QuantityBase));

            var iva = Tarifa(p.VatTaxRatePublicId);
            if (p.VatTaxRatePublicId is not null && !EsIva(iva)) return Result.Failure(ErroresDeFacturaAnterior.TaxRateInvalid(n, "vat"));
            var retencion = Tarifa(p.WithholdingTaxRatePublicId);
            if (p.WithholdingTaxRatePublicId is not null && !EsRetencion(retencion)) return Result.Failure(ErroresDeFacturaAnterior.TaxRateInvalid(n, "withholding"));

            if (p.LinePublicId is not { } lp || !existentes.TryGetValue(lp, out var linea))
            {
                linea = new PriorSupplierInvoiceLine { Invoice = factura };
                factura.Lines.Add(linea);
            }
            else
            {
                conservadas.Add(lp);
            }
            linea.LineNumber = n;
            linea.ProductId = producto.Id;
            linea.UnitId = unidad.Id;
            linea.Quantity = p.Quantity;
            linea.Factor = unidad.Factor;
            linea.QuantityBase = conversion.QuantityBase;
            linea.UnitPrice = p.UnitPrice;
            var bruto = Math.Round(p.Quantity * p.UnitPrice, 2, MidpointRounding.AwayFromZero);
            linea.DiscountAmount = p.DiscountAmount is > 0m ? p.DiscountAmount.Value : Math.Round(bruto * (p.DiscountPercent ?? 0m), 2, MidpointRounding.AwayFromZero);
            if (linea.DiscountAmount > bruto) return Result.Failure(Pricing.ErroresDePrecios.ExceedsLine(n));
            linea.VatTaxRateId = iva?.Id;
            linea.VatRate = iva?.Rate;
            linea.VatAddedToCost = iva is not null && p.VatAddedToCost;
            linea.WithholdingTaxRateId = retencion?.Id;
            linea.WithholdingRate = retencion?.Rate;
            linea.Calcular();
        }
        foreach (var sobrante in existentes.Values.Where(l => !conservadas.Contains(l.PublicId)))
        {
            sobrante.IsDeleted = true;
            sobrante.DeletedAt = reloj.UtcNow;
        }
        return Result.Success();

        TaxRate? Tarifa(Guid? publica) => publica is { } t ? tarifas.GetValueOrDefault(t) : null;
    }

    internal static bool EsIva(TaxRate? t) => t is { Rate: not null, TaxDefinition: { Kind: TaxKind.Iva, IsWithholding: false } };

    internal static bool EsRetencion(TaxRate? t) =>
        t is { Rate: not null, TaxDefinition: { Kind: TaxKind.ReteFuente or TaxKind.ReteIca, CalculationForm: TaxCalculationForm.PercentOfBase } };

    private Result<PriorSupplierInvoiceDto> Descartar(Error error)
    {
        db.DescartarCambios();
        return Falla(error);
    }

    private static Result<PriorSupplierInvoiceDto> Falla(Error error) => Result.Failure<PriorSupplierInvoiceDto>(error);
}

/// <summary>Retira una factura anterior registrada por error (baja lógica, con motivo): sólo si ningún documento la nombra. (feature 039, nuevo)</summary>
public sealed record DeletePriorSupplierInvoiceCommand(Guid PublicId, string Reason) : IRequest<Result>, IConMotivo, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class DeletePriorSupplierInvoiceCommandValidator : ValidadorConMotivo<DeletePriorSupplierInvoiceCommand>
{
    public DeletePriorSupplierInvoiceCommandValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class DeletePriorSupplierInvoiceCommandHandler(IApplicationDbContext db, ICerrojoDeInventario cerrojo, IDateTimeService reloj)
    : IRequestHandler<DeletePriorSupplierInvoiceCommand, Result>
{
    public Task<Result> Handle(DeletePriorSupplierInvoiceCommand request, CancellationToken ct) =>
        TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var id = await db.PriorSupplierInvoices.AsNoTracking().Where(f => f.PublicId == request.PublicId).Select(f => (int?)f.Id).FirstOrDefaultAsync(ct);
            if (id is not int interno) return Result.Failure(ErroresDeFacturaAnterior.NotFound());
            await cerrojo.BloquearAsync(new PedidoDeCerrojo { FacturasAnteriores = [interno] }, ct);
            var usos = await FacturasAnterioresEnUso.DocumentosAsync(db, interno, soloVigentes: false, ct);
            if (usos.Count > 0) return Result.Failure(ErroresDeFacturaAnterior.InUse(usos));
            var factura = await db.PriorSupplierInvoices.Include(f => f.Lines).FirstAsync(f => f.Id == interno, ct);
            factura.IsDeleted = true;
            factura.DeletedAt = reloj.UtcNow;
            foreach (var l in factura.Lines.Where(l => !l.IsDeleted))
            {
                l.IsDeleted = true;
                l.DeletedAt = reloj.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            return Result.Success();
        }, ct);
}

/// <summary>Los documentos que nombran una factura anterior. (feature 039, nuevo)</summary>
public static class FacturasAnterioresEnUso
{
    /// <summary>Con <paramref name="soloVigentes"/>, los que esperan aprobación o están confirmados; si no, también borradores y anulados.</summary>
    public static async Task<IReadOnlyList<string>> DocumentosAsync(IApplicationDbContext db, int facturaId, bool soloVigentes, CancellationToken ct)
    {
        var documentos = await db.InventoryDocuments.AsNoTracking()
            .Where(d => d.Status != DocumentStatus.Discarded
                        && (!soloVigentes || d.Status == DocumentStatus.PendingApproval || d.Status == DocumentStatus.Confirmed)
                        && d.Lines.Any(l => !l.IsDeleted && l.PriorInvoiceLineId != null
                                            && db.PriorSupplierInvoiceLines.Any(p => p.Id == l.PriorInvoiceLineId && p.PriorSupplierInvoiceId == facturaId)))
            .OrderBy(d => d.Id).Select(d => new { d.Class, d.Prefix, d.Number, d.Status }).ToListAsync(ct);
        return documentos.Select(d => $"{(d.Class == DocumentClass.SupplierNote ? "nota" : "devolución")} {VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number) ?? "sin número"}").ToList();
    }
}

/// <summary>
/// La factura anterior no se registra dos veces ni choca con una del ERP (feature 039): el número se compara junto (prefijo y número), porque el
/// mismo «FE102» puede venir partido distinto. El índice único cubre la carrera entre dos facturas anteriores. (nuevo)
/// </summary>
public static class ColisionDeFacturaAnterior
{
    public static async Task<Error?> BuscarAsync(IApplicationDbContext db, PriorSupplierInvoice factura, CancellationToken ct,
        IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor.IFacturasDeServiciosRegistradas? deServicios = null)
    {
        var numero = factura.NumeroVisible;
        var otra = await db.PriorSupplierInvoices.AsNoTracking()
            .AnyAsync(f => f.Id != factura.Id && ((f.SupplierPersonId == factura.SupplierPersonId && f.SupplierPrefix + f.SupplierNumber == numero)
                                                  || (factura.Cufe != null && f.Cufe == factura.Cufe)), ct);
        if (otra) return ErroresDeFacturaAnterior.Duplicate(numero);

        var enElErp = await db.SupplierInvoiceDetails.AsNoTracking()
            .Where(d => !d.IsReleased && d.DocumentClass == DocumentClass.SupplierInvoice
                        && ((d.SupplierPersonId == factura.SupplierPersonId && d.SupplierPrefix + d.SupplierNumber == numero)
                            || (factura.Cufe != null && d.Cufe == factura.Cufe)))
            .Join(db.InventoryDocuments.AsNoTracking(), d => d.DocumentId, x => x.Id, (d, x) => new { x.PublicId, x.Prefix, x.Number })
            .FirstOrDefaultAsync(ct);
        if (enElErp is not null)
            return ErroresDeFacturaAnterior.AlreadyInErp(numero, enElErp.PublicId, VistaDeDocumentos.NumeroVisible(enElErp.Prefix, enElErp.Number));
        if (deServicios is null) return null;
        var proveedor = await db.People.AsNoTracking().Where(p => p.Id == factura.SupplierPersonId).Select(p => (Guid?)p.PublicId).FirstOrDefaultAsync(ct);
        var donde = await deServicios.DondeEstaAsync(new IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor.FacturaDeProveedorBuscada(proveedor, numero, factura.Cufe, EsNota: false), ct);
        return donde is null ? null : ErroresDeFacturaAnterior.RegisteredAsService(numero, donde);
    }

    /// <summary>Lo contrario: la compra que se registra ya está como factura anterior de ese proveedor.</summary>
    public static async Task<Error?> DeLaCompraAsync(IApplicationDbContext db, SupplierInvoiceDetail detalle, CancellationToken ct)
    {
        if (detalle.DocumentClass != DocumentClass.SupplierInvoice) return null;
        var numero = detalle.NumeroVisible;
        var anterior = await db.PriorSupplierInvoices.AsNoTracking()
            .Where(f => (f.SupplierPersonId == detalle.SupplierPersonId && f.SupplierPrefix + f.SupplierNumber == numero)
                        || (detalle.Cufe != null && f.Cufe == detalle.Cufe))
            .Select(f => (Guid?)f.PublicId).FirstOrDefaultAsync(ct);
        return anterior is { } id ? ErroresDeFacturaAnterior.RegisteredAsPrior(numero, id) : null;
    }

    public static bool Es(DbUpdateException ex)
    {
        for (Exception? actual = ex; actual is not null; actual = actual.InnerException)
            if (actual.Message.Contains(ErroresDeFacturaAnterior.IndiceDelNumero, StringComparison.OrdinalIgnoreCase)
                || actual.Message.Contains(ErroresDeFacturaAnterior.IndiceDelCufe, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
