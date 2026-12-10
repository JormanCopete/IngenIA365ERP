using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Lending;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Una persona de la nota: su <c>PublicId</c>, su documento y su nombre. (nuevo)</summary>
public sealed record PersonaDeLaNota(int Id, Guid PublicId, string Document, string Name);

/// <summary>Un crédito nombrado por la nota. (nuevo)</summary>
public sealed record CreditoDeLaNota(int Id, Guid PublicId, string Number, int DebtorPersonId, LoanStatus Status, int CreditLineId);

/// <summary>Una cuenta de aportes o ahorro nombrada por la nota. (nuevo)</summary>
public sealed record CuentaDeLaNota(int Id, Guid PublicId, string Number, int HolderPersonId, MemberAccountStatus Status, LineNature Nature, int CreditLineId,
    int BranchId = 0);

/// <summary>
/// Todo lo que la revisión, la aplicación y la pantalla leen de una nota, cargado una vez y sin seguimiento: la nota, sus líneas vivas en orden, las personas,
/// los productos, los conceptos, las cuentas contables, los centros, las sucursales y la oficina (feature 035). (nuevo)
/// </summary>
public sealed class CargaDeLaNota
{
    public required AdjustmentNote Nota { get; init; }

    public required IReadOnlyList<AdjustmentNoteLine> Lineas { get; init; }

    public required IReadOnlyDictionary<int, PersonaDeLaNota> Personas { get; init; }

    public required IReadOnlyDictionary<Guid, CreditoDeLaNota> Creditos { get; init; }

    public required IReadOnlyDictionary<Guid, CuentaDeLaNota> Cuentas { get; init; }

    /// <summary>Los conceptos varios por su <c>Id</c>.</summary>
    public required IReadOnlyDictionary<int, ConceptoEnRecaudo> Conceptos { get; init; }

    public required IReadOnlyDictionary<int, ChartOfAccount> CuentasContables { get; init; }

    public required IReadOnlyDictionary<int, (Guid PublicId, string Name)> Centros { get; init; }

    public required IReadOnlyDictionary<int, (Guid PublicId, string Name)> Sucursales { get; init; }

    public required Guid OficinaPublicId { get; init; }

    public required string OficinaNombre { get; init; }

    public AdjustmentReason? Motivo { get; init; }

    public PersonaDeLaNota Persona(int id) => Personas.TryGetValue(id, out var p) ? p : new PersonaDeLaNota(id, Guid.Empty, string.Empty, $"Persona {id}");

    /// <summary>Lee la nota <paramref name="nota"/> con sus líneas vivas (con seguimiento si <paramref name="seguimiento"/>) y todo lo que nombran.</summary>
    public static async Task<CargaDeLaNota?> LeerAsync(IApplicationDbContext db, IAjustesEnRecaudo recaudo, Guid nota, bool seguimiento, CancellationToken ct)
    {
        var consulta = seguimiento ? db.AdjustmentNotes : db.AdjustmentNotes.AsNoTracking();
        var leida = await consulta.FirstOrDefaultAsync(n => n.PublicId == nota && !n.IsDeleted, ct);
        if (leida is null) return null;
        var lineas = await (seguimiento ? db.AdjustmentNoteLines : db.AdjustmentNoteLines.AsNoTracking())
            .Where(l => l.NoteId == leida.Id && !l.IsDeleted).OrderBy(l => l.Ordinal).ToListAsync(ct);
        return await ArmarAsync(db, recaudo, leida, lineas, ct);
    }

    /// <summary>Arma la carga de una nota y unas líneas ya leídas.</summary>
    public static async Task<CargaDeLaNota> ArmarAsync(IApplicationDbContext db, IAjustesEnRecaudo recaudo, AdjustmentNote nota,
        IReadOnlyList<AdjustmentNoteLine> lineas, CancellationToken ct)
    {
        var personas = lineas.Select(l => l.PersonId).Concat(lineas.Where(l => l.ThirdPartyPersonId is not null).Select(l => l.ThirdPartyPersonId!.Value))
            .Distinct().ToList();
        var filas = personas.Count == 0
            ? []
            : await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.Id))
                .Select(p => new { p.Id, p.PublicId, p.TaxId, p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName }).ToListAsync(ct);
        var porPersona = filas.ToDictionary(p => p.Id, p => new PersonaDeLaNota(p.Id, p.PublicId, p.TaxId,
            NombreDePersona(p.BusinessName, p.FirstName, p.OtherNames, p.LastName, p.SecondLastName)));

        var productos = lineas.Where(l => l.ProductPublicId is not null).Select(l => l.ProductPublicId!.Value).Distinct().ToList();
        var creditos = productos.Count == 0
            ? new Dictionary<Guid, CreditoDeLaNota>()
            : await db.Loans.AsNoTracking().Where(l => productos.Contains(l.PublicId) && !l.IsDeleted)
                .Select(l => new CreditoDeLaNota(l.Id, l.PublicId, l.Number, l.DebtorPersonId, l.Status, l.CreditLineId)).ToDictionaryAsync(l => l.PublicId, ct);
        var cuentas = productos.Count == 0
            ? new Dictionary<Guid, CuentaDeLaNota>()
            : await db.MemberAccounts.AsNoTracking().Where(a => productos.Contains(a.PublicId) && !a.IsDeleted)
                .Select(a => new CuentaDeLaNota(a.Id, a.PublicId, a.Number, a.HolderPersonId, a.Status, a.Nature, a.CreditLineId, a.BranchId))
                .ToDictionaryAsync(a => a.PublicId, ct);

        var conceptoIds = lineas.Where(l => l.MiscConceptId is not null).Select(l => l.MiscConceptId!.Value).Distinct().ToList();
        var conceptoPublicos = conceptoIds.Count == 0
            ? []
            : await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().Where(c => conceptoIds.Contains(c.Id)).Select(c => c.PublicId).ToListAsync(ct);
        var conceptos = (await recaudo.ConceptosAsync(conceptoPublicos, ct)).Values.ToDictionary(c => c.Id);

        var cuentaIds = lineas.Where(l => l.AccountId is not null).Select(l => l.AccountId!.Value).Distinct().ToList();
        var cuentasContables = cuentaIds.Count == 0
            ? new Dictionary<int, ChartOfAccount>()
            : await db.ChartOfAccounts.AsNoTracking().Where(c => cuentaIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var centroIds = lineas.Where(l => l.CostCenterId is not null).Select(l => l.CostCenterId!.Value).Distinct().ToList();
        var centros = centroIds.Count == 0
            ? new Dictionary<int, (Guid, string)>()
            : (await db.CostCenters.AsNoTracking().IgnoreQueryFilters().Where(c => centroIds.Contains(c.Id)).Select(c => new { c.Id, c.PublicId, c.Name })
                .ToListAsync(ct)).ToDictionary(c => c.Id, c => (c.PublicId, c.Name));

        var sucursalIds = lineas.Where(l => l.AccountBranchId is not null).Select(l => l.AccountBranchId!.Value).Append(nota.BranchId).Distinct().ToList();
        var sucursales = (await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => sucursalIds.Contains(b.Id)).Select(b => new { b.Id, b.PublicId, b.Name })
            .ToListAsync(ct)).ToDictionary(b => b.Id, b => (b.PublicId, b.Name));
        var oficina = sucursales.TryGetValue(nota.BranchId, out var o) ? o : (Guid.Empty, string.Empty);

        var motivo = nota.ReasonId is { } m ? await db.AdjustmentReasons.AsNoTracking().FirstOrDefaultAsync(r => r.Id == m, ct) : null;

        return new CargaDeLaNota
        {
            Nota = nota, Lineas = lineas, Personas = porPersona, Creditos = creditos, Cuentas = cuentas, Conceptos = conceptos,
            CuentasContables = cuentasContables, Centros = centros, Sucursales = sucursales, OficinaPublicId = oficina.Item1, OficinaNombre = oficina.Item2,
            Motivo = motivo,
        };
    }

    /// <summary>El nombre de una persona: la razón social o los nombres y apellidos.</summary>
    public static string NombreDePersona(string? razonSocial, string? nombre, string? otros, string? apellido, string? segundo) =>
        !string.IsNullOrWhiteSpace(razonSocial)
            ? razonSocial.Trim()
            : string.Join(' ', new[] { nombre, otros, apellido, segundo }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));

    /// <summary>Las líneas de la persona <paramref name="persona"/>, en orden.</summary>
    public IEnumerable<AdjustmentNoteLine> DeLaPersona(int persona) => Lineas.Where(l => l.PersonId == persona);

    /// <summary>¿Alguna línea es de esta clase?</summary>
    public bool Tiene(AdjustmentLineKind clase) => Lineas.Any(l => l.Kind == clase);
}
