using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Common;

/// <summary>El tercero fijo de un concepto vario, por su <c>PublicId</c> y su nombre. (nuevo)</summary>
public sealed record TerceroDeConcepto(Guid PublicId, string Nombre);

/// <summary>
/// El tercero de un concepto vario (2026-11-16, decisión del dueño: «se debe poder parametrizar cómo funciona cada concepto: si tiene cuenta contable y tercero por
/// defecto, o si el tercero es el mismo cliente que paga»). <see cref="MiscConceptThirdPartyMode.Payer"/>: quien paga, como siempre;
/// <see cref="MiscConceptThirdPartyMode.FixedThirdParty"/>: el tercero fijo del concepto (la aseguradora del SOAT), que se fuerza en el ítem aunque venga otro;
/// <see cref="MiscConceptThirdPartyMode.ChosenByCashier"/>: el que elige el cajero, obligatorio. El tercero contable del concepto es el beneficiario del ítem
/// (<c>EmisionDeRecaudo.ReciboEmitidoAsync</c>), así que estos dos modos no hacen del tercero el titular de lo que se paga. (nuevo)
/// </summary>
public static class TercerosDeConceptos
{
    /// <summary>¿El beneficiario del ítem es el tercero contable del concepto y no el titular de lo que se paga?</summary>
    public static bool EsTerceroContable(MiscConceptThirdPartyMode modo) =>
        modo is MiscConceptThirdPartyMode.FixedThirdParty or MiscConceptThirdPartyMode.ChosenByCashier;

    /// <summary>2026-12-01: el tercero elegido no está en la lista de terceros permitidos del concepto. (nuevo)</summary>
    public const string CodigoTerceroNoPermitido = "Receipts.Receipt.ThirdPartyNotAllowed";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): los terceros permitidos de cada concepto (por el <c>Id</c> del concepto), el propuesto primero y luego por nombre. Sin filas,
    /// el concepto no aparece. (nuevo)
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, IReadOnlyList<Setup.TerceroPermitidoDto>>> PermitidosAsync(IApplicationDbContext db,
        IReadOnlyCollection<int> conceptos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        if (conceptos.Count == 0) return new Dictionary<int, IReadOnlyList<Setup.TerceroPermitidoDto>>();
        var filas = await (from t in db.MiscConceptThirdParties.AsNoTracking()
                           join p in db.People.AsNoTracking() on t.PersonId equals p.Id
                           where conceptos.Contains(t.MiscConceptId)
                           select new { t.MiscConceptId, t.IsDefault, Persona = p }).ToListAsync(ct);
        return filas.GroupBy(f => f.MiscConceptId).ToDictionary(g => g.Key, g => (IReadOnlyList<Setup.TerceroPermitidoDto>)g
            .Select(f => new Setup.TerceroPermitidoDto(f.Persona.PublicId, CashDesk.OperacionesDeCaja.Nombre(f.Persona), f.Persona.TaxId, f.IsDefault))
            .OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>El tercero fijo de cada concepto que lo tiene, por el <c>Id</c> del concepto.</summary>
    public static async Task<IReadOnlyDictionary<int, TerceroDeConcepto>> FijosAsync(IApplicationDbContext db, IReadOnlyCollection<MiscConcept> conceptos,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        var ids = conceptos.Where(c => c.DefaultThirdPartyPersonId is not null).Select(c => c.DefaultThirdPartyPersonId!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, TerceroDeConcepto>();
        var personas = await db.People.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return conceptos.Where(c => c.DefaultThirdPartyPersonId is { } p && personas.ContainsKey(p))
            .ToDictionary(c => c.Id, c => new TerceroDeConcepto(personas[c.DefaultThirdPartyPersonId!.Value].PublicId,
                CashDesk.OperacionesDeCaja.Nombre(personas[c.DefaultThirdPartyPersonId!.Value])));
    }

    /// <summary>
    /// El beneficiario de un ítem del concepto según su modo: <paramref name="propuesto"/> (el del ítem o el titular de la operación) con quien paga; el tercero fijo
    /// con el fijo; el que trae el ítem con el que elige el cajero (<c>Receipts.Receipt.ThirdPartyRequired</c> si no trae ninguno o no existe).
    /// </summary>
    public static async Task<Result<Guid>> BeneficiarioAsync(IApplicationDbContext db, MiscConcept concepto, Guid? delItem, Guid propuesto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(concepto);
        switch (concepto.ThirdPartyMode)
        {
            case MiscConceptThirdPartyMode.FixedThirdParty:
            {
                var fijo = concepto.DefaultThirdPartyPersonId is { } id
                    ? await db.People.AsNoTracking().Where(p => p.Id == id).Select(p => (Guid?)p.PublicId).FirstOrDefaultAsync(ct)
                    : null;
                return fijo is { } publico
                    ? Result.Success(publico)
                    : Result.Failure<Guid>(new ErrorConDatos(ErroresDeRecaudo.CodigoTerceroRequerido,
                        $"El concepto {concepto.Code} va a nombre de un tercero fijo que no está configurado: complételo en los conceptos varios.", new { concept = concepto.Code }));
            }
            case MiscConceptThirdPartyMode.ChosenByCashier:
            {
                if (delItem is not { } elegido)
                    return Result.Failure<Guid>(new ErrorConDatos(ErroresDeRecaudo.CodigoTerceroRequerido,
                        $"El concepto {concepto.Code} va a nombre de un tercero: elíjalo antes de cobrar.", new { concept = concepto.Code }));
                var persona = await db.People.AsNoTracking().Where(p => p.PublicId == elegido).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
                if (persona is null) return Result.Failure<Guid>(ErroresDeRecaudo.PersonaNoEncontrada());
                // 2026-12-01 (pedido del dueño): con lista de terceros permitidos, sólo uno de ellos (el SOAT, sólo las aseguradoras).
                var lista = await db.MiscConceptThirdParties.AsNoTracking().Where(t => t.MiscConceptId == concepto.Id).Select(t => t.PersonId).ToListAsync(ct);
                return lista.Count == 0 || lista.Contains(persona.Value)
                    ? Result.Success(elegido)
                    : Result.Failure<Guid>(new ErrorConDatos(CodigoTerceroNoPermitido,
                        $"El concepto {concepto.Code} sólo va a nombre de uno de sus terceros permitidos: elija uno de la lista.", new { concept = concepto.Code }));
            }
            default:
                return Result.Success(propuesto);
        }
    }
}
