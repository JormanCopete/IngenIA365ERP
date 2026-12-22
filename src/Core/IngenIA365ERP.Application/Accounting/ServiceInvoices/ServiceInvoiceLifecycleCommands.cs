using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

// ------------------------------------------------------------------------------------------------- confirmar --

/// <summary>
/// Confirma la factura (feature 039, D1): ya no se edita y su comprobante nace en la misma transacción. Con <c>CausarAlConfirmar</c> (el defecto) queda
/// contabilizado y Tesorería la ve de una vez; apagado, el comprobante queda en borrador para que otra persona lo contabilice en Comprobantes, y
/// Tesorería la ve desde entonces. (nuevo)
/// </summary>
public sealed record ConfirmServiceInvoiceCommand(Guid PublicId) : IRequest<Result<ServiceInvoiceConfirmedDto>>, IOperacionIdempotente, IReintentableAnteConcurrencia
{
    public Guid OperationKey { get; init; }
}

public sealed class ConfirmServiceInvoiceCommandValidator : AbstractValidator<ConfirmServiceInvoiceCommand>
{
    public ConfirmServiceInvoiceCommandValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class ConfirmServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, ConfiguracionDeFacturasDeServicios configuracion,
    ArmadorDelAsiento armador, GuardaDeDuplicados duplicados, AccountingPoster poster) : IRequestHandler<ConfirmServiceInvoiceCommand, Result<ServiceInvoiceConfirmedDto>>
{
    public async Task<Result<ServiceInvoiceConfirmedDto>> Handle(ConfirmServiceInvoiceCommand request, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.Include(x => x.Lines).Include(x => x.Taxes).Include(x => x.Supplier).Include(x => x.CorrectsInvoice)
            .FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
        if (f.Status != ServiceInvoiceStatus.Draft) return Falla(ErroresDeFacturaDeServicios.NotDraft);
        if (f.Supplier is null) return Falla(ErroresDeFacturaDeServicios.SupplierNotFound);
        if (f.EsNota && f.CorrectsInvoice?.Status != ServiceInvoiceStatus.Confirmed) return Falla(ErroresDeFacturaDeServicios.CorrectsInvalid);

        var config = await configuracion.LeerAsync(f.PostingDate, ct);
        if (config.IsFailure) return Falla(config.Error);
        if (await duplicados.RevisarAsync(f, f.Supplier.PublicId, ct) is { } duplicada) return Falla(duplicada);

        // Cuatro ojos sobre el libro: si confirmar contabiliza, no lo hace quien la digitó. Con el comprobante en borrador la regla la aplica Comprobantes.
        var cuatroOjos = await db.AccountingSetups.AsNoTracking().AnyAsync(s => s.FourEyes, ct);
        if (cuatroOjos && config.Value.CausarAlConfirmar && f.RegisteredByUserId == (usuario.UserId ?? 0)) return Falla(AccountingErrors.DocumentFourEyes);

        var asiento = await armador.ArmarAsync(f, ConstructorDeFactura.NombreDe(f.Supplier), config.Value, f.CorrectsInvoice, ct);
        if (!asiento.Listo) return Falla(ErroresDeFacturaDeServicios.NotReady(asiento.Vista.Issues));
        ArmadorDelAsiento.AplicarTotales(f, asiento.Calculo);
        if (f.CorrectsInvoice is { } original)
        {
            var queda = original.Total - await NotasAsync(original.Id, f.Id, ct);
            if (f.Total > queda) return Falla(ErroresDeFacturaDeServicios.NoteExceedsInvoice(queda));
        }

        var ahora = reloj.UtcNow;
        var quien = string.IsNullOrWhiteSpace(usuario.UserName) ? "system" : usuario.UserName;
        AccountingDocument comprobante;
        if (config.Value.CausarAlConfirmar)
        {
            var preparado = await poster.PrepareAsync(asiento.Pedido, ct);
            if (preparado.IsFailure) return Falla(preparado.Error);
            comprobante = preparado.Value;
        }
        else
        {
            comprobante = await BorradorAsync(asiento.Pedido, f, ct);
        }

        f.AccountingDocument = comprobante;
        f.PayableAccountId = asiento.CuentaPorPagarId;
        f.Status = ServiceInvoiceStatus.Confirmed;
        f.ConfirmedAt = ahora;
        f.ConfirmedBy = quien;
        f.UpdatedAt = ahora;
        f.UpdatedBy = quien;
        await db.SaveChangesAsync(ct);

        var contabilizado = comprobante.Status == DocumentStatus.Posted;
        return Result.Success(new ServiceInvoiceConfirmedDto(f.PublicId, f.NumeroVisible, comprobante.PublicId, contabilizado ? comprobante.Referencia() : null, contabilizado)
        {
            Notices = contabilizado ? [] : ["El comprobante quedó en borrador: Tesorería verá la factura cuando se contabilice en Comprobantes."],
        });
    }

    private async Task<decimal> NotasAsync(int factura, int propia, CancellationToken ct) =>
        await db.ServiceInvoices.AsNoTracking().Where(n => n.CorrectsInvoiceId == factura && n.Id != propia && n.Status == ServiceInvoiceStatus.Confirmed)
            .SumAsync(n => (decimal?)n.Total, ct) ?? 0m;

    /// <summary>El comprobante en borrador, con el origen de la factura: se contabiliza en Comprobantes y sólo se corrige desde la factura.</summary>
    private async Task<AccountingDocument> BorradorAsync(PostingRequest pedido, ServiceInvoice f, CancellationToken ct)
    {
        var tipo = await db.VoucherTypes.AsNoTracking().FirstAsync(v => v.Code == pedido.VoucherTypeCode, ct);
        var cruces = await db.CrossDocumentTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
        var documento = poster.NuevoBorrador();
        documento.SourceType = ServiceInvoice.TipoDeOrigen;
        documento.SourcePublicId = f.PublicId;
        documento.VoucherTypeId = tipo.Id;
        documento.Date = pedido.Date;
        documento.Description = pedido.Description;
        documento.PeriodId = await db.AccountingPeriods.AsNoTracking().Where(p => p.StartDate <= pedido.Date && p.EndDate >= pedido.Date).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        documento.TotalDebit = pedido.Lines.Sum(l => l.Debit);
        documento.TotalCredit = pedido.Lines.Sum(l => l.Credit);
        for (var i = 0; i < pedido.Lines.Count; i++)
        {
            var l = pedido.Lines[i];
            var linea = poster.NuevaLineaDeBorrador();
            linea.LineNumber = i + 1;
            linea.AccountId = l.AccountId!.Value;
            linea.BranchId = l.BranchId!.Value;
            linea.CostCenterId = l.CostCenterId;
            linea.PersonId = l.PersonId;
            linea.CrossDocumentTypeId = l.CrossDocumentType is { } cruce && cruces.TryGetValue(cruce, out var cruceId) ? cruceId : null;
            linea.CrossDocumentNumber = l.CrossDocumentNumber;
            linea.Debit = l.Debit;
            linea.Credit = l.Credit;
            linea.Description = l.Detail;
            linea.TaxBase = l.TaxBase;
            linea.Date = pedido.Date;
            documento.Lines.Add(linea);
        }
        return documento;
    }

    private static Result<ServiceInvoiceConfirmedDto> Falla(Error error) => Result.Failure<ServiceInvoiceConfirmedDto>(error);
}

// ------------------------------------------------------------------------------------------------- descartar --

/// <summary>Descarta un borrador: queda en la historia, no se confirma más y su número vuelve a estar libre. (nuevo)</summary>
public sealed record DiscardServiceInvoiceCommand(Guid PublicId) : IRequest<Result>, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class DiscardServiceInvoiceCommandValidator : AbstractValidator<DiscardServiceInvoiceCommand>
{
    public DiscardServiceInvoiceCommandValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class DiscardServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario) : IRequestHandler<DiscardServiceInvoiceCommand, Result>
{
    public async Task<Result> Handle(DiscardServiceInvoiceCommand request, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Result.Failure(ErroresDeFacturaDeServicios.NotFound);
        if (f.Status != ServiceInvoiceStatus.Draft) return Result.Failure(ErroresDeFacturaDeServicios.NotDraft);
        f.Status = ServiceInvoiceStatus.Discarded;
        f.IsReleased = true;
        f.VoidedAt = f.UpdatedAt = reloj.UtcNow;
        f.VoidedBy = f.UpdatedBy = usuario.UserName ?? "system";
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------------------------------- anular --

/// <summary>
/// Anula una factura confirmada, con motivo (feature 039, D1): su comprobante se reversa por el contrato contable —o se retira si seguía en borrador—
/// y su número queda libre. No se anula si Tesorería la tomó para pagarla, si el libro ya tiene pagos aplicados o si tiene notas vivas. (nuevo)
/// </summary>
public sealed record VoidServiceInvoiceCommand(Guid PublicId, string Reason, DateOnly? Date = null) : IRequest<Result<ServiceInvoiceConfirmedDto>>, IOperacionIdempotente, IConMotivo,
    IReintentableAnteConcurrencia
{
    public Guid OperationKey { get; init; }
}

public sealed class VoidServiceInvoiceCommandValidator : ValidadorConMotivo<VoidServiceInvoiceCommand>
{
    public VoidServiceInvoiceCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(AccountingPoster.LargoDeDescripcion).WithMessage($"El motivo admite hasta {AccountingPoster.LargoDeDescripcion} caracteres.");
    }
}

public sealed class VoidServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, AccountingPoster poster, SaldoDeLaFactura saldo,
    ICuentasPorPagarEnTesoreria tesoreria) : IRequestHandler<VoidServiceInvoiceCommand, Result<ServiceInvoiceConfirmedDto>>
{
    public async Task<Result<ServiceInvoiceConfirmedDto>> Handle(VoidServiceInvoiceCommand request, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.Include(x => x.Supplier).Include(x => x.AccountingDocument!.Lines).Include(x => x.AccountingDocument!.VoucherType)
            .FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
        if (f.Status != ServiceInvoiceStatus.Confirmed) return Falla(ErroresDeFacturaDeServicios.NotConfirmed);

        if (!f.EsNota)
        {
            var notas = await db.ServiceInvoices.AsNoTracking()
                .Where(n => n.CorrectsInvoiceId == f.Id && (n.Status == ServiceInvoiceStatus.Confirmed || n.Status == ServiceInvoiceStatus.Draft))
                .Select(n => new { n.Prefix, n.Number }).ToListAsync(ct);
            if (notas.Count > 0) return Falla(ErroresDeFacturaDeServicios.HasNotes(string.Join(", ", notas.Select(n => $"{n.Prefix}{n.Number}"))));
            if (await tesoreria.OrdenQueLaPagaAsync(f.Supplier!.PublicId, f.NumeroVisible, ct) is { } orden) return Falla(ErroresDeFacturaDeServicios.TakenByTreasury(orden));
            var pagado = await saldo.AplicadoPorOtrosAsync(f, ct);
            if (pagado > 0m) return Falla(ErroresDeFacturaDeServicios.AlreadyPaid(pagado));
        }

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "system";
        AccountingDocument? reverso = null;
        if (f.AccountingDocument is { Status: DocumentStatus.Posted } contabilizado)
        {
            var preparado = await poster.PrepareReversalAsync(contabilizado, request.Date ?? reloj.HoyLocal, request.Reason,
                new AccountingOrigin(ModuloContable.Contabilidad, ServiceInvoice.TipoDeOrigen, f.PublicId), ct);
            if (preparado.IsFailure) return Falla(preparado.Error);
            reverso = preparado.Value;
        }
        else if (f.AccountingDocument is { Status: DocumentStatus.Draft } borrador)
        {
            borrador.IsDeleted = true;
            borrador.DeletedAt = borrador.UpdatedAt = ahora;
            borrador.DeletedBy = borrador.UpdatedBy = quien;
            foreach (var l in borrador.Lines.Where(l => !l.IsDeleted))
            {
                l.IsDeleted = true;
                l.DeletedAt = l.UpdatedAt = ahora;
                l.UpdatedBy = quien;
            }
        }

        f.Status = ServiceInvoiceStatus.Voided;
        f.IsReleased = true;
        f.VoidedAt = f.UpdatedAt = ahora;
        f.VoidedBy = f.UpdatedBy = quien;
        f.VoidReason = request.Reason.Trim();
        await db.SaveChangesAsync(ct);
        return Result.Success(new ServiceInvoiceConfirmedDto(f.PublicId, f.NumeroVisible, reverso?.PublicId, reverso?.Referencia(), reverso is not null));
    }

    private static Result<ServiceInvoiceConfirmedDto> Falla(Error error) => Result.Failure<ServiceInvoiceConfirmedDto>(error);
}

/// <summary>Lo que el libro dice de la cuenta por pagar de una factura: lo aplicado por otros comprobantes y lo que falta. Todo es una suma. (nuevo)</summary>
public sealed class SaldoDeLaFactura(IApplicationDbContext db)
{
    /// <summary>Débitos netos (pagos, cruces) de otros comprobantes sobre la cuenta por pagar de la factura; los reversados se anulan solos.</summary>
    public async Task<decimal> AplicadoPorOtrosAsync(ServiceInvoice f, CancellationToken ct)
    {
        if (f.PayableAccountId is not { } cuenta) return 0m;
        var numero = f.NumeroVisible;
        return await db.JournalEntries.AsNoTracking()
            .Where(j => j.IsPosted && j.AccountId == cuenta && j.PersonId == f.SupplierPersonId && j.CrossDocumentNumber == numero && j.DocumentId != f.AccountingDocumentId)
            .SumAsync(j => (decimal?)(j.Debit - j.Credit), ct) ?? 0m;
    }

    /// <summary>Lo que falta por pagar; nulo si todavía no está en el libro.</summary>
    public async Task<decimal?> PendienteAsync(ServiceInvoice f, CancellationToken ct)
    {
        if (f.EsNota || f.Status != ServiceInvoiceStatus.Confirmed || f.PayableAccountId is not { } cuenta || f.AccountingDocument?.Status != DocumentStatus.Posted) return null;
        var numero = f.NumeroVisible;
        return await db.JournalEntries.AsNoTracking()
            .Where(j => j.IsPosted && j.AccountId == cuenta && j.PersonId == f.SupplierPersonId && j.CrossDocumentNumber == numero)
            .SumAsync(j => (decimal?)(j.Credit - j.Debit), ct) ?? 0m;
    }
}
