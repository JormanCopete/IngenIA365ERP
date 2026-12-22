using FluentValidation;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Attachments.UploadAttachment;
using IngenIA365ERP.Application.Common.FacturasElectronicas;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Deja el XML y el PDF de la factura como soportes del borrador (feature 039, D1). El servidor ya leyó ese archivo para prellenar; aquí lo vuelve a
/// leer, comprueba que sea el de esta factura y guarda el XML y, si vino en ZIP, el PDF. Repetirlo no los duplica. Los demás soportes los sube la persona
/// directo al almacén. (nuevo)
/// </summary>
public sealed record AttachServiceInvoiceSourceFileCommand(Guid PublicId, byte[] Contenido, string? FileName) : IRequest<Result<int>>;

public sealed class AttachServiceInvoiceSourceFileCommandValidator : AbstractValidator<AttachServiceInvoiceSourceFileCommand>
{
    public AttachServiceInvoiceSourceFileCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.Contenido).NotNull().Must(c => c is { Length: > 0 }).WithMessage("Suba el XML o el ZIP de la factura.");
    }
}

public sealed class AttachServiceInvoiceSourceFileCommandHandler(IApplicationDbContext db, LectorDeFacturaUbl lector, ISender sender) : IRequestHandler<AttachServiceInvoiceSourceFileCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AttachServiceInvoiceSourceFileCommand request, CancellationToken ct)
    {
        var f = await db.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.PublicId, ct);
        if (f is null) return Result.Failure<int>(ErroresDeFacturaDeServicios.NotFound);
        if (f.Status != ServiceInvoiceStatus.Draft) return Result.Failure<int>(ErroresDeFacturaDeServicios.NotDraft);
        var leido = lector.LeerDocumento(request.Contenido, request.FileName);
        if (leido.IsFailure) return Result.Failure<int>(leido.Error);
        var (documento, archivos) = leido.Value;
        var mismoCufe = f.Cufe is not null && f.Cufe == ServiceInvoice.NormalizarCufe(documento.Cufe);
        var mismoNumero = f.NumeroVisible == ServiceInvoice.NormalizarNumero(documento.Prefix) + ServiceInvoice.NormalizarNumero(documento.Number);
        if (!mismoCufe && !mismoNumero) return Result.Failure<int>(ErroresDeFacturaDeServicios.SourceFileMismatch);

        var yaEstan = await db.Attachments.AsNoTracking().Where(a => a.OwnerEntityType == AdjuntosDeModulo.FacturaDeServicios && a.OwnerEntityPublicId == f.PublicId)
            .Select(a => a.FileName).ToListAsync(ct);
        var guardados = 0;
        foreach (var archivo in archivos.Where(a => !yaEstan.Contains(a.FileName)))
        {
            var r = await sender.Send(new UploadAttachmentCommand(AdjuntosDeModulo.FacturaDeServicios, f.PublicId, archivo.FileName, archivo.ContentType, archivo.Content), ct);
            if (r.IsFailure) return Result.Failure<int>(r.Error);
            guardados++;
        }
        return Result.Success(guardados);
    }
}
