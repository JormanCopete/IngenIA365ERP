using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Assistant;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Assistant.Uso;

/// <summary>El consumo del asistente en un mes para quien administra la cooperativa (feature 041, FR-065). No trae el texto de nadie (FR-003).</summary>
public sealed record GetAssistantUsageQuery(int Year, int Month) : IRequest<Result<AssistantUsageDto>>;

public sealed record AssistantUsageDto(
    int Preguntas, int Usuarios, decimal CostoUsd, decimal? TopeUsd, bool CercaDelTope, int Utiles, int NoUtiles, int Dudosas, int SinRespuesta, int? MilisegundosAlPrimerTexto,
    IReadOnlyList<AssistantUsageDayDto> Dias, IReadOnlyList<AssistantScreenDto> Pantallas, IReadOnlyList<AssistantCommentDto> Comentarios);

public sealed record AssistantUsageDayDto(DateOnly Dia, int Preguntas, int Usuarios, decimal CostoUsd);

/// <summary>Desde dónde se pregunta y qué tan mal calificadas quedan las respuestas: dice qué guía falta.</summary>
public sealed record AssistantScreenDto(string Ruta, int Preguntas, int NoUtiles);

public sealed record AssistantCommentDto(DateTime Cuando, string? Ruta, string Comentario);

public sealed class GetAssistantUsageQueryValidator : AbstractValidator<GetAssistantUsageQuery>
{
    public GetAssistantUsageQueryValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2026, 2100);
        RuleFor(x => x.Month).InclusiveBetween(1, 12);
    }
}

public sealed class GetAssistantUsageQueryHandler(IApplicationDbContext db, LectorDeSituacionDelAsistente situacion, IDateTimeService reloj)
    : IRequestHandler<GetAssistantUsageQuery, Result<AssistantUsageDto>>
{
    public async Task<Result<AssistantUsageDto>> Handle(GetAssistantUsageQuery request, CancellationToken ct)
    {
        var primero = new DateOnly(request.Year, request.Month, 1);
        var desde = LectorDeSituacionDelAsistente.InicioDelDia(primero);
        var hasta = LectorDeSituacionDelAsistente.InicioDelDia(primero.AddMonths(1));
        var respuestas = await db.AssistantMessages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Role == AssistantRole.Assistant && m.CreatedAt >= desde && m.CreatedAt < hasta)
            .Select(m => new { m.Id, m.Conversation!.UserId, m.CreatedAt, m.CostUsd, m.ScreenRoute, m.IsDoubtful, m.StopReason, m.FirstTextMs }).ToListAsync(ct);
        var calificadas = await db.AssistantFeedback.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.Message!.CreatedAt >= desde && f.Message.CreatedAt < hasta)
            .Select(f => new { f.MessageId, f.Rating, f.Comment, f.CreatedAt, f.Message!.ScreenRoute }).ToListAsync(ct);
        var malas = calificadas.Where(f => f.Rating == AssistantRating.NotUseful).Select(f => f.MessageId).ToHashSet();

        var hoy = reloj.HoyLocal;
        var esElActual = hoy.Year == request.Year && hoy.Month == request.Month;
        var tope = esElActual && await situacion.LeerAsync(ct) is { IsSuccess: true } s ? s.Value.Uso.TopeDeLaCooperativa : (decimal?)null;
        var costo = respuestas.Sum(r => r.CostUsd);
        var primeros = respuestas.Where(r => r.FirstTextMs != null).Select(r => r.FirstTextMs!.Value).Order().ToList();

        return Result.Success(new AssistantUsageDto(
            respuestas.Count, respuestas.Select(r => r.UserId).Distinct().Count(), costo, tope,
            tope is { } t && Domain.Assistant.ReglasDeUsoDelAsistente.CercaDelTope(costo, t),
            calificadas.Count - malas.Count, malas.Count, respuestas.Count(r => r.IsDoubtful), respuestas.Count(r => r.StopReason == AssistantStopReason.Failed),
            primeros.Count == 0 ? null : primeros[primeros.Count / 2],
            respuestas.GroupBy(r => DateOnly.FromDateTime(r.CreatedAt.Add(IDateTimeService.DesfaseColombia))).OrderBy(g => g.Key)
                .Select(g => new AssistantUsageDayDto(g.Key, g.Count(), g.Select(r => r.UserId).Distinct().Count(), g.Sum(r => r.CostUsd))).ToList(),
            respuestas.Where(r => r.ScreenRoute != null).GroupBy(r => r.ScreenRoute!).OrderByDescending(g => g.Count(r => malas.Contains(r.Id))).ThenByDescending(g => g.Count())
                .Take(20).Select(g => new AssistantScreenDto(g.Key, g.Count(), g.Count(r => malas.Contains(r.Id)))).ToList(),
            calificadas.Where(f => !string.IsNullOrWhiteSpace(f.Comment)).OrderByDescending(f => f.CreatedAt).Take(50)
                .Select(f => new AssistantCommentDto(f.CreatedAt, f.ScreenRoute, f.Comment!)).ToList()));
    }
}
