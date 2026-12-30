using FluentValidation;
using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Storage;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Core;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>El enlace firmado para bajar el XML, la respuesta de la DIAN o el PDF de un documento.</summary>
public sealed record ElectronicPayrollFileLinkCommand(Guid DocumentPublicId, PayrollServiceFile File) : IRequest<Result<EnlaceDeDescargaDto>>;

public sealed class ElectronicPayrollFileLinkCommandValidator : AbstractValidator<ElectronicPayrollFileLinkCommand>
{
    public ElectronicPayrollFileLinkCommandValidator()
    {
        RuleFor(x => x.DocumentPublicId).NotEmpty();
        RuleFor(x => x.File).IsInEnum();
    }
}

public sealed class ElectronicPayrollFileLinkCommandHandler(IApplicationDbContext db, IBlobStore store, IDateTimeService clock, IOptions<LimitesDeAdjuntos> limits)
    : IRequestHandler<ElectronicPayrollFileLinkCommand, Result<EnlaceDeDescargaDto>>
{
    public async Task<Result<EnlaceDeDescargaDto>> Handle(ElectronicPayrollFileLinkCommand request, CancellationToken ct)
    {
        var d = await db.ElectronicPayrollDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.DocumentPublicId, ct);
        if (d is null) return Result.Failure<EnlaceDeDescargaDto>(ElectronicPayrollErrors.DocumentNotFound);
        var id = request.File switch
        {
            PayrollServiceFile.SignedXml => d.SignedXmlAttachmentPublicId,
            PayrollServiceFile.DianResponse => d.ApplicationResponseAttachmentPublicId,
            _ => d.GraphicPdfAttachmentPublicId,
        };
        var adjunto = id is null ? null : await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.PublicId == id, ct);
        if (adjunto is null) return Result.Failure<EnlaceDeDescargaDto>(ElectronicPayrollErrors.FileNotReady);
        return Result.Success(adjunto.Format == FormatoDeAdjunto.AppEncrypted
            ? EnlaceDeDescargaDto.PorLaApi
            : await AdjuntosDirectos.FirmarDescargaAsync(store, adjunto, clock, limits.Value, ct));
    }
}
