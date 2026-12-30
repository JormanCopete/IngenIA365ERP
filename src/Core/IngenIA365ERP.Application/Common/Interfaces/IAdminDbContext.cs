using IngenIA365ERP.Domain.Entities.Admin;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Common.Interfaces;

/// <summary>
/// DbContext de la BD multi-tenant administrativa (<c>IngenIA365ERP_Admin</c>).
/// Contiene:
/// <list type="bullet">
///   <item><b>Catálogo SaaS</b> (Fase 0): tenants, branches, subscriptions, settings.</item>
///   <item><b>Identidad central</b> (feature 002): memberships, invitations, mfa
///         policies, login attempts (append-only).</item>
/// </list>
///
/// Las tablas operacionales por tenant (<c>SEC_*</c>, <c>COR_*</c>, etc.) viven
/// en <see cref="IApplicationDbContext"/> — esta interfaz NEVER se usa para
/// queries de datos operacionales.
///
/// <para>
/// El CRUD de la identidad central (usuarios, password, MFA) NO se opera vía
/// esta interfaz; se usa <c>ICentralIdentityProvider</c> de
/// <c>Common.Abstractions</c> (Chunk C), que envuelve internamente el
/// <c>UserManager&lt;CentralUserIdentity&gt;</c> de ASP.NET Identity.
/// Las DbSets de aquí son sólo para queries de lectura/escritura de las
/// entidades de Domain (memberships, invitations, etc.).
/// </para>
/// </summary>
public interface IAdminDbContext
{
    // --- Catálogo SaaS ---
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantBranch> TenantBranches { get; }

    // --- Identidad central ---
    DbSet<TenantMembership> TenantMemberships { get; }
    DbSet<Invitation> Invitations { get; }
    DbSet<TenantMfaPolicy> TenantMfaPolicies { get; }

    // Feature 017: identidad con documento.
    DbSet<TenantIdentityPolicy> TenantIdentityPolicies { get; }
    DbSet<DocumentHistoryEntry> DocumentHistory { get; }
    DbSet<IdentityCase> IdentityCases { get; }
    DbSet<EmailChangeRequest> EmailChangeRequests { get; }
    DbSet<PlatformMfaPolicy> PlatformMfaPolicies { get; }
    DbSet<MfaRecoveryRequest> MfaRecoveryRequests { get; }
    /// <summary>Feature 027: pases de ingreso sin segundo factor.</summary>
    DbSet<LoginPass> LoginPasses { get; }
    DbSet<CentralUserLoginAttempt> CentralUserLoginAttempts { get; }

    // --- Phase 4b (Profile & Recovery) ---
    DbSet<PasswordResetToken> PasswordResetTokens { get; }

    // --- Preferencias de interfaz por usuario ---
    DbSet<UserSetting> UserSettings { get; }

    // --- Contenido promocional de la pantalla de inicio de sesion ---
    DbSet<PromoContenido> PromoContenidos { get; }

    // --- Valores nacionales (feature 013, T37, T38): registro central, sólo inserción ---
    DbSet<PlatformNationalValue> PlatformNationalValues { get; }
    DbSet<PlatformRegulatoryDocument> PlatformRegulatoryDocuments { get; }
    DbSet<PlatformNationalValueCounter> PlatformNationalValueCounters { get; }

    // --- Módulos por cooperativa (feature 020, R1) ---
    DbSet<TenantModule> TenantModules { get; }

    // --- Conectores de la plataforma (feature 020, R15) ---
    DbSet<PlatformConnector> PlatformConnectors { get; }
    DbSet<PlatformConnectorVersion> PlatformConnectorVersions { get; }
    DbSet<TenantConnector> TenantConnectors { get; }

    // --- Clientes de integración de entrada (feature 033) ---
    DbSet<IntegrationClient> IntegrationClients { get; }
    DbSet<IntegrationClientSecret> IntegrationClientSecrets { get; }

    // --- Opciones de Cuenta365 (feature 039): disponibilidad por empresa y zonas pública y personal ---
    DbSet<ChannelOptionAvailability> ChannelOptionAvailability { get; }
    DbSet<ChannelPlatformOption> ChannelPlatformOptions { get; }
    DbSet<ChannelPlatformLegalText> ChannelPlatformLegalTexts { get; }

    // --- Asistente integrado (feature 041) ---
    DbSet<AssistantModelRate> AssistantModelRates { get; }
    DbSet<AssistantTenantSetting> AssistantTenantSettings { get; }
    DbSet<AssistantAcceptance> AssistantAcceptances { get; }
    DbSet<AssistantUsage> AssistantUsage { get; }

    /// <summary>Suelta lo seguido (feature 013): el registro que pierde la carrera por el contador lo reintenta desde cero.</summary>
    void DescartarCambios();

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
