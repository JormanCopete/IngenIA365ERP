using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Transport;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Transport.Vehicles;

/// <summary>
/// La clase de vinculación del propietario, deducida y nunca guardada (feature 020, R4; FR-016): «asociado» si la persona es asociada
/// vigente a la fecha, «externo» si no. Es la regla de la ficha de asociado (<see cref="Associate.RetiradoEn(string?, DateOnly?, DateOnly?, DateOnly)"/>,
/// desde el 2026-12-09; antes cada módulo la copiaba), la misma de Cartera y Comercial. El cambio de propietario sella la clase de cada lado en su
/// evento.
/// </summary>
public static class AfiliacionVigente
{
    public static async Task<AffiliationClass> DeAsync(IApplicationDbContext db, Person persona, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(persona);
        if (!persona.IsAssociate || persona.Id == 0) return AffiliationClass.External;
        var porPersona = await DeVariasAsync(db, [persona.Id], fecha, ct);
        return porPersona.GetValueOrDefault(persona.Id, AffiliationClass.External);
    }

    /// <summary>La clase de varias personas a la vez (listados): una sola consulta.</summary>
    public static async Task<Dictionary<int, AffiliationClass>> DeVariasAsync(
        IApplicationDbContext db, IReadOnlyCollection<int> personas, DateOnly fecha, CancellationToken ct)
    {
        var resultado = personas.Distinct().ToDictionary(p => p, _ => AffiliationClass.External);
        if (resultado.Count == 0) return resultado;
        var ids = resultado.Keys.ToList();
        var asociados = await db.Associates.AsNoTracking()
            .Where(a => ids.Contains(a.PersonId) && !a.IsDeleted && a.Person!.IsAssociate)
            .Select(a => new { a.PersonId, a.Status, a.WithdrawalDate, a.RejoinDate })
            .ToListAsync(ct);
        foreach (var a in asociados)
        {
            if (!Associate.RetiradoEn(a.Status, a.WithdrawalDate, a.RejoinDate, fecha)) resultado[a.PersonId] = AffiliationClass.Associate;
        }
        return resultado;
    }

    /// <summary>
    /// La misma regla que <see cref="DeVariasAsync"/>, como consulta que el motor traduce (2026-11-25, filtro por vinculación del listado de
    /// vehículos): las fichas de asociado vivas de personas marcadas asociadas que no estén retiradas a la fecha
    /// (<see cref="Associate.NoRetiradoEn"/>, la expresión de la regla de la ficha).
    /// </summary>
    public static IQueryable<Associate> VigentesEn(IQueryable<Associate> asociados, DateOnly fecha) =>
        asociados.Where(a => !a.IsDeleted && a.Person!.IsAssociate).Where(Associate.NoRetiradoEn(fecha));

    public static string Texto(AffiliationClass clase) => clase == AffiliationClass.Associate ? "Asociado" : "Externo";
}
