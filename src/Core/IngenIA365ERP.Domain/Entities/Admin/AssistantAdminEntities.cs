using IngenIA365ERP.Domain.Assistant;
using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Admin;

// Feature 041 (plan §4): lo que el proveedor decide y mide del asistente, en la base administrativa.

/// <summary>El precio de un modelo desde una fecha (<c>ADM_AssistantModelRates</c>), en dólares por millón de tokens (FR-062).</summary>
public class AssistantModelRate : AuditableEntity
{
    public string Model { get; set; } = string.Empty;
    public DateOnly ValidFrom { get; set; }
    public decimal InputPerMillion { get; set; }
    public decimal CacheWritePerMillion { get; set; }
    public decimal CacheReadPerMillion { get; set; }
    public decimal OutputPerMillion { get; set; }

    /// <summary>Desde cuántos tokens de entrada una petición se cobra como larga; nulo, no hay tramo.</summary>
    public int? LongRequestFromTokens { get; set; }

    public decimal LongRequestFactor { get; set; } = 1m;

    public TarifaDelModelo Tarifa() =>
        new(InputPerMillion, CacheWritePerMillion, CacheReadPerMillion, OutputPerMillion, LongRequestFromTokens, LongRequestFactor);
}

/// <summary>Lo que el proveedor fija para una cooperativa (<c>ADM_AssistantTenantSettings</c>). Sin fila valen los de fábrica.</summary>
public class AssistantTenantSetting : AuditableEntity
{
    public const string ModeloDeFabrica = "claude-haiku-5-5";

    /// <summary>El <c>PublicId</c> de la cooperativa.</summary>
    public Guid TenantId { get; set; }

    public string Model { get; set; } = ModeloDeFabrica;
    public int MaxLevel { get; set; } = ParametrosDelAsistente.NivelMasAltoDisponible;

    /// <summary>El tope duro del mes: al llegar, el asistente se detiene. Nulo, sólo rige el de la cooperativa.</summary>
    public decimal? HardMonthlyLimitUsd { get; set; }
}

/// <summary>
/// La constancia de que la cooperativa aceptó que un tercero fuera del país procese las preguntas (<c>ADM_AssistantAcceptances</c>, FR-070).
/// Sin una de la versión vigente del texto, el módulo no se habilita. Sólo se anexa.
/// </summary>
public class AssistantAcceptance : AuditableEntity
{
    public Guid TenantId { get; set; }
    public string TextVersion { get; set; } = string.Empty;
    public string AcceptedBy { get; set; } = string.Empty;
    public string AcceptedByRole { get; set; } = string.Empty;
    public DateOnly AcceptedOn { get; set; }
    public string RegisteredBy { get; set; } = string.Empty;
}

/// <summary>El uso de un día por cooperativa, modelo y nivel (<c>ADM_AssistantUsage</c>): sólo cifras. Se recalcula entero, no se incrementa.</summary>
public class AssistantUsage : AuditableEntity
{
    public Guid TenantId { get; set; }
    public DateOnly Day { get; set; }
    public string Model { get; set; } = string.Empty;
    public int Level { get; set; }
    public int Questions { get; set; }
    public int Users { get; set; }
    public long InputTokens { get; set; }
    public long CacheWriteTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long OutputTokens { get; set; }
    public decimal CostUsd { get; set; }
}
