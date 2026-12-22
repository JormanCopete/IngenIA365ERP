using IngenIA365ERP.Domain.Entities.Assistant;

namespace IngenIA365ERP.Domain.Assistant;

/// <summary>Lo que se guarda de una respuesta terminada.</summary>
public sealed record DatosDeRespuesta(
    string? Texto, int Nivel, string? FuentesJson, string? LecturasJson, string Modelo, AssistantStopReason Motivo, bool Dudosa,
    ConsumoDelModelo Consumo, decimal CostoUsd, int DuracionMs, int? PrimerTextoMs);
