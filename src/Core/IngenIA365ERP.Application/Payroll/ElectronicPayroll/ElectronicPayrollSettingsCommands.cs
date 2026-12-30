using System.Text.RegularExpressions;
using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Enums.Dian;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>La habilitación tal como está, qué falta y qué servicios ofrece esta instalación.</summary>
public sealed record GetElectronicPayrollSettingsQuery : IRequest<Result<ElectronicPayrollSettingsDto>>;

public sealed class GetElectronicPayrollSettingsQueryValidator : AbstractValidator<GetElectronicPayrollSettingsQuery>;

/// <param name="TestingEndpoints">Las claves de servicio para pruebas; vacía si la instalación no tiene ninguna.</param>
public sealed record ElectronicPayrollSettingsDto(
    DianEnvironment Environment, Guid? ConectaTenantId, string? ServiceEndpointKey, string? PayrollPrefix, string? AdjustmentPrefix, string? WorkDisabilityTypeCode,
    string? WorkplaceMunicipalityCode, string? WorkplaceAddress, bool IsEnabled, DateTime? EnabledAt, string? EnabledBy, IReadOnlyList<string> Missing, IReadOnlyList<string> TestingEndpoints, IReadOnlyList<string> ProductionEndpoints)
{
    public static ElectronicPayrollSettingsDto From(ElectronicPayrollSettings? s, IElectronicPayrollGateway gateway) => new(
        s?.Environment ?? DianEnvironment.Testing, s?.ConectaTenantId, s?.ServiceEndpointKey, s?.PayrollPrefix, s?.AdjustmentPrefix, s?.WorkDisabilityTypeCode,
        Blank(s?.EmployerMunicipalityDaneCode), Blank(s?.EmployerAddress),
        s?.IsEnabled ?? false, s?.EnabledAt, s?.EnabledBy, ElectronicPayrollSettingsRules.Missing(s),
        gateway.Endpoints(DianEnvironment.Testing), gateway.Endpoints(DianEnvironment.Production));

    private static string? Blank(string? t) => string.IsNullOrWhiteSpace(t) ? null : t;
}

public sealed class GetElectronicPayrollSettingsQueryHandler(IApplicationDbContext db, IElectronicPayrollGateway gateway)
    : IRequestHandler<GetElectronicPayrollSettingsQuery, Result<ElectronicPayrollSettingsDto>>
{
    public async Task<Result<ElectronicPayrollSettingsDto>> Handle(GetElectronicPayrollSettingsQuery request, CancellationToken ct) =>
        Result.Success(ElectronicPayrollSettingsDto.From(await db.ElectronicPayrollSettings.AsNoTracking().FirstOrDefaultAsync(ct), gateway));
}

/// <summary>Guarda la habilitación. Ningún secreto pasa por aquí: la credencial vive en el Secret de la plataforma.</summary>
/// <param name="WorkplaceMunicipalityCode">Lugar de trabajo de quien no lo tiene en su ficha (código DANE de cinco dígitos).</param>
public sealed record UpdateElectronicPayrollSettingsCommand(
    DianEnvironment Environment, Guid? ConectaTenantId, string? ServiceEndpointKey, string? PayrollPrefix, string? AdjustmentPrefix, string? WorkDisabilityTypeCode,
    string? WorkplaceMunicipalityCode = null, string? WorkplaceAddress = null)
    : IRequest<Result<ElectronicPayrollSettingsDto>>;

public sealed partial class UpdateElectronicPayrollSettingsCommandValidator : AbstractValidator<UpdateElectronicPayrollSettingsCommand>
{
    [GeneratedRegex("^[A-Za-z0-9]{1,4}$")]
    private static partial Regex Prefijo();

    public UpdateElectronicPayrollSettingsCommandValidator()
    {
        RuleFor(x => x.Environment).IsInEnum();
        RuleFor(x => x.ServiceEndpointKey).MaximumLength(60);
        RuleFor(x => x.PayrollPrefix).Must(EsPrefijo).WithMessage("El prefijo de nómina son hasta 4 letras o números, como está en Conecta.");
        RuleFor(x => x.AdjustmentPrefix).Must(EsPrefijo).WithMessage("El prefijo de notas de ajuste son hasta 4 letras o números, como está en Conecta.");
        // Regla del ERP: Conecta lleva un contador por tipo de documento, y con el mismo prefijo dos documentos distintos tendrían el mismo número.
        RuleFor(x => x.AdjustmentPrefix)
            .Must((x, ajuste) => string.IsNullOrWhiteSpace(ajuste) || !string.Equals(ajuste.Trim(), x.PayrollPrefix?.Trim(), StringComparison.OrdinalIgnoreCase))
            .WithMessage("El prefijo de notas de ajuste debe ser distinto al de nómina.");
        RuleFor(x => x.WorkDisabilityTypeCode).Must(c => string.IsNullOrWhiteSpace(c) || c is "2" or "3")
            .WithMessage("El tipo de incapacidad laboral es 2 (profesional) o 3 (laboral).");
        RuleFor(x => x.WorkplaceMunicipalityCode).Must(c => string.IsNullOrWhiteSpace(c) || c.Trim() is { Length: 5 } t && t.All(char.IsAsciiDigit))
            .WithMessage("El municipio es el código DANE de cinco dígitos.");
        RuleFor(x => x.WorkplaceAddress).MaximumLength(120);
    }

    private static bool EsPrefijo(string? p) => string.IsNullOrWhiteSpace(p) || Prefijo().IsMatch(p.Trim());
}

public sealed class UpdateElectronicPayrollSettingsCommandHandler(
    IApplicationDbContext db, IElectronicPayrollGateway gateway, IDateTimeService clock, ICurrentUserService user, PayrollAuditEmitter audit)
    : IRequestHandler<UpdateElectronicPayrollSettingsCommand, Result<ElectronicPayrollSettingsDto>>
{
    public async Task<Result<ElectronicPayrollSettingsDto>> Handle(UpdateElectronicPayrollSettingsCommand request, CancellationToken ct)
    {
        var s = await db.ElectronicPayrollSettings.FirstOrDefaultAsync(ct);
        var antes = s is null ? null : ElectronicPayrollSettingsAudit.Of(s);
        if (s is null)
        {
            s = new ElectronicPayrollSettings { CreatedAt = clock.UtcNow, CreatedBy = user.UserName };
            db.ElectronicPayrollSettings.Add(s);
        }
        s.Environment = request.Environment;
        s.ConectaTenantId = request.ConectaTenantId is { } id && id != Guid.Empty ? id : null;
        s.ServiceEndpointKey = Clean(request.ServiceEndpointKey);
        s.PayrollPrefix = Clean(request.PayrollPrefix);
        s.AdjustmentPrefix = Clean(request.AdjustmentPrefix);
        s.WorkDisabilityTypeCode = Clean(request.WorkDisabilityTypeCode);
        s.EmployerMunicipalityDaneCode = Clean(request.WorkplaceMunicipalityCode) ?? string.Empty;
        s.EmployerAddress = Clean(request.WorkplaceAddress) ?? string.Empty;
        s.UpdatedAt = clock.UtcNow;
        s.UpdatedBy = user.UserName;

        // Encendida, no puede quedar a medias: se apaga primero.
        if (s.IsEnabled && ElectronicPayrollSettingsRules.WhyNotReady(s, gateway) is { } falta) return Result.Failure<ElectronicPayrollSettingsDto>(falta);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollEnablementChanged, nameof(ElectronicPayrollSettings), s.PublicId, antes, ElectronicPayrollSettingsAudit.Of(s), ct);
        return Result.Success(ElectronicPayrollSettingsDto.From(s, gateway));
    }

    private static string? Clean(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
}

/// <summary>Enciende o apaga la transmisión. Apagada, no sale nada nuevo; lo que Conecta ya recibió se sigue hasta saber cómo terminó.</summary>
public sealed record SetElectronicPayrollEnabledCommand(bool Enabled) : IRequest<Result<ElectronicPayrollSettingsDto>>;

public sealed class SetElectronicPayrollEnabledCommandValidator : AbstractValidator<SetElectronicPayrollEnabledCommand>;

public sealed class SetElectronicPayrollEnabledCommandHandler(
    IApplicationDbContext db, IElectronicPayrollGateway gateway, IDateTimeService clock, ICurrentUserService user, PayrollAuditEmitter audit)
    : IRequestHandler<SetElectronicPayrollEnabledCommand, Result<ElectronicPayrollSettingsDto>>
{
    public async Task<Result<ElectronicPayrollSettingsDto>> Handle(SetElectronicPayrollEnabledCommand request, CancellationToken ct)
    {
        var s = await db.ElectronicPayrollSettings.FirstOrDefaultAsync(ct);
        if (request.Enabled && ElectronicPayrollSettingsRules.WhyNotReady(s, gateway) is { } falta) return Result.Failure<ElectronicPayrollSettingsDto>(falta);
        if (s is null || s.IsEnabled == request.Enabled) return Result.Success(ElectronicPayrollSettingsDto.From(s, gateway));

        var antes = ElectronicPayrollSettingsAudit.Of(s);
        s.IsEnabled = request.Enabled;
        s.EnabledAt = request.Enabled ? clock.UtcNow : null;
        s.EnabledBy = request.Enabled ? user.UserName : null;
        s.UpdatedAt = clock.UtcNow;
        s.UpdatedBy = user.UserName;
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync(AuditEventTypes.PayrollElectronicPayrollEnablementChanged, nameof(ElectronicPayrollSettings), s.PublicId, antes, ElectronicPayrollSettingsAudit.Of(s), ct);
        return Result.Success(ElectronicPayrollSettingsDto.From(s, gateway));
    }
}

/// <summary>Pregunta a Conecta por la cooperativa con lo guardado: si responde, si es el mismo ambiente y qué le falta. No envía documentos.</summary>
public sealed record CheckElectronicPayrollServiceQuery : IRequest<Result<PayrollGatewayCheck>>;

public sealed class CheckElectronicPayrollServiceQueryValidator : AbstractValidator<CheckElectronicPayrollServiceQuery>;

public sealed class CheckElectronicPayrollServiceQueryHandler(IApplicationDbContext db, IElectronicPayrollGateway gateway)
    : IRequestHandler<CheckElectronicPayrollServiceQuery, Result<PayrollGatewayCheck>>
{
    public async Task<Result<PayrollGatewayCheck>> Handle(CheckElectronicPayrollServiceQuery request, CancellationToken ct)
    {
        var s = await db.ElectronicPayrollSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (s is not { ConectaTenantId: { } tenant, ServiceEndpointKey: { } clave })
            return Result.Failure<PayrollGatewayCheck>(ElectronicPayrollErrors.SettingsIncomplete(ElectronicPayrollSettingsRules.Missing(s)));
        return Result.Success(await gateway.CheckAsync(new PayrollGatewayTarget(s.Environment, clave, tenant), ct));
    }
}

internal static class ElectronicPayrollSettingsAudit
{
    public static object Of(ElectronicPayrollSettings s) => new
    {
        environment = s.Environment.ToString(), tenant = s.ConectaTenantId, endpoint = s.ServiceEndpointKey, prefix = s.PayrollPrefix, adjustmentPrefix = s.AdjustmentPrefix,
        workDisability = s.WorkDisabilityTypeCode, municipality = s.EmployerMunicipalityDaneCode, address = s.EmployerAddress, enabled = s.IsEnabled,
    };
}
