using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ImpuestoCore = IngenIA365ERP.Domain.Enums.Core.TaxKind;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Crea (<paramref name="PublicId"/> nulo) o cambia el borrador de una factura de servicios (feature 039, D1). Se guarda aunque falten cuentas o no
/// cuadre: la respuesta trae el asiento con lo que falta para confirmar. Una factura ya registrada, aquí o en Compras, no se guarda. (nuevo)
/// </summary>
public sealed record SaveServiceInvoiceCommand(Guid? PublicId, ServiceInvoiceInput Input) : IRequest<Result<ServiceInvoiceSavedDto>>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ServiceInvoiceInputValidator : AbstractValidator<ServiceInvoiceInput>
{
    public const int MaximoDeLineas = 500;

    public ServiceInvoiceInputValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Prefix).MaximumLength(ServiceInvoice.LargoDelPrefijo).WithMessage($"El prefijo admite hasta {ServiceInvoice.LargoDelPrefijo} caracteres.");
        RuleFor(x => x.Number).MaximumLength(ServiceInvoice.LargoDelNumero).WithMessage($"El número admite hasta {ServiceInvoice.LargoDelNumero} caracteres.");
        RuleFor(x => x.IssueDate).NotEqual(default(DateOnly)).WithMessage("Escriba la fecha de emisión.");
        RuleFor(x => x.PostingDate).NotEqual(default(DateOnly)).WithMessage("Escriba la fecha contable.");
        RuleFor(x => x.Description).MaximumLength(200);
        RuleFor(x => x.HeaderDiscount).GreaterThanOrEqualTo(0m).WithMessage("El descuento no puede ser negativo.");
        RuleFor(x => x.HeaderCharge).GreaterThanOrEqualTo(0m).WithMessage("El cargo no puede ser negativo.");
        RuleFor(x => x.Prepaid).GreaterThanOrEqualTo(0m).WithMessage("El anticipo no puede ser negativo.");
        RuleFor(x => x.Total).GreaterThan(0m).When(x => x.Total is not null).WithMessage("El valor de la factura debe ser mayor que cero.");
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Agregue al menos una línea.").Must(l => l is null || l.Count <= MaximoDeLineas).WithMessage($"Una factura admite hasta {MaximoDeLineas} líneas.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Description).NotEmpty().WithMessage("Cada línea lleva su descripción.").MaximumLength(ServiceInvoiceLine.LargoDeDescripcion)
                .WithMessage($"La descripción admite hasta {ServiceInvoiceLine.LargoDeDescripcion} caracteres.");
            l.RuleForEach(x => x.Taxes).ChildRules(t =>
            {
                t.RuleFor(x => x.DianTaxCode).NotEmpty().MaximumLength(10);
                t.RuleFor(x => x.Rate).InclusiveBetween(0m, 1m).When(x => x.Rate is not null).WithMessage("La tarifa va como fracción entre 0 y 1.");
            });
        });
        RuleForEach(x => x.Withholdings).ChildRules(w =>
        {
            w.RuleFor(x => x.Kind).Must(k => k is ImpuestoCore.ReteFuente or ImpuestoCore.ReteIva or ImpuestoCore.ReteIca).WithMessage("La retención es en la fuente, de IVA o de ICA.");
            w.RuleFor(x => x.Amount).GreaterThanOrEqualTo(0m).WithMessage("La retención no puede ser negativa.");
            w.RuleFor(x => x.Base).GreaterThanOrEqualTo(0m);
        });
    }
}

public sealed class SaveServiceInvoiceCommandValidator : AbstractValidator<SaveServiceInvoiceCommand>
{
    public SaveServiceInvoiceCommandValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new ServiceInvoiceInputValidator());
}

public sealed class SaveServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, ConstructorDeFactura constructor,
    ArmadorDelAsiento armador, GuardaDeDuplicados duplicados) : IRequestHandler<SaveServiceInvoiceCommand, Result<ServiceInvoiceSavedDto>>
{
    public async Task<Result<ServiceInvoiceSavedDto>> Handle(SaveServiceInvoiceCommand request, CancellationToken ct)
    {
        ServiceInvoice? existente = null;
        if (request.PublicId is { } id)
        {
            existente = await db.ServiceInvoices.Include(f => f.Lines).Include(f => f.Taxes).FirstOrDefaultAsync(f => f.PublicId == id, ct);
            if (existente is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
            if (existente.Status != ServiceInvoiceStatus.Draft) return Falla(ErroresDeFacturaDeServicios.NotDraft);
        }

        var armada = await constructor.ArmarAsync(request.Input, ct);
        if (armada.IsFailure) return Falla(armada.Error);
        var f = armada.Value.Factura;
        if (existente is not null) f.PublicId = existente.PublicId;
        if (existente?.ReplacesInvoiceId is not null && (f.Kind != existente.Kind || f.SupplierPersonId != existente.SupplierPersonId || f.IssueDate != existente.IssueDate))
            return Falla(ErroresDeFacturaDeServicios.ReplacementSupplierFixed);
        if (await duplicados.RevisarAsync(f, armada.Value.Proveedor.PublicId, ct) is { } duplicada) return Falla(duplicada);
        if (existente is null && f.PeriodFrom is not null && await SemanaAbiertaAsync(db, f.SupplierPersonId, f.PeriodFrom.Value, f.BranchId, ct) is { } abierto)
            return await SumarALaSemanaAsync(abierto, f, armada.Value, ct);

        var asiento = await armador.ArmarAsync(f, ConstructorDeFactura.NombreDe(armada.Value.Proveedor), armada.Value.Configuracion, armada.Value.Corregida, ct);
        ArmadorDelAsiento.AplicarTotales(f, asiento.Calculo);

        var ahora = reloj.UtcNow;
        var quien = string.IsNullOrWhiteSpace(usuario.UserName) ? "system" : usuario.UserName;
        // Quien registra es quien la escribió por última vez: contra esa persona se aplican los cuatro ojos.
        f.RegisteredByUserId = usuario.UserId ?? 0;
        f.RegisteredBy = quien;
        if (existente is null)
        {
            Sellar(f, ahora, quien);
            foreach (var l in f.Lines) Sellar(l, ahora, quien);
            foreach (var t in f.Taxes) Sellar(t, ahora, quien);
            db.ServiceInvoices.Add(f);
        }
        else
        {
            Copiar(f, existente, ahora, quien);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (FacturasDeServiciosRegistradas.EsColision(ex))
        {
            db.DescartarCambios();
            return Falla(await duplicados.RevisarAsync(f, armada.Value.Proveedor.PublicId, ct)
                         ?? ErroresDeFacturaDeServicios.Duplicate(f.NumeroVisible, "Contabilidad > Facturas de servicios"));
        }
        return Result.Success(new ServiceInvoiceSavedDto((existente ?? f).PublicId, ReglaDelProveedor.Completar(asiento.Vista, f, armada.Value.Proveedor)));
    }

    /// <summary>El documento soporte semanal en borrador del proveedor, si ya hay uno de esa semana y sucursal.</summary>
    internal static Task<ServiceInvoice?> SemanaAbiertaAsync(IApplicationDbContext db, int proveedor, DateOnly lunes, int? sucursal, CancellationToken ct) =>
        db.ServiceInvoices.Include(f => f.Lines).Include(f => f.Taxes)
            .Where(f => f.Kind == ServiceInvoiceKind.SupportDocument && f.Status == ServiceInvoiceStatus.Draft && f.SupplierPersonId == proveedor && f.PeriodFrom == lunes
                        && f.ReplacesInvoiceId == null && (sucursal == null || f.BranchId == sucursal))
            .OrderBy(f => f.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// La semana lleva un solo documento por proveedor: lo nuevo entra como más líneas y retenciones del borrador abierto, cada una con su día. La
    /// fecha del documento es la de la última operación.
    /// </summary>
    private async Task<Result<ServiceInvoiceSavedDto>> SumarALaSemanaAsync(ServiceInvoice abierto, ServiceInvoice nueva, FacturaArmada armada, CancellationToken ct)
    {
        var ahora = reloj.UtcNow;
        var quien = string.IsNullOrWhiteSpace(usuario.UserName) ? "system" : usuario.UserName;
        var ultima = abierto.Lines.Where(l => !l.IsDeleted).Select(l => l.LineNumber).DefaultIfEmpty(0).Max();
        foreach (var l in nueva.Lines)
        {
            l.LineNumber += ultima;
            Sellar(l, ahora, quien);
            abierto.Lines.Add(l);
        }
        foreach (var t in nueva.Taxes)
        {
            if (t.LineNumber is not null) t.LineNumber += ultima;
            Sellar(t, ahora, quien);
            abierto.Taxes.Add(t);
        }
        if (nueva.IssueDate > abierto.IssueDate) abierto.IssueDate = nueva.IssueDate;
        if (nueva.PostingDate > abierto.PostingDate) abierto.PostingDate = nueva.PostingDate;
        if (nueva.DueDate > abierto.DueDate || abierto.DueDate is null) abierto.DueDate = nueva.DueDate;
        abierto.IsCredit |= nueva.IsCredit;
        abierto.PeriodTo = abierto.IssueDate;
        abierto.Prepaid += nueva.Prepaid;
        abierto.HeaderDiscount += nueva.HeaderDiscount;
        abierto.HeaderCharge += nueva.HeaderCharge;
        abierto.DeclaredTotal = null;
        abierto.PrepaidAccountId ??= nueva.PrepaidAccountId;
        abierto.RegisteredByUserId = usuario.UserId ?? 0;
        abierto.RegisteredBy = quien;
        abierto.UpdatedAt = ahora;
        abierto.UpdatedBy = quien;

        var asiento = await armador.ArmarAsync(abierto, ConstructorDeFactura.NombreDe(armada.Proveedor), armada.Configuracion, null, ct);
        ArmadorDelAsiento.AplicarTotales(abierto, asiento.Calculo);
        await db.SaveChangesAsync(ct);
        return Result.Success(new ServiceInvoiceSavedDto(abierto.PublicId, ReglaDelProveedor.Completar(asiento.Vista, abierto, armada.Proveedor)) { AddedToWeekly = true });
    }

    /// <summary>
    /// Pasa lo digitado al borrador que ya existe: líneas e impuestos por su orden; los que sobran quedan de baja, nunca se quitan (Principio XI).
    /// </summary>
    private static void Copiar(ServiceInvoice de, ServiceInvoice a, DateTime ahora, string quien)
    {
        a.Kind = de.Kind; a.Source = de.Source; a.SupplierPersonId = de.SupplierPersonId; a.Prefix = de.Prefix; a.Number = de.Number; a.Cufe = de.Cufe;
        a.IssueDate = de.IssueDate; a.PostingDate = de.PostingDate; a.DueDate = de.DueDate; a.IsCredit = de.IsCredit; a.SupplierIsSelfWithholder = de.SupplierIsSelfWithholder;
        a.BranchId = de.BranchId; a.MunicipalityDaneCode = de.MunicipalityDaneCode; a.Description = de.Description; a.GroupEntryLines = de.GroupEntryLines;
        a.HeaderDiscount = de.HeaderDiscount; a.HeaderCharge = de.HeaderCharge; a.Prepaid = de.Prepaid; a.DeclaredTotal = de.DeclaredTotal;
        a.DiscountAccountId = de.DiscountAccountId; a.ChargeAccountId = de.ChargeAccountId; a.PrepaidAccountId = de.PrepaidAccountId;
        a.CorrectsInvoiceId = de.CorrectsInvoiceId; a.CorrectionConceptCode = de.CorrectionConceptCode; a.PeriodFrom = de.PeriodFrom; a.PeriodTo = de.PeriodTo; a.PayableAccountId = de.PayableAccountId;
        a.Subtotal = de.Subtotal; a.TaxTotal = de.TaxTotal; a.Total = de.Total; a.RoundingDifference = de.RoundingDifference; a.WithholdingTotal = de.WithholdingTotal; a.AmountDue = de.AmountDue;
        a.RegisteredByUserId = de.RegisteredByUserId; a.RegisteredBy = de.RegisteredBy;
        a.UpdatedAt = ahora; a.UpdatedBy = quien;

        Emparejar(de.Lines.OrderBy(l => l.LineNumber).ToList(), a.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList(), a.Lines, (n, v) =>
        {
            v.LineNumber = n.LineNumber; v.Description = n.Description; v.DescriptionKey = n.DescriptionKey; v.Quantity = n.Quantity; v.UnitPrice = n.UnitPrice; v.Discount = n.Discount;
            v.NetAmount = n.NetAmount; v.AccountId = n.AccountId; v.CostCenterId = n.CostCenterId; v.WithholdingConceptId = n.WithholdingConceptId; v.ServiceDate = n.ServiceDate;
        }, ahora, quien);
        Emparejar(de.Taxes.ToList(), a.Taxes.Where(t => !t.IsDeleted).OrderBy(t => t.Id).ToList(), a.Taxes, (n, v) =>
        {
            v.LineNumber = n.LineNumber; v.IsWithholding = n.IsWithholding; v.Kind = n.Kind; v.TaxDefinitionId = n.TaxDefinitionId; v.TaxRateId = n.TaxRateId; v.TaxRateCode = n.TaxRateCode;
            v.DianTaxCode = n.DianTaxCode; v.Name = n.Name; v.WithholdingConceptId = n.WithholdingConceptId; v.Base = n.Base; v.Rate = n.Rate; v.Amount = n.Amount; v.Treatment = n.Treatment;
            v.AccountId = n.AccountId;
        }, ahora, quien);
    }

    private static void Emparejar<T>(List<T> nuevas, List<T> vivas, ICollection<T> todas, Action<T, T> copiar, DateTime ahora, string quien) where T : Domain.Common.AuditableEntity
    {
        for (var i = 0; i < nuevas.Count; i++)
        {
            if (i < vivas.Count)
            {
                copiar(nuevas[i], vivas[i]);
                vivas[i].UpdatedAt = ahora;
                vivas[i].UpdatedBy = quien;
            }
            else
            {
                Sellar(nuevas[i], ahora, quien);
                todas.Add(nuevas[i]);
            }
        }
        foreach (var sobra in vivas.Skip(nuevas.Count))
        {
            sobra.IsDeleted = true;
            sobra.DeletedAt = ahora;
            sobra.DeletedBy = quien;
        }
    }

    private static void Sellar(Domain.Common.AuditableEntity e, DateTime ahora, string quien)
    {
        e.CreatedAt = ahora;
        e.CreatedBy = quien;
    }

    private static Result<ServiceInvoiceSavedDto> Falla(Error error) => Result.Failure<ServiceInvoiceSavedDto>(error);
}
