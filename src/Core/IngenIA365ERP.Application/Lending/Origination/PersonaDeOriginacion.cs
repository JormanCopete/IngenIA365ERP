using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Origination;

/// <summary>
/// Lo que la originación lee de una persona del maestro (feature 013, US2; FR-035, FR-036; data-model §2.1): si es asociado activo a una fecha
/// —la afiliación de <c>COR_Associates</c> sin retiro, o reingresada—, su antigüedad como asociado y su edad en meses y años, y si es empleado
/// (<c>COR_People.IsEmployee</c>, la libranza propia). Sólo lee. La regla de «retirado» es la de la ficha
/// (<see cref="Associate.RetiradoEn(string?, DateOnly?, DateOnly?, DateOnly)"/>, desde el 2026-12-09), la misma que usan Comercial, Transporte y los
/// cargos masivos. (nuevo)
/// </summary>
public static class PersonaDeOriginacion
{
    /// <summary>La afiliación de la persona a la fecha.</summary>
    public sealed record Afiliacion(bool Activo, DateOnly? Desde);

    /// <summary>
    /// La afiliación a <paramref name="fecha"/>. La antigüedad de un reingresado sale de <c>Originacion.AntiguedadAlReingresar</c> (decisión del dueño del
    /// 2026-12-09), que sólo se lee si hay un reingreso vigente; sin <paramref name="parametros"/> se lee con un lector propio.
    /// </summary>
    public static async Task<Afiliacion> AfiliacionAsync(IApplicationDbContext db, Person persona, DateOnly fecha, CancellationToken ct,
        ILectorDeParametros? parametros = null)
    {
        ArgumentNullException.ThrowIfNull(persona);
        if (!persona.IsAssociate) return new Afiliacion(false, null);
        var a = await db.Associates.AsNoTracking().Where(x => x.PersonId == persona.Id && !x.IsDeleted)
            .Select(x => new { x.Status, x.JoinDate, x.WithdrawalDate, x.RejoinDate })
            .FirstOrDefaultAsync(ct);
        if (a is null) return new Afiliacion(false, null);
        var activo = !Associate.RetiradoEn(a.Status, a.WithdrawalDate, a.RejoinDate, fecha);
        var sumaPeriodos = Associate.ReingresadoEn(a.WithdrawalDate, a.RejoinDate, fecha) && a.JoinDate is not null && a.WithdrawalDate is not null
            && await SumaPeriodosAsync(db, fecha, parametros, ct);
        return new Afiliacion(activo, AntiguedadDesde(a.JoinDate, a.WithdrawalDate, a.RejoinDate, fecha, sumaPeriodos));
    }

    /// <summary>
    /// Desde cuándo cuenta la antigüedad como asociado a <paramref name="fecha"/>. Sin reingreso vigente, el ingreso. Con reingreso: el reingreso
    /// («Reinicia», lo de siempre) o, con <paramref name="sumaPeriodos"/>, el ingreso corrido los días que estuvo retirado, que es lo afiliado
    /// hasta el retiro más lo afiliado desde el reingreso.
    /// </summary>
    public static DateOnly? AntiguedadDesde(DateOnly? ingreso, DateOnly? retiro, DateOnly? reingreso, DateOnly fecha, bool sumaPeriodos)
    {
        if (!Associate.ReingresadoEn(retiro, reingreso, fecha)) return ingreso;
        var r = reingreso!.Value;
        if (!sumaPeriodos || ingreso is not { } i || retiro is not { } w || i > w) return r;
        return i.AddDays(r.DayNumber - w.DayNumber);
    }

    private static async Task<bool> SumaPeriodosAsync(IApplicationDbContext db, DateOnly fecha, ILectorDeParametros? parametros, CancellationToken ct)
    {
        var leido = await (parametros ?? new LectorDeParametros(db))
            .LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.OriginacionAntiguedadAlReingresar, fecha, ct: ct);
        return leido.IsSuccess && string.Equals(leido.Value.Texto, ParametrosDeCartera.AntiguedadSumaPeriodos, StringComparison.Ordinal);
    }

    /// <summary>Meses cumplidos de <paramref name="desde"/> a <paramref name="hasta"/> (cero si no hay fecha o es futura).</summary>
    public static int MesesCumplidos(DateOnly? desde, DateOnly hasta)
    {
        if (desde is not { } d || d > hasta) return 0;
        var meses = (hasta.Year - d.Year) * 12 + hasta.Month - d.Month;
        if (hasta.Day < d.Day) meses--;
        return Math.Max(0, meses);
    }

    /// <summary>Años cumplidos a la fecha (nulo sin fecha de nacimiento).</summary>
    public static int? Edad(Person persona, DateOnly fecha) =>
        persona.DateOfBirth is { } n ? MesesCumplidos(n, fecha) / 12 : null;

    /// <summary>Lo que la persona pone en la banda de tasas: asociado o cliente, empleado y antigüedad como asociado.</summary>
    public static async Task<PerfilParaLaBanda> PerfilAsync(IApplicationDbContext db, Person persona, DateOnly fecha, CancellationToken ct,
        ILectorDeParametros? parametros = null)
    {
        var afiliacion = await AfiliacionAsync(db, persona, fecha, ct, parametros);
        return new PerfilParaLaBanda(afiliacion.Activo ? DebtorKind.Associate : DebtorKind.Customer, persona.IsEmployee,
            afiliacion.Activo ? MesesCumplidos(afiliacion.Desde, fecha) : null);
    }
}
