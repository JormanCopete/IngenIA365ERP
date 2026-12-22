using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Identity;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Platform.Common;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Platform;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.Application.Assistant.Plataforma;

// Feature 041 (plan §5): lo que el proveedor decide y mide del asistente. Las rutas /api/saas/assistant van tras el filtro de maestro; cada
// handler lo vuelve a exigir.

/// <summary>Las cooperativas con su aceptación, su configuración y su consumo del mes, y las tarifas vigentes (FR-065).</summary>
public sealed record GetAssistantPlatformQuery(int Year, int Month) : IRequest<Result<AssistantPlatformDto>>;

public sealed record AssistantPlatformDto(
    string VersionDelTexto, string TextoDeAceptacion, bool ModeloDisponible, decimal? TopeGlobalUsd, decimal CostoDelMesUsd,
    IReadOnlyList<AssistantTenantDto> Cooperativas, IReadOnlyList<AssistantRateDto> Tarifas);

public sealed record AssistantTenantDto(
    Guid PublicId, string Nombre, bool Habilitado, bool Aceptado, string? AceptadoPor, DateOnly? AceptadoEl, string Modelo, int NivelMaximo, decimal? TopeDuroUsd,
    int Preguntas, decimal CostoUsd);

public sealed record AssistantRateDto(
    string Modelo, DateOnly Desde, decimal Entrada, decimal EscrituraDeCache, decimal LecturaDeCache, decimal Salida, int? DesdeTokensLargos, decimal FactorDeLargos);

public sealed class GetAssistantPlatformQueryValidator : AbstractValidator<GetAssistantPlatformQuery>
{
    public GetAssistantPlatformQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2026, 2100);
        RuleFor(x => x.Month).InclusiveBetween(1, 12);
    }
}

public sealed class GetAssistantPlatformQueryHandler(IAdminDbContext admin, ICurrentCentralUserContext usuario, Modelo.IModeloDeLenguaje modelo, Common.LimitesDeLaPlataforma limites)
    : IRequestHandler<GetAssistantPlatformQuery, Result<AssistantPlatformDto>>
{
    public async Task<Result<AssistantPlatformDto>> Handle(GetAssistantPlatformQuery request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure<AssistantPlatformDto>(maestro.Error);

        var primero = new DateOnly(request.Year, request.Month, 1);
        var siguiente = primero.AddMonths(1);
        var cooperativas = await admin.Tenants.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.PublicId, t.Name }).ToListAsync(ct);
        var habilitadas = await admin.TenantModules.AsNoTracking().Where(m => m.ModuleCode == ModulosHabilitables.Asistente && m.IsEnabled).Select(m => m.TenantId).ToListAsync(ct);
        var aceptaciones = await admin.AssistantAcceptances.AsNoTracking().Where(a => a.TextVersion == TextoDeAceptacion.Version).ToListAsync(ct);
        var fijadas = await admin.AssistantTenantSettings.AsNoTracking().ToListAsync(ct);
        var uso = await admin.AssistantUsage.AsNoTracking().Where(u => u.Day >= primero && u.Day < siguiente)
            .GroupBy(u => u.TenantId).Select(g => new { Tenant = g.Key, Preguntas = g.Sum(u => u.Questions), Costo = g.Sum(u => u.CostUsd) }).ToListAsync(ct);
        var tarifas = await admin.AssistantModelRates.AsNoTracking().OrderBy(r => r.Model).ThenByDescending(r => r.ValidFrom).ToListAsync(ct);

        return Result.Success(new AssistantPlatformDto(TextoDeAceptacion.Version, TextoDeAceptacion.Texto, modelo.Disponible, limites.TopeGlobalMensualUsd, uso.Sum(u => u.Costo),
            cooperativas.Select(c =>
            {
                var fijada = fijadas.FirstOrDefault(f => f.TenantId == c.PublicId) ?? new AssistantTenantSetting();
                var aceptacion = aceptaciones.Where(a => a.TenantId == c.PublicId).OrderByDescending(a => a.CreatedAt).FirstOrDefault();
                var consumo = uso.FirstOrDefault(u => u.Tenant == c.PublicId);
                return new AssistantTenantDto(c.PublicId, c.Name, habilitadas.Contains(c.PublicId), aceptacion is not null,
                    aceptacion is null ? null : $"{aceptacion.AcceptedBy} ({aceptacion.AcceptedByRole})", aceptacion?.AcceptedOn,
                    fijada.Model, fijada.MaxLevel, fijada.HardMonthlyLimitUsd, consumo?.Preguntas ?? 0, consumo?.Costo ?? 0m);
            }).ToList(),
            tarifas.Select(t => new AssistantRateDto(t.Model, t.ValidFrom, t.InputPerMillion, t.CacheWritePerMillion, t.CacheReadPerMillion, t.OutputPerMillion,
                t.LongRequestFromTokens, t.LongRequestFactor)).ToList()));
    }
}

/// <summary>Registra que la cooperativa aceptó el texto vigente (FR-070). Sólo se anexa.</summary>
/// <param name="TextVersion">La versión que se le mostró: si cambió entre tanto, no vale.</param>
public sealed record RegisterAssistantAcceptanceCommand(Guid TenantPublicId, string TextVersion, string AcceptedBy, string AcceptedByRole, DateOnly AcceptedOn) : IRequest<Result>;

public sealed class RegisterAssistantAcceptanceCommandValidator : AbstractValidator<RegisterAssistantAcceptanceCommand>
{
    public RegisterAssistantAcceptanceCommandValidator()
    {
        RuleFor(x => x.TenantPublicId).NotEmpty().WithMessage("Indique la cooperativa.");
        RuleFor(x => x.TextVersion).Equal(TextoDeAceptacion.Version).WithMessage("El texto de aceptación cambió. Vuelva a abrir la pantalla y muéstrele a la cooperativa el vigente.");
        RuleFor(x => x.AcceptedBy).NotEmpty().WithMessage("Diga quién aceptó por la cooperativa.").MaximumLength(150);
        RuleFor(x => x.AcceptedByRole).NotEmpty().WithMessage("Diga el cargo de quien aceptó.").MaximumLength(100);
        RuleFor(x => x.AcceptedOn).NotEmpty().WithMessage("Diga la fecha de la aceptación.");
    }
}

public sealed class RegisterAssistantAcceptanceCommandHandler(
    IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj, IAuditAppendOnlyWriter? auditoria = null,
    ILogger<RegisterAssistantAcceptanceCommandHandler>? logger = null) : IRequestHandler<RegisterAssistantAcceptanceCommand, Result>
{
    public async Task<Result> Handle(RegisterAssistantAcceptanceCommand request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);
        if (!await admin.Tenants.AsNoTracking().AnyAsync(t => t.PublicId == request.TenantPublicId, ct))
            return Result.Failure(ErroresDeModulos.CooperativaNoEncontrada(request.TenantPublicId));
        if (request.AcceptedOn > reloj.HoyLocal) return Result.Failure("Assistant.Acceptance.FutureDate", "La fecha de la aceptación no puede ser posterior a hoy.");

        var aceptacion = new AssistantAcceptance
        {
            TenantId = request.TenantPublicId, TextVersion = request.TextVersion, AcceptedBy = request.AcceptedBy.Trim(), AcceptedByRole = request.AcceptedByRole.Trim(),
            AcceptedOn = request.AcceptedOn, RegisteredBy = maestro.Value.Nombre, CreatedBy = maestro.Value.Nombre,
        };
        admin.AssistantAcceptances.Add(aceptacion);
        await admin.SaveChangesAsync(ct);
        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.AsistenteAceptado, nameof(AssistantAcceptance), aceptacion.PublicId,
            request.TenantPublicId, new { version = aceptacion.TextVersion, by = aceptacion.AcceptedBy, role = aceptacion.AcceptedByRole, on = aceptacion.AcceptedOn }, reloj.UtcNow, logger, ct);
        return Result.Success();
    }
}

/// <summary>Fija el modelo, el nivel y el tope duro de una cooperativa.</summary>
public sealed record SetAssistantTenantSettingCommand(Guid TenantPublicId, string Model, int MaxLevel, decimal? HardMonthlyLimitUsd) : IRequest<Result>;

public sealed class SetAssistantTenantSettingCommandValidator : AbstractValidator<SetAssistantTenantSettingCommand>
{
    public SetAssistantTenantSettingCommandValidator()
    {
        RuleFor(x => x.TenantPublicId).NotEmpty().WithMessage("Indique la cooperativa.");
        RuleFor(x => x.Model).NotEmpty().WithMessage("Indique el modelo.").MaximumLength(60);
        RuleFor(x => x.MaxLevel).InclusiveBetween(1, ParametrosDelAsistente.NivelMasAltoDisponible).WithMessage($"El nivel va de 1 a {ParametrosDelAsistente.NivelMasAltoDisponible}.");
        RuleFor(x => x.HardMonthlyLimitUsd).GreaterThan(0).When(x => x.HardMonthlyLimitUsd is not null).WithMessage("El tope debe ser mayor que cero; déjelo vacío si no hay.");
    }
}

public sealed class SetAssistantTenantSettingCommandHandler(
    IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj, IAuditAppendOnlyWriter? auditoria = null,
    ILogger<SetAssistantTenantSettingCommandHandler>? logger = null) : IRequestHandler<SetAssistantTenantSettingCommand, Result>
{
    public async Task<Result> Handle(SetAssistantTenantSettingCommand request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);
        if (!await admin.Tenants.AsNoTracking().AnyAsync(t => t.PublicId == request.TenantPublicId, ct))
            return Result.Failure(ErroresDeModulos.CooperativaNoEncontrada(request.TenantPublicId));
        var modelo = request.Model.Trim();
        // Sin tarifa no hay cómo medir ni topar el gasto (FR-062).
        if (!await admin.AssistantModelRates.AsNoTracking().AnyAsync(r => r.Model == modelo && r.ValidFrom <= reloj.HoyLocal, ct))
            return Result.Failure("Assistant.Model.WithoutRate", $"El modelo «{modelo}» no tiene tarifa vigente. Agréguela primero.");

        var fila = await admin.AssistantTenantSettings.FirstOrDefaultAsync(s => s.TenantId == request.TenantPublicId, ct);
        if (fila is null)
        {
            fila = new AssistantTenantSetting { TenantId = request.TenantPublicId, CreatedBy = maestro.Value.Nombre };
            admin.AssistantTenantSettings.Add(fila);
        }
        fila.Model = modelo;
        fila.MaxLevel = request.MaxLevel;
        fila.HardMonthlyLimitUsd = request.HardMonthlyLimitUsd;
        fila.UpdatedBy = maestro.Value.Nombre;
        await admin.SaveChangesAsync(ct);
        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.AsistenteConfigurado, nameof(AssistantTenantSetting), fila.PublicId,
            request.TenantPublicId, new { model = modelo, maxLevel = request.MaxLevel, hardMonthlyLimitUsd = request.HardMonthlyLimitUsd }, reloj.UtcNow, logger, ct);
        return Result.Success();
    }
}

/// <summary>Agrega la tarifa de un modelo desde una fecha (FR-062). Lo ya medido no se recalcula.</summary>
public sealed record AddAssistantModelRateCommand(
    string Model, DateOnly ValidFrom, decimal InputPerMillion, decimal CacheWritePerMillion, decimal CacheReadPerMillion, decimal OutputPerMillion,
    int? LongRequestFromTokens, decimal LongRequestFactor) : IRequest<Result>;

public sealed class AddAssistantModelRateCommandValidator : AbstractValidator<AddAssistantModelRateCommand>
{
    public AddAssistantModelRateCommandValidator()
    {
        RuleFor(x => x.Model).NotEmpty().WithMessage("Indique el modelo.").MaximumLength(60);
        RuleFor(x => x.ValidFrom).NotEmpty().WithMessage("Indique desde cuándo rige.");
        RuleFor(x => x.InputPerMillion).GreaterThan(0).WithMessage("El precio de entrada debe ser mayor que cero.");
        RuleFor(x => x.CacheWritePerMillion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CacheReadPerMillion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.OutputPerMillion).GreaterThan(0).WithMessage("El precio de salida debe ser mayor que cero.");
        RuleFor(x => x.LongRequestFromTokens).GreaterThan(0).When(x => x.LongRequestFromTokens is not null);
        RuleFor(x => x.LongRequestFactor).GreaterThanOrEqualTo(1).WithMessage("El factor de peticiones largas es 1 o más.");
    }
}

public sealed class AddAssistantModelRateCommandHandler(
    IAdminDbContext admin, ICurrentCentralUserContext usuario, IDateTimeService reloj, IAuditAppendOnlyWriter? auditoria = null,
    ILogger<AddAssistantModelRateCommandHandler>? logger = null) : IRequestHandler<AddAssistantModelRateCommand, Result>
{
    public async Task<Result> Handle(AddAssistantModelRateCommand request, CancellationToken ct)
    {
        var maestro = MaestroDePlataforma.De(usuario);
        if (maestro.IsFailure) return Result.Failure(maestro.Error);
        var modelo = request.Model.Trim();
        if (await admin.AssistantModelRates.AsNoTracking().AnyAsync(r => r.Model == modelo && r.ValidFrom == request.ValidFrom, ct))
            return Result.Failure("Assistant.Rate.Duplicate", $"«{modelo}» ya tiene una tarifa desde el {request.ValidFrom:yyyy-MM-dd}.");
        var tarifa = new AssistantModelRate
        {
            Model = modelo, ValidFrom = request.ValidFrom, InputPerMillion = request.InputPerMillion, CacheWritePerMillion = request.CacheWritePerMillion,
            CacheReadPerMillion = request.CacheReadPerMillion, OutputPerMillion = request.OutputPerMillion, LongRequestFromTokens = request.LongRequestFromTokens,
            LongRequestFactor = request.LongRequestFactor, CreatedBy = maestro.Value.Nombre,
        };
        admin.AssistantModelRates.Add(tarifa);
        await admin.SaveChangesAsync(ct);
        await AuditoriaDePlataforma.RegistrarAsync(auditoria, maestro.Value, AuditoriaDePlataforma.AsistenteTarifa, nameof(AssistantModelRate), tarifa.PublicId, null, request,
            reloj.UtcNow, logger, ct);
        return Result.Success();
    }
}
