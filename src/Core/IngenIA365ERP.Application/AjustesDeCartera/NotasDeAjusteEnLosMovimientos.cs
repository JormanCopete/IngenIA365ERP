using IngenIA365ERP.Application.Common.Integration.Adjustments;
using IngenIA365ERP.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// El puerto <see cref="INotasDeAjusteEnLosMovimientos"/> (feature 035, T033; FR-018): el motivo de cada nota por su número, para que los libros de créditos y
/// cuentas lo muestren en el movimiento. Sólo lee. Un motivo que después se retiró sigue nombrando las notas que lo usaron. (nuevo)
/// </summary>
public sealed class NotasDeAjusteEnLosMovimientos(IApplicationDbContext db) : INotasDeAjusteEnLosMovimientos
{
    public async Task<IReadOnlyDictionary<string, string>> MotivosAsync(IReadOnlyCollection<string> numeros, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(numeros);
        var lista = numeros.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (lista.Count == 0) return new Dictionary<string, string>(StringComparer.Ordinal);

        var notas = await db.AdjustmentNotes.AsNoTracking().Where(n => lista.Contains(n.Number) && !n.IsDeleted)
            .Select(n => new { n.Number, n.ReasonId, n.Description }).ToListAsync(ct);
        var motivoIds = notas.Where(n => n.ReasonId is not null).Select(n => n.ReasonId!.Value).Distinct().ToList();
        var motivos = motivoIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.AdjustmentReasons.AsNoTracking().IgnoreQueryFilters().Where(r => motivoIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        var porNumero = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in notas)
            porNumero[n.Number] = MovimientosDeNotasDeAjuste.Motivo(n.ReasonId is { } m ? motivos.GetValueOrDefault(m) : null, n.Description);
        return porNumero;
    }
}
