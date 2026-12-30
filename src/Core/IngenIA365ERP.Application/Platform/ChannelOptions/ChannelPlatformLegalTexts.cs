using FluentValidation;
using IngenIA365ERP.Application.Channel.Settings;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Identity;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Platform.Common;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Enums.Channel;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Platform.ChannelOptions;

// Feature 039 (M2; research R12, R13): los textos legales de la plataforma. Los acepta quien se registra gratis en Cuenta365 o usa «Mis
// finanzas»: de esos datos responde la plataforma, no una empresa. Mientras falte uno de los dos, el registro gratuito está cerrado.

public sealed record ChannelPlatformLegalTextDto(LegalTextKind Kind, int Version, string Content, DateTime PublishedAt, string PublishedBy);

/// <summary>Todas las versiones, por tipo y de la más nueva a la más vieja.</summary>
public sealed record ListChannelPlatformLegalTextsQuery : IRequest<Result<IReadOnlyList<ChannelPlatformLegalTextDto>>>;

public sealed class ListChannelPlatformLegalTextsQueryHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario)
    : IRequestHandler<ListChannelPlatformLegalTextsQuery, Result<IReadOnlyList<ChannelPlatformLegalTextDto>>>
{
    public async Task<Result<IReadOnlyList<ChannelPlatformLegalTextDto>>> Handle(ListChannelPlatformLegalTextsQuery request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure<IReadOnlyList<ChannelPlatformLegalTextDto>>(maestro.Error);
        return Result.Success<IReadOnlyList<ChannelPlatformLegalTextDto>>(await admin.ChannelPlatformLegalTexts.AsNoTracking()
            .OrderBy(t => t.Kind).ThenByDescending(t => t.Version)
            .Select(t => new ChannelPlatformLegalTextDto(t.Kind, t.Version, t.Content, t.PublishedAt, t.PublishedBy))
            .ToListAsync(ct));
    }
}

/// <summary>
/// Publica una versión. <see cref="Version"/> es la que la pantalla muestra como siguiente: repetir el envío no publica dos veces, y si otro
/// maestro publicó mientras tanto se avisa en vez de taparlo.
/// </summary>
public sealed record PublishChannelPlatformLegalTextCommand(LegalTextKind Kind, int Version, string Content) : IRequest<Result>;

public sealed class PublishChannelPlatformLegalTextCommandValidator : AbstractValidator<PublishChannelPlatformLegalTextCommand>
{
    public PublishChannelPlatformLegalTextCommandValidator()
    {
        RuleFor(x => x.Kind).Must(k => k is LegalTextKind.Terms or LegalTextKind.DataPolicy)
            .WithMessage("La plataforma publica los términos de uso y la política de tratamiento de datos.");
        RuleFor(x => x.Version).GreaterThan(0).WithMessage("Indique la versión que se publica.");
        RuleFor(x => x.Content).NotEmpty().WithMessage("El texto no puede ir vacío.")
            .MaximumLength(PublishChannelLegalTextCommandValidator.LargoMaximo)
            .WithMessage($"El texto admite hasta {PublishChannelLegalTextCommandValidator.LargoMaximo:N0} caracteres.");
    }
}

public sealed class PublishChannelPlatformLegalTextCommandHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj,
    IAuditAppendOnlyWriter? auditoria = null, ILogger<PublishChannelPlatformLegalTextCommandHandler>? logger = null)
    : IRequestHandler<PublishChannelPlatformLegalTextCommand, Result>
{
    public const string VersionOcupada = "Channel.PlatformLegalText.VersionTaken";

    public async Task<Result> Handle(PublishChannelPlatformLegalTextCommand r, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);

        var ultima = await admin.ChannelPlatformLegalTexts.AsNoTracking().Where(t => t.Kind == r.Kind).OrderByDescending(t => t.Version).FirstOrDefaultAsync(ct);
        if (ultima is not null && ultima.Version == r.Version && ultima.Content == r.Content.Trim()) return Result.Success();
        if (r.Version != (ultima?.Version ?? 0) + 1)
            return Result.Failure(VersionOcupada, $"La versión vigente es la {ultima?.Version ?? 0}. Actualice la pantalla antes de publicar otra.");

        var ahora = reloj.UtcNow;
        var texto = ChannelPlatformLegalText.Publicar(r.Kind, r.Version, r.Content, ahora, maestro.Value.Nombre);
        admin.ChannelPlatformLegalTexts.Add(texto);
        await admin.SaveChangesAsync(ct);
        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.TextoLegalDeCuenta365, nameof(ChannelPlatformLegalText),
            texto.PublicId, null, new { kind = r.Kind.ToString(), version = r.Version, length = texto.Content.Length }, ahora, logger, ct);
        return Result.Success();
    }
}
