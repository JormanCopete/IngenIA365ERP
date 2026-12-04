using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Integration;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;

/// <summary>
/// 2026-12-04 (pedido del dueño): la bandeja de mensajes de la plataforma vista desde Contabilidad para Recaudo (<c>REC</c>), para ver los hechos que
/// Contabilidad rechazó y reprocesarlos (<c>/api/accounting/receipts/messages</c>, en «Lotes de Recaudo»). Hasta entonces esa pantalla sólo listaba lotes y
/// un hecho rechazado no aparecía en ninguna parte. Muestra los mensajes que Recaudo emitió, sin alcance de oficina (la ve quien consulta la matriz de
/// Recaudo). No hay envío posterior de «no aplica»: sus hechos no tienen modo de paso por tipo. (nuevo)
/// </summary>
public sealed class VistaDeBandejaDeRecaudo(IApplicationDbContext db) : IVistaDeBandejaDelModulo
{
    public string Modulo => ModulosDeOrigen.Recaudo;

    public Task<IQueryable<IntegrationMessageDelivery>> VisiblesAsync(CancellationToken ct) =>
        Task.FromResult(db.IntegrationMessageDeliveries.AsNoTracking().Where(d => d.Message!.OriginModule == ModulosDeOrigen.Recaudo));

    public Task<IReadOnlyList<string>> CodigosDeTipoAsync(IReadOnlyCollection<Guid> tipoPublicIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    public IQueryable<IntegrationMessageDelivery> DeLosTipos(IQueryable<IntegrationMessageDelivery> entregas, IReadOnlyCollection<string> codigos)
    {
        var lista = codigos.ToList();
        return entregas.Where(d => lista.Contains(d.Message!.Type));
    }

    public string? CodigoDeTipo(string? originDocumentTypeCode, string type) => type;

    public Task<IReadOnlyList<string>> TiposQueSiguenSinPasoAsync(IReadOnlyCollection<string> codigos, DateOnly hoy, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    public string RutaDelLoteResumido(Guid batchPublicId) => "/contabilidad/recaudo/lotes";
}
