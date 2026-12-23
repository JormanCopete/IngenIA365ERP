using FluentValidation;
using IngenIA365ERP.Application.Channel.Options;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Identity;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Platform.Common;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Enums.Channel;
using IngenIA365ERP.Domain.Platform;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Platform.ChannelOptions;

// Feature 039 (M1; FR-014, FR-018, FR-078): lo que la plataforma decide de Cuenta365. Sólo el maestro. El canal lo recoge en su
// siguiente pasada (cinco minutos); no se le avisa, porque el maestro no opera dentro de una cooperativa.

// ------------------------------------------------------------------------------------------------ disponibilidad --

/// <summary>Una opción del catálogo y si la empresa la puede ofrecer. Sin cambios del maestro, vale lo del catálogo.</summary>
public sealed record TenantChannelOptionDto(string Code, string Name, string Description, bool IsAvailable, DateTime? ChangedAt, string? ChangedBy, string? Reason);

public sealed record GetTenantChannelOptionsQuery(Guid TenantPublicId) : IRequest<Result<IReadOnlyList<TenantChannelOptionDto>>>;

public sealed class GetTenantChannelOptionsQueryHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario)
    : IRequestHandler<GetTenantChannelOptionsQuery, Result<IReadOnlyList<TenantChannelOptionDto>>>
{
    public async Task<Result<IReadOnlyList<TenantChannelOptionDto>>> Handle(GetTenantChannelOptionsQuery request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure<IReadOnlyList<TenantChannelOptionDto>>(maestro.Error);
        if (!await admin.Tenants.AsNoTracking().AnyAsync(t => t.PublicId == request.TenantPublicId, ct))
            return Result.Failure<IReadOnlyList<TenantChannelOptionDto>>(ErroresDeModulos.CooperativaNoEncontrada(request.TenantPublicId));

        var filas = await admin.ChannelOptionAvailability.AsNoTracking().Where(d => d.TenantId == request.TenantPublicId)
            .ToDictionaryAsync(d => d.OptionCode, StringComparer.Ordinal, ct);
        return Result.Success<IReadOnlyList<TenantChannelOptionDto>>(CatalogoDeOpciones.Todas.Select(o =>
        {
            var fila = filas.GetValueOrDefault(o.Codigo);
            return new TenantChannelOptionDto(o.Codigo, o.Nombre, o.Descripcion, fila?.IsAvailable ?? o.NaceDisponible, fila?.ChangedAt, fila?.ChangedBy, fila?.Reason);
        }).ToList());
    }
}

/// <summary>Pone una opción a disposición de una empresa o se la retira, con motivo. No toca lo que la empresa configuró.</summary>
public sealed record SetTenantChannelOptionCommand(Guid TenantPublicId, string Code, bool Available, string Reason) : IRequest<Result>;

public sealed class SetTenantChannelOptionCommandValidator : AbstractValidator<SetTenantChannelOptionCommand>
{
    public SetTenantChannelOptionCommandValidator()
    {
        RuleFor(x => x.TenantPublicId).NotEqual(Guid.Empty).WithMessage("Indique la cooperativa.");
        RuleFor(x => x.Code).Must(c => CatalogoDeOpciones.Buscar(c) is not null).WithMessage(x => $"«{x.Code}» no es una opción de Cuenta365.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Diga el motivo del cambio.").MaximumLength(500);
    }
}

public sealed class SetTenantChannelOptionCommandHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj,
    IAuditAppendOnlyWriter? auditoria = null, ILogger<SetTenantChannelOptionCommandHandler>? logger = null)
    : IRequestHandler<SetTenantChannelOptionCommand, Result>
{
    public async Task<Result> Handle(SetTenantChannelOptionCommand request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);
        if (!await admin.Tenants.AsNoTracking().AnyAsync(t => t.PublicId == request.TenantPublicId, ct))
            return Result.Failure(ErroresDeModulos.CooperativaNoEncontrada(request.TenantPublicId));

        var opcion = CatalogoDeOpciones.Buscar(request.Code)!;
        var fila = await admin.ChannelOptionAvailability.FirstOrDefaultAsync(d => d.TenantId == request.TenantPublicId && d.OptionCode == opcion.Codigo, ct);
        var antes = fila?.IsAvailable ?? opcion.NaceDisponible;
        if (fila is null)
        {
            fila = ChannelOptionAvailability.Nueva(request.TenantPublicId, opcion.Codigo);
            fila.CreatedBy = maestro.Value.Nombre;
            admin.ChannelOptionAvailability.Add(fila);
        }
        var ahora = reloj.UtcNow;
        fila.Cambiar(request.Available, ahora, maestro.Value.Nombre, request.Reason);
        await admin.SaveChangesAsync(ct);

        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.OpcionDeCuenta365, nameof(ChannelOptionAvailability),
            fila.PublicId, request.TenantPublicId, new { option = opcion.Codigo, before = antes, available = request.Available, reason = request.Reason.Trim() },
            ahora, logger, ct);
        return Result.Success();
    }
}

// ------------------------------------------------------------------------------------------- zonas pública y personal --

/// <summary>Un enlace, una página o una función de la plataforma; sólo la función lleva <see cref="Code"/>.</summary>
public sealed record ChannelPlatformOptionDto(Guid PublicId, ChannelOptionZone Zone, ChannelOptionKind Kind, string Name, string Icon, string? Url, string? Content,
    int SortOrder, bool IsActive, string? Code = null);

public sealed record ListChannelPlatformOptionsQuery : IRequest<Result<IReadOnlyList<ChannelPlatformOptionDto>>>;

public sealed class ListChannelPlatformOptionsQueryHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario)
    : IRequestHandler<ListChannelPlatformOptionsQuery, Result<IReadOnlyList<ChannelPlatformOptionDto>>>
{
    public async Task<Result<IReadOnlyList<ChannelPlatformOptionDto>>> Handle(ListChannelPlatformOptionsQuery request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure<IReadOnlyList<ChannelPlatformOptionDto>>(maestro.Error);
        return Result.Success<IReadOnlyList<ChannelPlatformOptionDto>>(await admin.ChannelPlatformOptions.AsNoTracking()
            .OrderBy(o => o.Zone).ThenBy(o => o.SortOrder).ThenBy(o => o.Id)
            .Select(o => new ChannelPlatformOptionDto(o.PublicId, o.Zone, o.Kind, o.Name, o.Icon, o.Url, o.Content, o.SortOrder, o.IsActive, o.Code))
            .ToListAsync(ct));
    }
}

/// <summary>
/// Crea o cambia un enlace, una página o una función de la plataforma. El identificador lo pone la pantalla: repetir la petición no crea otra.
/// </summary>
public sealed record SaveChannelPlatformOptionCommand(Guid PublicId, ChannelOptionZone Zone, ChannelOptionKind Kind, string Name, string Icon, string? Url,
    string? Content, int SortOrder, bool IsActive, string? Code = null) : IRequest<Result>;

public sealed class SaveChannelPlatformOptionCommandValidator : AbstractValidator<SaveChannelPlatformOptionCommand>
{
    public SaveChannelPlatformOptionCommandValidator()
    {
        RuleFor(x => x.PublicId).NotEmpty();
        RuleFor(x => x.Zone).IsInEnum().WithMessage("Elija la zona: pública o personal.");
        RuleFor(x => x.Kind).IsInEnum().WithMessage("Elija si es un enlace, una página o una función.");
        RuleFor(x => x.Code).Must(c => OpcionesDeLaPlataforma.Buscar(c) is not null).When(x => x.Kind == ChannelOptionKind.System)
            .WithMessage(x => $"«{x.Code}» no es una función de Cuenta365.");
        RuleFor(x => x.Code).Empty().When(x => x.Kind != ChannelOptionKind.System).WithMessage("Un enlace o una página no llevan código de función.");
        RuleFor(x => x.Name).NotEmpty().When(x => x.Kind == ChannelOptionKind.System).WithMessage("Escriba el nombre de la función.");
        RuleFor(x => x.Name).MaximumLength(OpcionPropia.MaximoDelNombre).WithMessage($"El nombre admite hasta {OpcionPropia.MaximoDelNombre} caracteres.");
        RuleFor(x => x.Icon).Must(IconosDeOpciones.Existe).WithMessage("Elija un ícono de la lista.");
        RuleFor(x => x.SortOrder).InclusiveBetween(1, 999).WithMessage("El orden va de 1 a 999.");
        ReglasDeOpcionPropia.Aplicar(this, x => x.Kind, x => x.Name, x => x.Url, x => x.Content);
    }
}

public sealed class SaveChannelPlatformOptionCommandHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj,
    IAuditAppendOnlyWriter? auditoria = null, ILogger<SaveChannelPlatformOptionCommandHandler>? logger = null)
    : IRequestHandler<SaveChannelPlatformOptionCommand, Result>
{
    public async Task<Result> Handle(SaveChannelPlatformOptionCommand r, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);

        var fila = await admin.ChannelPlatformOptions.FirstOrDefaultAsync(o => o.PublicId == r.PublicId, ct);
        if (r.IsActive && await admin.ChannelPlatformOptions.CountAsync(o => o.Zone == r.Zone && o.IsActive && o.PublicId != r.PublicId, ct) >= OpcionPropia.MaximoPorLista)
            return Result.Failure(ErroresDeOpciones.DemasiadasPropias, $"Cada zona admite hasta {OpcionPropia.MaximoPorLista} opciones activas.");

        if (r.Code is not null && await admin.ChannelPlatformOptions.AnyAsync(o => o.Zone == r.Zone && o.Code == r.Code && o.PublicId != r.PublicId, ct))
            return Result.Failure(ErroresDeOpciones.Repetida, $"«{OpcionesDeLaPlataforma.Buscar(r.Code)?.Nombre ?? r.Code}» ya está en esa zona.");

        var antes = fila is null ? null : Foto(fila);
        if (fila is null)
        {
            fila = new ChannelPlatformOption { PublicId = r.PublicId, CreatedBy = maestro.Value.Nombre };
            admin.ChannelPlatformOptions.Add(fila);
        }
        fila.Zone = r.Zone;
        fila.Kind = r.Kind;
        fila.Code = r.Code;
        fila.Name = r.Name.Trim();
        fila.Icon = r.Icon;
        fila.Url = r.Kind == ChannelOptionKind.Link ? r.Url!.Trim() : null;
        fila.Content = r.Kind == ChannelOptionKind.Page ? r.Content!.Trim() : null;
        fila.SortOrder = r.SortOrder;
        fila.IsActive = r.IsActive;
        fila.UpdatedBy = maestro.Value.Nombre;
        await admin.SaveChangesAsync(ct);

        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.OpcionDePlataformaDeCuenta365, nameof(ChannelPlatformOption),
            fila.PublicId, null, new { before = antes, after = Foto(fila) }, reloj.UtcNow, logger, ct);
        return Result.Success();
    }

    internal static object Foto(ChannelPlatformOption o) => new
    {
        zone = o.Zone.ToString(), kind = o.Kind.ToString(), code = o.Code, name = o.Name, icon = o.Icon, url = o.Url, content = o.Content, order = o.SortOrder, active = o.IsActive,
    };
}

/// <summary>Retira un enlace, una página o una función de la plataforma (baja lógica).</summary>
public sealed record DeleteChannelPlatformOptionCommand(Guid PublicId) : IRequest<Result>;

public sealed class DeleteChannelPlatformOptionCommandValidator : AbstractValidator<DeleteChannelPlatformOptionCommand>
{
    public DeleteChannelPlatformOptionCommandValidator() => RuleFor(x => x.PublicId).NotEmpty();
}

public sealed class DeleteChannelPlatformOptionCommandHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj,
    IAuditAppendOnlyWriter? auditoria = null, ILogger<DeleteChannelPlatformOptionCommandHandler>? logger = null)
    : IRequestHandler<DeleteChannelPlatformOptionCommand, Result>
{
    public async Task<Result> Handle(DeleteChannelPlatformOptionCommand r, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);
        var fila = await admin.ChannelPlatformOptions.FirstOrDefaultAsync(o => o.PublicId == r.PublicId, ct);
        if (fila is null) return Result.Failure(ErroresDeOpciones.NoExiste, "Esa opción ya no existe.");
        var ahora = reloj.UtcNow;
        fila.IsDeleted = true;
        fila.DeletedAt = ahora;
        fila.DeletedBy = maestro.Value.Nombre;
        await admin.SaveChangesAsync(ct);
        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.OpcionDePlataformaDeCuenta365Retirada,
            nameof(ChannelPlatformOption), fila.PublicId, null, new { before = SaveChannelPlatformOptionCommandHandler.Foto(fila) }, ahora, logger, ct);
        return Result.Success();
    }
}
