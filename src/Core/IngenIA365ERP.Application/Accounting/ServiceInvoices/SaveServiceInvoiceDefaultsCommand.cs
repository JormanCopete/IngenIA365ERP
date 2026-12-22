using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// La cuenta, el centro y el concepto de retención con que se proponen las líneas de un proveedor (feature 039, D3). Vacíos, se propone lo de la última
/// vez. Una descripción que ya se usó con ese proveedor sigue mandando sobre estos valores. (nuevo)
/// </summary>
public sealed record SaveServiceInvoiceDefaultsCommand(Guid SupplierPublicId, string? AccountCode, Guid? CostCenterPublicId, Guid? WithholdingConceptPublicId) : IRequest<Result>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class SaveServiceInvoiceDefaultsCommandValidator : AbstractValidator<SaveServiceInvoiceDefaultsCommand>
{
    public SaveServiceInvoiceDefaultsCommandValidator()
    {
        RuleFor(x => x.SupplierPublicId).NotEmpty();
        RuleFor(x => x.AccountCode).MaximumLength(20);
    }
}

public sealed class SaveServiceInvoiceDefaultsCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario) : IRequestHandler<SaveServiceInvoiceDefaultsCommand, Result>
{
    public async Task<Result> Handle(SaveServiceInvoiceDefaultsCommand request, CancellationToken ct)
    {
        var proveedor = await db.People.AsNoTracking().Where(p => p.PublicId == request.SupplierPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (proveedor is not { } persona) return Result.Failure(ErroresDeFacturaDeServicios.SupplierNotFound);

        int? cuenta = null, centro = null, concepto = null;
        if (request.AccountCode?.Trim() is { Length: > 0 } codigo)
        {
            cuenta = await db.ChartOfAccounts.AsNoTracking().Where(c => c.Code == codigo && c.IsMovement && c.IsActive).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
            if (cuenta is null) return Result.Failure(ErroresDeFacturaDeServicios.AccountNotFound(0, codigo));
        }
        if (request.CostCenterPublicId is { } cc)
        {
            centro = await db.CostCenters.AsNoTracking().Where(c => c.PublicId == cc).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
            if (centro is null) return Result.Failure(ErroresDeFacturaDeServicios.CostCenterNotFound);
        }
        if (request.WithholdingConceptPublicId is { } w)
        {
            concepto = await db.WithholdingConcepts.AsNoTracking().Where(c => c.PublicId == w && c.IsActive).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
            if (concepto is null) return Result.Failure(ErroresDeFacturaDeServicios.WithholdingConceptNotFound);
        }

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "system";
        var fila = await db.ServiceInvoiceDefaults.FirstOrDefaultAsync(d => d.SupplierPersonId == persona, ct);
        if (fila is null) db.ServiceInvoiceDefaults.Add(fila = new ServiceInvoiceDefault { SupplierPersonId = persona, CreatedAt = ahora, CreatedBy = quien });
        else (fila.UpdatedAt, fila.UpdatedBy) = (ahora, quien);
        (fila.AccountId, fila.CostCenterId, fila.WithholdingConceptId) = (cuenta, centro, concepto);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
