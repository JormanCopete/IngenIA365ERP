using IngenIA365ERP.Application.Attachments.Common;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Core;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.ElectronicInvoicing.Settings;

/// <summary>El logotipo vigente de los impresos: el adjunto, su nombre y cuándo se subió. (nuevo)</summary>
public sealed record LogotipoVigenteDto(Guid AttachmentPublicId, string FileName, string ContentType, DateTime UploadedAt);

/// <summary>Lo que la carga del logotipo necesita: el dueño del adjunto (la empresa), el tipo y el vigente, si lo hay. (nuevo)</summary>
public sealed record LogotipoDeImpresosDto(Guid CompanyPublicId, string OwnerType, LogotipoVigenteDto? Logo);

/// <summary>
/// <c>GET /api/electronic-invoicing/settings/print-logo</c> (2026-12-03, pedido del dueño; <c>ElectronicInvoicing.Settings.View</c>): el dueño del
/// adjunto <see cref="AdjuntosDeModulo.LogotipoDeImpresos"/> —la primera empresa viva— y el logotipo vigente (el último disponible). La subida va
/// por la ruta de la plataforma con <c>ElectronicInvoicing.Settings.Manage</c>, que revisa <see cref="AdjuntosDeModulo"/>. (nuevo)
/// </summary>
public sealed record GetPrintLogoQuery : IRequest<Result<LogotipoDeImpresosDto>>;

public sealed class GetPrintLogoQueryHandler(IApplicationDbContext db) : IRequestHandler<GetPrintLogoQuery, Result<LogotipoDeImpresosDto>>
{
    public async Task<Result<LogotipoDeImpresosDto>> Handle(GetPrintLogoQuery request, CancellationToken ct)
    {
        var empresa = await db.Companies.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.Id).Select(c => (Guid?)c.PublicId).FirstOrDefaultAsync(ct);
        if (empresa is not { } dueno)
            return Result.Failure<LogotipoDeImpresosDto>("Generic.NotFound", "La cooperativa no tiene empresa registrada: regístrela en Maestros › Empresa.");
        var vigente = await db.Attachments.AsNoTracking()
            .Where(a => a.OwnerEntityType == AdjuntosDeModulo.LogotipoDeImpresos && a.Status == EstadoDeAdjunto.Available && !a.IsDeleted)
            .OrderByDescending(a => a.Id)
            .Select(a => new LogotipoVigenteDto(a.PublicId, a.FileName, a.ContentType, a.CreatedAt))
            .FirstOrDefaultAsync(ct);
        return Result.Success(new LogotipoDeImpresosDto(dueno, AdjuntosDeModulo.LogotipoDeImpresos, vigente));
    }
}
