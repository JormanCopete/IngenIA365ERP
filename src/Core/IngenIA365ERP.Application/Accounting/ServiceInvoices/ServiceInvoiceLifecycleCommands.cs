using FluentValidation;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.ElectronicInvoicing;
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

public sealed class ConfirmServiceInvoiceCommandHandler(ConfirmacionDeFacturaDeServicios confirmacion) : IRequestHandler<ConfirmServiceInvoiceCommand, Result<ServiceInvoiceConfirmedDto>>
{
    public Task<Result<ServiceInvoiceConfirmedDto>> Handle(ConfirmServiceInvoiceCommand request, CancellationToken ct) => confirmacion.ConfirmarAsync(request.PublicId, ct: ct);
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

public sealed class DiscardServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, IAlertas alertas) : IRequestHandler<DiscardServiceInvoiceCommand, Result>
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
        if (f.PeriodFrom is not null) await alertas.AtenderPorProcesoAsync(RevisionDeSoportesSemanales.ClaveDeLaAlerta(f.PublicId), "Se descartó el borrador.", ct);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------------------------------- anular --

/// <summary>
/// Anula una factura confirmada, con motivo (feature 039, D1): su comprobante se reversa por el contrato contable —o se retira si seguía en borrador—
/// y su número queda libre. Un documento soporte ya emitido se anula con su nota de ajuste por el total (D2). No se anula si Tesorería la tomó para pagarla, si el libro ya tiene pagos aplicados o si tiene notas vivas. (nuevo)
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

public sealed class VoidServiceInvoiceCommandHandler(IApplicationDbContext db, IDateTimeService reloj, ICurrentUserService usuario, AnulacionDeFacturaDeServicios anulacion,
    ConfirmacionDeFacturaDeServicios confirmacion) : IRequestHandler<VoidServiceInvoiceCommand, Result<ServiceInvoiceConfirmedDto>>
{
    public async Task<Result<ServiceInvoiceConfirmedDto>> Handle(VoidServiceInvoiceCommand request, CancellationToken ct)
    {
        var f = await anulacion.BuscarAsync(request.PublicId, ct);
        if (f is null) return Falla(ErroresDeFacturaDeServicios.NotFound);
        if (f.EsSoporte && f.Status == ServiceInvoiceStatus.Confirmed && await EmisionDeServicios.DeAsync(db, f.PublicId, ct) is { } electronico)
        {
            if (electronico.Status == ElectronicDocumentStatus.Rejected) return Falla(ErroresDeFacturaDeServicios.SupportRejected(f.NumeroVisible));
            if (f.EsNota) return Falla(ErroresDeFacturaDeServicios.AdjustmentNotVoidable);
            return await AnularConNotaAsync(f, request, ct);
        }

        if (await anulacion.ImpedimentoAsync(f, false, ct) is { } impedimento) return Falla(impedimento);
        var deshecha = await anulacion.DeshacerAsync(f, request.Reason, request.Date, ct);
        if (deshecha.IsFailure) return Falla(deshecha.Error);
        var reverso = deshecha.Value;
        return Result.Success(new ServiceInvoiceConfirmedDto(f.PublicId, f.NumeroVisible, reverso?.PublicId, reverso?.Referencia(), reverso is not null));
    }

    /// <summary>Lo que ya fue a la DIAN no se borra: se anula con una nota de ajuste por el total, que reversa el asiento y también se emite.</summary>
    private async Task<Result<ServiceInvoiceConfirmedDto>> AnularConNotaAsync(ServiceInvoice f, VoidServiceInvoiceCommand request, CancellationToken ct)
    {
        if (await anulacion.ImpedimentoAsync(f, false, ct) is { } impedimento) return Falla(impedimento);
        var fecha = request.Date ?? reloj.HoyLocal;
        var concepto = CatalogoDian.Embebido.ConceptosDeCorreccion(ClaseDeNotaDian.NotaDeAjusteDelDocumentoSoporte, fecha).FirstOrDefault(c => c.EsAnulacion);
        if (concepto is null) return Falla(ErroresDeFacturaDeServicios.CorrectionConceptRequired);

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "system";
        var completa = await db.ServiceInvoices.AsNoTracking().Include(x => x.Lines).Include(x => x.Taxes).FirstAsync(x => x.Id == f.Id, ct);
        var nota = CopiaDeFactura.De(completa, ServiceInvoiceKind.SupportAdjustmentNote, fecha, ahora, quien, usuario.UserId ?? 0);
        nota.PostingDate = fecha;
        nota.DueDate = null;
        nota.CorrectsInvoiceId = f.Id;
        nota.CorrectionConceptCode = concepto.Codigo;
        nota.Description = request.Reason.Trim();
        db.ServiceInvoices.Add(nota);
        await db.SaveChangesAsync(ct);
        return await confirmacion.ConfirmarAsync(nota.PublicId, deUnaAnulacion: true, ct: ct);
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
