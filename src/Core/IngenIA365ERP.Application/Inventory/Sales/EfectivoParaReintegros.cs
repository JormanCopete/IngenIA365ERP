using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Domain.Enums.Core;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Sales;

/// <summary>
/// 2026-12-05 (pedido del dueño): una nota con reintegro en un medio que se arquea (el efectivo) no deja la caja de quien la hace en negativo. El
/// 05/12 una nota en efectivo se confirmó en una caja sin efectivo, la caja quedó en −14.000 y sólo se supo al cerrar (la caja única rechaza un
/// medio en negativo). Compara, por sesión y medio, lo que la nota reintegra con lo esperado confirmado de la sesión; si no alcanza,
/// <see cref="ErroresDeVentas.RefundExceedsCash"/> con lo que falta y las dos salidas: el «Traslado a otra caja» del cajero que tiene el dinero o
/// el «Ingreso de base» desde la caja fuerte. Lo usan el borrador (como aviso) y la confirmación (bloquea). (nuevo)
/// </summary>
public sealed class EfectivoParaReintegros(IApplicationDbContext db, SesionesDeCaja sesiones)
{
    /// <summary>Un reintegro que sale de una sesión: la sesión, el medio, su código y el valor.</summary>
    public sealed record Reintegro(int SesionId, int MedioId, string CodigoDelMedio, decimal Valor);

    /// <summary>El primer faltante (sesión y medio) o nulo si todo cabe. Sólo mira los medios que se cuentan físicamente (el efectivo): la tarjeta se reintegra por el datáfono.</summary>
    public async Task<Error?> FaltanteAsync(IReadOnlyList<Reintegro> reintegros, CancellationToken ct)
    {
        if (reintegros.Count == 0) return null;
        var medios = reintegros.Select(r => r.MedioId).Distinct().ToList();
        var arqueables = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters()
            .Where(m => medios.Contains(m.Id) && m.CountMethod == CashCountMethod.PhysicalCount).Select(m => m.Id).ToListAsync(ct);
        foreach (var grupo in reintegros.Where(r => arqueables.Contains(r.MedioId) && r.Valor > 0m).GroupBy(r => r.SesionId))
        {
            var sesion = await db.CashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == grupo.Key, ct);
            if (sesion is null) continue;
            var esperado = await sesiones.EsperadoAsync(sesion, null, ct);
            foreach (var porMedio in grupo.GroupBy(r => r.MedioId))
            {
                var disponible = esperado.Lines.Where(l => l.Medio.PaymentMeansId == porMedio.Key).Sum(l => l.Expected);
                var valor = porMedio.Sum(r => r.Valor);
                if (valor <= disponible) continue;
                var caja = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters()
                    .Where(c => c.Id == sesion.CashRegisterId).Select(c => c.Code).FirstOrDefaultAsync(ct);
                return ErroresDeVentas.RefundExceedsCash(caja ?? string.Empty, porMedio.First().CodigoDelMedio, Math.Max(0m, disponible), valor);
            }
        }
        return null;
    }
}
