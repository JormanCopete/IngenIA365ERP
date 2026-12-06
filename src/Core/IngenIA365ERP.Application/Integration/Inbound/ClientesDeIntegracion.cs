using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Entities.Integration.Inbound;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Integration.Inbound;

// Feature 033 (FR-002, FR-004, FR-060): el administrador de la cooperativa crea, configura, pausa y rota los clientes de integración. Un
// cliente son dos filas con el mismo PublicId: la identidad en la base administrativa (lo que valida /token) y la configuración en la de
// la cooperativa. Ningún DTO lleva un secreto, salvo el resultado de generarlo, una sola vez.

public sealed record SecretoDeClienteDto(Guid PublicId, string Prefix, DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt);

/// <summary>Una equivalencia: en facturación lleva el servicio de Transporte; en recaudo, el concepto vario (I5).</summary>
public sealed record EquivalenciaDeServicioDto(string ExternalCode, Guid ServicePublicId, string ServiceName,
    InboundTransactionKind Kind = InboundTransactionKind.ServicePayment, Guid? MiscConceptPublicId = null);

public sealed record ClienteDeIntegracionDto(
    Guid PublicId,
    string ClientId,
    string Name,
    InboundClientKind Kind,
    InboundClientStatus Status,
    InboundScopes Scopes,
    string? AllowedIps,
    int RateLimitPerMinute,
    InboundNoticePolicy NoticePolicy,
    Guid? PaymentMeansPublicId,
    string? PaymentMeansName,
    InboundKinds AllowedKinds,
    Guid? CollectionPaymentMeansPublicId,
    string? CollectionPaymentMeansName,
    string? WebhookUrl,
    bool HasWebhookSecret,
    InboundWebhookEvents WebhookEvents,
    IReadOnlyList<SecretoDeClienteDto> Secrets,
    IReadOnlyList<EquivalenciaDeServicioDto> ServiceMappings,
    Guid? ResponsibleUserPublicId = null,
    string? ResponsibleUserName = null);

/// <summary>Lo que se muestra una sola vez: el secreto en claro. No se guarda ni se audita.</summary>
public sealed record SecretoNuevoDto(Guid ClientPublicId, string ClientId, Guid SecretPublicId, string Secret);

/// <summary>Errores del módulo (los códigos terminan como el filtro de errores los traduce a HTTP).</summary>
public static class ErroresDeIntegracionEntrada
{
    public static Error ClienteNoExiste() => new("Integracion.Cliente.NotFound", "El cliente de integración no existe.");
    public static Error SinCooperativa() => new("Integracion.SinCooperativa", "No hay una cooperativa activa.");
    public static Error MedioNoAdmitido(string nombre) => new("Integracion.MedioNoAdmitido",
        $"El medio de pago {nombre} se arquea en caja; el recaudo por integración usa un medio sin arqueo (transferencia o recaudo) cuya cuenta es la puente.");
    public static Error MedioNoExiste() => new("Integracion.MedioNoExiste", "El medio de pago no existe o no está activo.");
    public static Error DosSecretosVivos() => new("Integracion.Secreto.Conflict",
        "El cliente ya tiene dos secretos vigentes: retire uno antes de generar otro.");
    public static Error SecretoNoExiste() => new("Integracion.Secreto.NotFound", "El secreto no existe o ya fue retirado.");
    public static Error UltimoSecreto() => new("Integracion.Secreto.Ultimo",
        "Es el único secreto vigente: si lo retira, el cliente no podrá entrar. Genere otro primero o pause el cliente.");
    public static Error CanalSinSecreto() => new("Integracion.Canal.SinSecreto", "El cliente del canal digital entra por su propia puerta: no usa secretos.");
    public static Error IpsInvalidas(IEnumerable<string> malas) => new("Validation.Integracion.Ips",
        $"No son direcciones ni redes válidas: {string.Join(", ", malas)}.");
    public static Error TipoNoAdmitido(string tipo) => new("Integracion.TipoNoAdmitido",
        $"Este cliente no está habilitado para registros de {tipo}. La cooperativa lo habilita en la configuración del cliente.");
    public static Error ConceptoNoExiste(string codigo) => new("Integracion.ConceptoNoExiste",
        $"El concepto de «{codigo}» no existe, no está activo o no es de ingreso.");
    public static Error EquivalenciaSinDestino(string codigo) => new("Validation.Integracion.Equivalencia",
        $"La equivalencia de «{codigo}» lleva un servicio de Transporte (facturación) o un concepto de Recaudo (recaudo), según su tipo.");
    public static Error ResponsableNoExiste() => new("Integracion.ResponsableNoExiste",
        "La persona responsable no es un usuario activo de la cooperativa.");
    public static Error ServicioNoExiste(string codigo) => new("Integracion.ServicioNoExiste", $"El servicio de «{codigo}» no existe o no está activo.");
}

// ---------------------------------------------------------------- consultas

public sealed record ListInboundClientsQuery : IRequest<Result<IReadOnlyList<ClienteDeIntegracionDto>>>;

public sealed record GetInboundClientQuery(Guid PublicId) : IRequest<Result<ClienteDeIntegracionDto>>;

public sealed class ConsultasDeClientesHandler(IApplicationDbContext db, IAdminDbContext admin)
    : IRequestHandler<ListInboundClientsQuery, Result<IReadOnlyList<ClienteDeIntegracionDto>>>,
      IRequestHandler<GetInboundClientQuery, Result<ClienteDeIntegracionDto>>
{
    public async Task<Result<IReadOnlyList<ClienteDeIntegracionDto>>> Handle(ListInboundClientsQuery request, CancellationToken ct) =>
        Result.Success<IReadOnlyList<ClienteDeIntegracionDto>>(await LeerAsync(null, ct));

    public async Task<Result<ClienteDeIntegracionDto>> Handle(GetInboundClientQuery request, CancellationToken ct)
    {
        var uno = await LeerAsync(request.PublicId, ct);
        return uno.Count == 0 ? Result.Failure<ClienteDeIntegracionDto>(ErroresDeIntegracionEntrada.ClienteNoExiste()) : Result.Success(uno[0]);
    }

    private async Task<IReadOnlyList<ClienteDeIntegracionDto>> LeerAsync(Guid? publicId, CancellationToken ct)
    {
        var q = db.InboundClients.AsNoTracking().Include(c => c.ServiceMappings).AsQueryable();
        if (publicId is Guid p) q = q.Where(c => c.PublicId == p);
        var clientes = await q.OrderBy(c => c.Name).ToListAsync(ct);
        if (clientes.Count == 0) return [];

        var ids = clientes.Select(c => c.PublicId).ToList();
        var identidades = await admin.IntegrationClients.AsNoTracking().Include(c => c.Secrets)
            .Where(c => ids.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, ct);
        var medios = await db.PaymentMeans.AsNoTracking().Select(m => new { m.Id, m.PublicId, m.Name }).ToDictionaryAsync(m => m.Id, ct);
        var vivas = clientes.SelectMany(c => c.ServiceMappings).Where(m => !m.IsDeleted).ToList();
        var servicioIds = vivas.Where(m => m.TransportServiceId is not null).Select(m => m.TransportServiceId!.Value).Distinct().ToList();
        var servicios = await db.TransportServices.AsNoTracking().Where(s => servicioIds.Contains(s.Id))
            .Select(s => new { s.Id, s.PublicId, s.Name }).ToDictionaryAsync(s => s.Id, ct);
        var conceptoIds = vivas.Where(m => m.MiscConceptId is not null).Select(m => m.MiscConceptId!.Value).Distinct().ToList();
        var conceptos = await db.MiscConcepts.AsNoTracking().Where(c => conceptoIds.Contains(c.Id))
            .Select(c => new { c.Id, c.PublicId, c.Code, c.Name }).ToDictionaryAsync(c => c.Id, ct);
        var responsableIds = clientes.Where(c => c.ResponsibleUserId is not null).Select(c => c.ResponsibleUserId!.Value).Distinct().ToList();
        var responsables = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => responsableIds.Contains(u.Id))
            .Select(u => new { u.Id, u.PublicId, Nombre = u.Email ?? u.Username }).ToDictionaryAsync(u => u.Id, ct);

        return clientes.Select(c =>
        {
            var id = identidades.GetValueOrDefault(c.PublicId);
            var medio = c.PaymentMeansId is int m ? medios.GetValueOrDefault(m) : null;
            var medioDeRecaudo = c.CollectionPaymentMeansId is int mr ? medios.GetValueOrDefault(mr) : null;
            var responsable = c.ResponsibleUserId is int ru ? responsables.GetValueOrDefault(ru) : null;
            return new ClienteDeIntegracionDto(c.PublicId, c.ClientId, c.Name, c.Kind,
                id?.Status ?? InboundClientStatus.Paused, id?.Scopes ?? InboundScopes.None, id?.AllowedIps, id?.RateLimitPerMinute ?? 0,
                c.NoticePolicy, medio?.PublicId, medio?.Name, c.AllowedKinds, medioDeRecaudo?.PublicId, medioDeRecaudo?.Name, c.WebhookUrl, c.WebhookSecretProtected is not null, c.WebhookEvents,
                (id?.Secrets ?? []).Where(s => s.RevokedAt is null && !s.IsDeleted).OrderBy(s => s.CreatedAt)
                    .Select(s => new SecretoDeClienteDto(s.PublicId, s.Prefix, s.CreatedAt, s.ExpiresAt, s.LastUsedAt)).ToList(),
                c.ServiceMappings.Where(x => !x.IsDeleted).OrderBy(x => x.Kind).ThenBy(x => x.ExternalCode)
                    .Select(x => x.Kind == InboundTransactionKind.Collection
                        ? conceptos.GetValueOrDefault(x.MiscConceptId ?? 0) is { } k
                            ? new EquivalenciaDeServicioDto(x.ExternalCode, Guid.Empty, $"{k.Code} · {k.Name}", x.Kind, k.PublicId)
                            : new EquivalenciaDeServicioDto(x.ExternalCode, Guid.Empty, "(concepto retirado)", x.Kind)
                        : servicios.GetValueOrDefault(x.TransportServiceId ?? 0) is { } s
                            ? new EquivalenciaDeServicioDto(x.ExternalCode, s.PublicId, s.Name)
                            : new EquivalenciaDeServicioDto(x.ExternalCode, Guid.Empty, "(servicio retirado)"))
                    .ToList(),
                responsable?.PublicId, responsable?.Nombre);
        }).ToList();
    }
}

// ---------------------------------------------------------------- crear

/// <summary>Crea un cliente externo y su primer secreto, que la respuesta trae una sola vez.</summary>
public sealed record CreateInboundClientCommand(
    string Name,
    InboundNoticePolicy NoticePolicy,
    Guid? PaymentMeansPublicId,
    InboundScopes Scopes = InboundScopes.All,
    string? AllowedIps = null,
    int RateLimitPerMinute = 120,
    Guid? ResponsibleUserPublicId = null) : IRequest<Result<SecretoNuevoDto>>;

public sealed class CreateInboundClientCommandValidator : AbstractValidator<CreateInboundClientCommand>
{
    public CreateInboundClientCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Scopes).Must(s => s != InboundScopes.None && (s & ~InboundScopes.All) == 0).WithMessage("Elija al menos un permiso.");
        RuleFor(x => x.RateLimitPerMinute).InclusiveBetween(1, 6000);
        RuleFor(x => x.AllowedIps).MaximumLength(500);
        RuleFor(x => x.NoticePolicy).IsInEnum();
    }
}

public sealed class CreateInboundClientCommandHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentTenantService cooperativa,
    ICurrentUserService usuario, IDateTimeService reloj) : IRequestHandler<CreateInboundClientCommand, Result<SecretoNuevoDto>>
{
    public async Task<Result<SecretoNuevoDto>> Handle(CreateInboundClientCommand request, CancellationToken ct)
    {
        if (!Guid.TryParse(cooperativa.TenantId, out var tenant)) return Result.Failure<SecretoNuevoDto>(ErroresDeIntegracionEntrada.SinCooperativa());
        var malas = SecretosDeIntegracion.EntradasInvalidas(request.AllowedIps);
        if (malas.Count > 0) return Result.Failure<SecretoNuevoDto>(ErroresDeIntegracionEntrada.IpsInvalidas(malas));
        var medio = await ReglasDeClientes.MedioAsync(db, request.PaymentMeansPublicId, ct);
        if (medio.IsFailure) return Result.Failure<SecretoNuevoDto>(medio.Error);
        var responsable = await ReglasDeClientes.ResponsableAsync(db, request.ResponsibleUserPublicId, ct);
        if (responsable.IsFailure) return Result.Failure<SecretoNuevoDto>(responsable.Error);

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "sistema";
        var publicId = Guid.NewGuid();
        var clientId = SecretosDeIntegracion.NuevoClientId();

        // Primero la configuración (sin credenciales no sirve de nada si lo segundo falla); después la identidad con su secreto.
        db.InboundClients.Add(new InboundClient
        {
            PublicId = publicId, ClientId = clientId, Name = request.Name.Trim(), Kind = InboundClientKind.External,
            NoticePolicy = request.NoticePolicy, PaymentMeansId = medio.Value, ResponsibleUserId = responsable.Value, CreatedAt = ahora, CreatedBy = quien,
        });
        await db.SaveChangesAsync(ct);

        var generado = SecretosDeIntegracion.Generar();
        var identidad = new IntegrationClient
        {
            PublicId = publicId, ClientId = clientId, TenantId = tenant, Name = request.Name.Trim(), Kind = InboundClientKind.External,
            Status = InboundClientStatus.Active, Scopes = request.Scopes, AllowedIps = Limpia(request.AllowedIps),
            RateLimitPerMinute = request.RateLimitPerMinute, CreatedAt = ahora, CreatedBy = quien,
        };
        var secreto = new IntegrationClientSecret
        {
            Client = identidad, Hash = generado.Huella, Salt = generado.Sal, Prefix = generado.Prefijo, CreatedAt = ahora, CreatedBy = quien,
        };
        identidad.Secrets.Add(secreto);
        admin.IntegrationClients.Add(identidad);
        await admin.SaveChangesAsync(ct);

        return Result.Success(new SecretoNuevoDto(publicId, clientId, secreto.PublicId, generado.Secreto));
    }

    internal static string? Limpia(string? ips) => string.IsNullOrWhiteSpace(ips) ? null : ips.Trim();
}

// ---------------------------------------------------------------- configurar

public sealed record UpdateInboundClientCommand(
    Guid PublicId,
    string Name,
    InboundNoticePolicy NoticePolicy,
    Guid? PaymentMeansPublicId,
    InboundScopes Scopes,
    string? AllowedIps,
    int RateLimitPerMinute,
    string? WebhookUrl,
    InboundWebhookEvents WebhookEvents,
    InboundKinds? AllowedKinds = null,
    Guid? CollectionPaymentMeansPublicId = null,
    Guid? ResponsibleUserPublicId = null) : IRequest<Result>;

public sealed class UpdateInboundClientCommandValidator : AbstractValidator<UpdateInboundClientCommand>
{
    public UpdateInboundClientCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Scopes).Must(s => s != InboundScopes.None && (s & ~InboundScopes.All) == 0).WithMessage("Elija al menos un permiso.");
        RuleFor(x => x.RateLimitPerMinute).InclusiveBetween(1, 6000);
        RuleFor(x => x.AllowedIps).MaximumLength(500);
        RuleFor(x => x.NoticePolicy).IsInEnum();
        RuleFor(x => x.AllowedKinds).Must(k => k is null || (k != InboundKinds.None && (k & ~InboundKinds.All) == 0))
            .WithMessage("Elija al menos un tipo de registro.");
        RuleFor(x => x.WebhookUrl).MaximumLength(400)
            .Must(u => string.IsNullOrWhiteSpace(u) || (Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("El webhook va a una URL https completa.");
    }
}

public sealed class UpdateInboundClientCommandHandler(IApplicationDbContext db, IAdminDbContext admin, ICurrentUserService usuario, IDateTimeService reloj)
    : IRequestHandler<UpdateInboundClientCommand, Result>
{
    public async Task<Result> Handle(UpdateInboundClientCommand request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        var identidad = await admin.IntegrationClients.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (cliente is null || identidad is null) return Result.Failure(ErroresDeIntegracionEntrada.ClienteNoExiste());
        var malas = SecretosDeIntegracion.EntradasInvalidas(request.AllowedIps);
        if (malas.Count > 0) return Result.Failure(ErroresDeIntegracionEntrada.IpsInvalidas(malas));
        var medio = await ReglasDeClientes.MedioAsync(db, request.PaymentMeansPublicId, ct);
        if (medio.IsFailure) return Result.Failure(medio.Error);
        var medioDeRecaudo = await ReglasDeClientes.MedioAsync(db, request.CollectionPaymentMeansPublicId, ct);
        if (medioDeRecaudo.IsFailure) return Result.Failure(medioDeRecaudo.Error);
        var responsable = await ReglasDeClientes.ResponsableAsync(db, request.ResponsibleUserPublicId, ct);
        if (responsable.IsFailure) return Result.Failure(responsable.Error);

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "sistema";
        cliente.Name = request.Name.Trim();
        cliente.NoticePolicy = request.NoticePolicy;
        cliente.PaymentMeansId = medio.Value;
        cliente.CollectionPaymentMeansId = medioDeRecaudo.Value;
        cliente.ResponsibleUserId = responsable.Value;
        if (request.AllowedKinds is { } tipos) cliente.AllowedKinds = tipos & InboundKinds.All;
        cliente.WebhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim();
        cliente.WebhookEvents = request.WebhookEvents & InboundWebhookEvents.All;
        cliente.UpdatedAt = ahora;
        cliente.UpdatedBy = quien;
        await db.SaveChangesAsync(ct);

        var ips = CreateInboundClientCommandHandler.Limpia(request.AllowedIps);
        // Lo que restringe la entrada (permisos, IP) vence los tokens ya emitidos; el nombre y el límite no.
        if (identidad.Scopes != request.Scopes || identidad.AllowedIps != ips) identidad.SecurityVersion++;
        identidad.Name = cliente.Name;
        identidad.Scopes = request.Scopes;
        identidad.AllowedIps = ips;
        identidad.RateLimitPerMinute = request.RateLimitPerMinute;
        identidad.UpdatedAt = ahora;
        identidad.UpdatedBy = quien;
        await admin.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Pausa o reactiva un cliente, con motivo. Pausar vence sus tokens en la siguiente petición.</summary>
public sealed record SetInboundClientStatusCommand(Guid PublicId, InboundClientStatus Status, string Reason) : IRequest<Result>;

public sealed class SetInboundClientStatusCommandValidator : AbstractValidator<SetInboundClientStatusCommand>
{
    public SetInboundClientStatusCommandValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
    }
}

public sealed class SetInboundClientStatusCommandHandler(IAdminDbContext admin, ICurrentUserService usuario, IDateTimeService reloj)
    : IRequestHandler<SetInboundClientStatusCommand, Result>
{
    public async Task<Result> Handle(SetInboundClientStatusCommand request, CancellationToken ct)
    {
        var identidad = await admin.IntegrationClients.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (identidad is null) return Result.Failure(ErroresDeIntegracionEntrada.ClienteNoExiste());
        if (identidad.Status == request.Status) return Result.Success();
        identidad.Status = request.Status;
        identidad.SecurityVersion++;
        identidad.UpdatedAt = reloj.UtcNow;
        identidad.UpdatedBy = usuario.UserName ?? "sistema";
        await admin.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------------------------------------------------------------- secretos

/// <summary>
/// Genera un secreto nuevo (FR-004). Si ya hay uno vigente sin vencimiento, se le ponen 30 días para que el integrador cambie sin cortar;
/// con dos vigentes, no se genera otro.
/// </summary>
public sealed record RotateInboundClientSecretCommand(Guid PublicId) : IRequest<Result<SecretoNuevoDto>>;

public sealed class RotateInboundClientSecretCommandHandler(IAdminDbContext admin, ICurrentUserService usuario, IDateTimeService reloj)
    : IRequestHandler<RotateInboundClientSecretCommand, Result<SecretoNuevoDto>>
{
    public static readonly TimeSpan GraciaDelAnterior = TimeSpan.FromDays(30);

    public async Task<Result<SecretoNuevoDto>> Handle(RotateInboundClientSecretCommand request, CancellationToken ct)
    {
        var identidad = await admin.IntegrationClients.Include(c => c.Secrets).FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (identidad is null) return Result.Failure<SecretoNuevoDto>(ErroresDeIntegracionEntrada.ClienteNoExiste());
        if (identidad.Kind == InboundClientKind.Channel) return Result.Failure<SecretoNuevoDto>(ErroresDeIntegracionEntrada.CanalSinSecreto());

        var ahora = reloj.UtcNow;
        var vivos = identidad.Secrets.Where(s => s.VigenteEn(ahora)).ToList();
        if (vivos.Count >= 2) return Result.Failure<SecretoNuevoDto>(ErroresDeIntegracionEntrada.DosSecretosVivos());
        foreach (var viejo in vivos.Where(s => s.ExpiresAt is null)) viejo.ExpiresAt = ahora + GraciaDelAnterior;

        var quien = usuario.UserName ?? "sistema";
        var generado = SecretosDeIntegracion.Generar();
        var secreto = new IntegrationClientSecret
        {
            ClientId = identidad.Id, Hash = generado.Huella, Salt = generado.Sal, Prefix = generado.Prefijo, CreatedAt = ahora, CreatedBy = quien,
        };
        admin.IntegrationClientSecrets.Add(secreto);
        identidad.UpdatedAt = ahora;
        identidad.UpdatedBy = quien;
        await admin.SaveChangesAsync(ct);
        return Result.Success(new SecretoNuevoDto(identidad.PublicId, identidad.ClientId, secreto.PublicId, generado.Secreto));
    }
}

/// <summary>Retira un secreto ya mismo. No se retira el único vigente: dejaría al cliente fuera sin decirlo.</summary>
public sealed record RevokeInboundClientSecretCommand(Guid ClientPublicId, Guid SecretPublicId) : IRequest<Result>;

public sealed class RevokeInboundClientSecretCommandHandler(IAdminDbContext admin, ICurrentUserService usuario, IDateTimeService reloj)
    : IRequestHandler<RevokeInboundClientSecretCommand, Result>
{
    public async Task<Result> Handle(RevokeInboundClientSecretCommand request, CancellationToken ct)
    {
        var identidad = await admin.IntegrationClients.Include(c => c.Secrets).FirstOrDefaultAsync(c => c.PublicId == request.ClientPublicId, ct);
        if (identidad is null) return Result.Failure(ErroresDeIntegracionEntrada.ClienteNoExiste());
        var ahora = reloj.UtcNow;
        var secreto = identidad.Secrets.FirstOrDefault(s => s.PublicId == request.SecretPublicId && s.VigenteEn(ahora));
        if (secreto is null) return Result.Failure(ErroresDeIntegracionEntrada.SecretoNoExiste());
        if (identidad.Secrets.Count(s => s.VigenteEn(ahora)) == 1 && identidad.Status == InboundClientStatus.Active)
            return Result.Failure(ErroresDeIntegracionEntrada.UltimoSecreto());

        secreto.RevokedAt = ahora;
        secreto.RevokedBy = usuario.UserName ?? "sistema";
        identidad.SecurityVersion++;
        await admin.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Genera el secreto de firma del webhook; la respuesta lo trae una sola vez y se guarda cifrado.</summary>
public sealed record GenerateInboundWebhookSecretCommand(Guid PublicId) : IRequest<Result<string>>;

public sealed class GenerateInboundWebhookSecretCommandHandler(IApplicationDbContext db, ProtectorDeSecretosDeWebhook protector, ICurrentUserService usuario,
    IDateTimeService reloj) : IRequestHandler<GenerateInboundWebhookSecretCommand, Result<string>>
{
    public async Task<Result<string>> Handle(GenerateInboundWebhookSecretCommand request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.FirstOrDefaultAsync(c => c.PublicId == request.PublicId, ct);
        if (cliente is null) return Result.Failure<string>(ErroresDeIntegracionEntrada.ClienteNoExiste());
        var secreto = SecretosDeIntegracion.NuevoSecretoDeWebhook();
        cliente.WebhookSecretProtected = protector.Proteger(secreto);
        cliente.UpdatedAt = reloj.UtcNow;
        cliente.UpdatedBy = usuario.UserName ?? "sistema";
        await db.SaveChangesAsync(ct);
        return Result.Success(secreto);
    }
}

/// <summary>El único que cifra y descifra el secreto del webhook (DataProtection, propósito propio por cooperativa).</summary>
public sealed class ProtectorDeSecretosDeWebhook(IDataProtectionProvider proveedor, ICurrentTenantService cooperativa)
{
    private const string Proposito = "IngenIA365ERP.Integracion.Entrada.Webhook.v1";

    private IDataProtector Protector() => proveedor.CreateProtector(Proposito, cooperativa.TenantId ?? "sin-cooperativa");

    public string Proteger(string secreto) => Protector().Protect(secreto);

    public string Revelar(string protegido) => Protector().Unprotect(protegido);
}

// ---------------------------------------------------------------- equivalencias

/// <summary>Una equivalencia: facturación con <see cref="ServicePublicId"/>; recaudo con <see cref="MiscConceptPublicId"/> (I5).</summary>
public sealed record EquivalenciaInput(string ExternalCode, Guid ServicePublicId,
    InboundTransactionKind Kind = InboundTransactionKind.ServicePayment, Guid? MiscConceptPublicId = null);

/// <summary>Reemplaza las equivalencias de servicio del cliente (código del integrador → servicio de Transporte).</summary>
public sealed record SetInboundServiceMappingsCommand(Guid ClientPublicId, IReadOnlyList<EquivalenciaInput> Mappings) : IRequest<Result>;

public sealed class SetInboundServiceMappingsCommandValidator : AbstractValidator<SetInboundServiceMappingsCommand>
{
    public SetInboundServiceMappingsCommandValidator()
    {
        RuleFor(x => x.Mappings).NotNull();
        RuleForEach(x => x.Mappings).ChildRules(m =>
        {
            m.RuleFor(e => e.ExternalCode).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9._:-]+$")
                .WithMessage("El código del integrador va sin espacios: letras, números y . _ : -");
        });
        RuleFor(x => x.Mappings).Must(l => l is null || l.Select(m => (m.Kind, m.ExternalCode.Trim().ToUpperInvariant())).Distinct().Count() == l.Count)
            .WithMessage("Un código del integrador aparece dos veces en el mismo tipo.");
    }
}

public sealed class SetInboundServiceMappingsCommandHandler(IApplicationDbContext db, ICurrentUserService usuario, IDateTimeService reloj)
    : IRequestHandler<SetInboundServiceMappingsCommand, Result>
{
    public async Task<Result> Handle(SetInboundServiceMappingsCommand request, CancellationToken ct)
    {
        var cliente = await db.InboundClients.Include(c => c.ServiceMappings).FirstOrDefaultAsync(c => c.PublicId == request.ClientPublicId, ct);
        if (cliente is null) return Result.Failure(ErroresDeIntegracionEntrada.ClienteNoExiste());

        var deFacturacion = request.Mappings.Where(m => m.Kind != InboundTransactionKind.Collection).ToList();
        var deRecaudo = request.Mappings.Where(m => m.Kind == InboundTransactionKind.Collection).ToList();
        foreach (var m in deRecaudo.Where(m => m.MiscConceptPublicId is null))
            return Result.Failure(ErroresDeIntegracionEntrada.EquivalenciaSinDestino(m.ExternalCode));

        var pedidos = deFacturacion.Select(m => m.ServicePublicId).Distinct().ToList();
        var servicios = await db.TransportServices.AsNoTracking().Where(s => pedidos.Contains(s.PublicId) && s.IsActive)
            .ToDictionaryAsync(s => s.PublicId, s => s.Id, ct);
        foreach (var m in deFacturacion.Where(m => !servicios.ContainsKey(m.ServicePublicId)))
            return Result.Failure(ErroresDeIntegracionEntrada.ServicioNoExiste(m.ExternalCode));
        var pedidosDeRecaudo = deRecaudo.Select(m => m.MiscConceptPublicId!.Value).Distinct().ToList();
        var conceptos = await db.MiscConcepts.AsNoTracking()
            .Where(c => pedidosDeRecaudo.Contains(c.PublicId) && c.Status == ReceiptsCatalogStatus.Active && c.Direction == MiscConceptDirection.Income)
            .ToDictionaryAsync(c => c.PublicId, c => c.Id, ct);
        foreach (var m in deRecaudo.Where(m => !conceptos.ContainsKey(m.MiscConceptPublicId!.Value)))
            return Result.Failure(ErroresDeIntegracionEntrada.ConceptoNoExiste(m.ExternalCode));

        var ahora = reloj.UtcNow;
        var quien = usuario.UserName ?? "sistema";
        var nuevos = request.Mappings.ToDictionary(
            m => (Tipo: m.Kind == InboundTransactionKind.Collection ? InboundTransactionKind.Collection : InboundTransactionKind.ServicePayment,
                Codigo: m.ExternalCode.Trim().ToUpperInvariant()),
            m => m.Kind == InboundTransactionKind.Collection
                ? (Servicio: (int?)null, Concepto: (int?)conceptos[m.MiscConceptPublicId!.Value])
                : (Servicio: (int?)servicios[m.ServicePublicId], Concepto: (int?)null));
        foreach (var viejo in cliente.ServiceMappings.Where(x => !x.IsDeleted))
        {
            if (nuevos.TryGetValue((viejo.Kind, viejo.ExternalCode), out var destino)
                && destino.Servicio == viejo.TransportServiceId && destino.Concepto == viejo.MiscConceptId)
            {
                nuevos.Remove((viejo.Kind, viejo.ExternalCode));
                continue;
            }
            viejo.IsDeleted = true;
            viejo.DeletedAt = ahora;
            viejo.DeletedBy = quien;
        }
        // Las bajas primero: el índice único (cliente, código) sólo mira las vivas, y un código que cambia de servicio es baja y alta.
        await db.SaveChangesAsync(ct);
        foreach (var ((tipo, codigo), destino) in nuevos)
            db.InboundServiceMappings.Add(new InboundServiceMapping
            {
                InboundClientId = cliente.Id, Kind = tipo, ExternalCode = codigo, TransportServiceId = destino.Servicio, MiscConceptId = destino.Concepto,
                CreatedAt = ahora, CreatedBy = quien,
            });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal static class ReglasDeClientes
{
    /// <summary>El medio de pago del cliente: activo y sin arqueo (research R2). Nulo se admite: el cliente no factura hasta tenerlo.</summary>
    public static async Task<Result<int?>> MedioAsync(IApplicationDbContext db, Guid? publicId, CancellationToken ct)
    {
        if (publicId is not Guid p) return Result.Success<int?>(null);
        var medio = await db.PaymentMeans.AsNoTracking().Where(m => m.PublicId == p && m.IsActive)
            .Select(m => new { m.Id, m.Name, m.CountMethod }).FirstOrDefaultAsync(ct);
        if (medio is null) return Result.Failure<int?>(ErroresDeIntegracionEntrada.MedioNoExiste());
        if (medio.CountMethod != CashCountMethod.None) return Result.Failure<int?>(ErroresDeIntegracionEntrada.MedioNoAdmitido(medio.Name));
        return Result.Success<int?>(medio.Id);
    }

    /// <summary>La persona responsable: un usuario activo de la cooperativa. Nula se admite: lo de facturación queda en revisión hasta tenerla.</summary>
    public static async Task<Result<int?>> ResponsableAsync(IApplicationDbContext db, Guid? publicId, CancellationToken ct)
    {
        if (publicId is not Guid p) return Result.Success<int?>(null);
        var id = await db.Users.AsNoTracking().Where(u => u.PublicId == p && u.IsActive).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
        return id is null ? Result.Failure<int?>(ErroresDeIntegracionEntrada.ResponsableNoExiste()) : Result.Success(id);
    }
}
