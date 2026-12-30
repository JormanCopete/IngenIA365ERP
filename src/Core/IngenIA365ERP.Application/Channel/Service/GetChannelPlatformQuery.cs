using IngenIA365ERP.Application.Common.Impresos;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Channel.Service;

// Feature 039 (M1; contracts/opciones.md §A): lo que el canal lee además de las cooperativas: las zonas de la plataforma y el logo.

/// <summary>Los enlaces, páginas y funciones de la plataforma, por zona y en su orden, y la versión vigente de cada texto legal (M2).</summary>
public sealed record ChannelPlatformDto(IReadOnlyList<ChannelTenantOptionDto> Public, IReadOnlyList<ChannelTenantOptionDto> Personal,
    IReadOnlyList<ChannelPlatformLegalTextServiceDto> LegalTexts);

/// <summary><c>Kind</c> viaja por nombre (<c>Terms</c>, <c>DataPolicy</c>), como en los textos de cada cooperativa.</summary>
public sealed record ChannelPlatformLegalTextServiceDto(string Kind, int Version, string Content, DateTime PublishedAt);

/// <summary><c>GET /api/canal/v1/platform</c>.</summary>
public sealed record GetChannelPlatformQuery : IRequest<Result<ChannelPlatformDto>>;

public sealed class GetChannelPlatformQueryHandler(IAdminDbContext admin) : IRequestHandler<GetChannelPlatformQuery, Result<ChannelPlatformDto>>
{
    public async Task<Result<ChannelPlatformDto>> Handle(GetChannelPlatformQuery request, CancellationToken ct)
    {
        var activas = await admin.ChannelPlatformOptions.AsNoTracking().Where(o => o.IsActive).OrderBy(o => o.SortOrder).ThenBy(o => o.Id).ToListAsync(ct);
        var textos = await admin.ChannelPlatformLegalTexts.AsNoTracking()
            .Where(t => !admin.ChannelPlatformLegalTexts.Any(u => u.Kind == t.Kind && u.Version > t.Version)).OrderBy(t => t.Kind).ToListAsync(ct);
        return Result.Success(new ChannelPlatformDto(De(ChannelOptionZone.Public), De(ChannelOptionZone.Personal),
            textos.Select(t => new ChannelPlatformLegalTextServiceDto(t.Kind.ToString(), t.Version, t.Content, t.PublishedAt)).ToList()));

        List<ChannelTenantOptionDto> De(ChannelOptionZone zona) => activas.Where(o => o.Zone == zona)
            .Select(o => new ChannelTenantOptionDto(o.Code ?? OpcionPropia.Codigo(o.PublicId), o.Kind.ToString(), o.Name, o.Icon, false, o.Url, o.Content)).ToList();
    }
}

/// <summary>El logo de la cooperativa: el mismo de los impresos (D8).</summary>
public sealed record ChannelLogoDto(string ContentType, byte[] Bytes);

/// <summary><c>GET /api/canal/v1/tenants/{t}/logo</c>.</summary>
public sealed record GetChannelLogoQuery : IRequest<Result<ChannelLogoDto>>;

public sealed class GetChannelLogoQueryHandler(MembreteDeImpresos membrete) : IRequestHandler<GetChannelLogoQuery, Result<ChannelLogoDto>>
{
    public const string NoEncontrado = "Channel.Logo.NotFound";

    public async Task<Result<ChannelLogoDto>> Handle(GetChannelLogoQuery request, CancellationToken ct) =>
        await membrete.LogotipoAsync(ct) is { } logo
            ? Result.Success(new ChannelLogoDto(logo.Tipo, logo.Bytes))
            : Result.Failure<ChannelLogoDto>(NoEncontrado, "La cooperativa no tiene logotipo de impresos.");
}
