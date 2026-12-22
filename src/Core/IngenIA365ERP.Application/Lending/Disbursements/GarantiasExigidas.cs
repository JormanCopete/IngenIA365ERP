using System.Globalization;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Adapters;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Origination;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Origination;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Configuration;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Disbursements;

/// <summary>
/// Lo que la regla de garantías de la línea exige para desembolsar y lo que falta, en un solo sitio (2026-12-02, pedido del dueño: «que la pantalla
/// muestre qué falta exactamente»). Lo usan el desembolso (<see cref="RequisitosDelDesembolso"/>, que bloquea) y la solicitud
/// (<see cref="GetDisbursementRequirementsQuery"/>, que sólo informa desde el borrador), así los dos dicen lo mismo. La regla es la primera por
/// <c>Order</c> que casa por monto y plazo (FR-026); los textos van en palabras de quien opera.
/// </summary>
public static class GarantiasExigidas
{
    /// <summary>La regla que casa por monto y plazo, o nula si la línea no exige garantías para ese crédito.</summary>
    public static CreditLineCollateralRule? ReglaQueCasa(IEnumerable<CreditLineCollateralRule> reglas, decimal monto, int plazo) =>
        reglas.OrderBy(g => g.Order).FirstOrDefault(g =>
            (g.MinAmount is not { } mn || monto >= mn) && (g.MaxAmount is not { } mx || monto <= mx)
            && (g.MinTermMonths is not { } pmn || plazo >= pmn) && (g.MaxTermMonths is not { } pmx || plazo <= pmx));

    /// <summary>
    /// Evalúa la regla contra lo registrado en la solicitud a la fecha: codeudores, cobertura con las garantías reales perfeccionadas y el pagaré.
    /// <see cref="GarantiasEvaluadas.Pendientes"/> es lo que falta perfeccionar (bloquea con <c>Lending.Disbursement.GuaranteesPending</c>);
    /// <see cref="GarantiasEvaluadas.Faltas"/>, los codeudores o la cobertura que no alcanzan; <see cref="GarantiasEvaluadas.Simulado"/>, el pagaré
    /// del depósito simulado sin efecto legal.
    /// </summary>
    public static async Task<GarantiasEvaluadas> EvaluarAsync(IApplicationDbContext db, GuardiaDeCanalesExternos guardia, CreditApplication s,
        CreditLineCollateralRule? regla, decimal monto, int codeudores, DateOnly fecha, CancellationToken ct)
    {
        var pendientes = new List<GarantiaPendienteDto>();
        var faltas = new List<Error>();
        if (regla is null) return new GarantiasEvaluadas(null, [], pendientes, faltas, null);

        var exige = Exige(regla);
        if (codeudores < regla.RequiredCoDebtors)
            faltas.Add(new ErrorConDatos(ErroresDeOriginacion.CodigoCodeudoresInsuficientes,
                $"La línea exige {regla.RequiredCoDebtors} codeudores para este monto y plazo; la solicitud tiene {codeudores}.",
                new { required = regla.RequiredCoDebtors, present = codeudores, ruleOrder = regla.Order }));

        var admitidas = ListaDeEnums.Leer<CollateralKind>(regla.AdmittedKinds);
        var reales = Reales(admitidas);
        if (regla.MinimumCoverage is { } exigida && reales.Count > 0)
        {
            var garantias = await db.Collaterals.AsNoTracking().Where(c => c.ApplicationId == s.Id && !c.IsDeleted).ToListAsync(ct);
            var perfeccionadas = garantias.Where(c => reales.Contains(c.Kind) && c.PerfeccionadaA(fecha)).ToList();
            var cobertura = monto == 0m ? 0m : perfeccionadas.Sum(c => c.AdmissibleValue) / monto;
            if (perfeccionadas.Count == 0)
            {
                var sinPerfeccionar = garantias.Where(c => reales.Contains(c.Kind)).ToList();
                pendientes.AddRange(sinPerfeccionar.Count > 0
                    ? sinPerfeccionar.Select(c => new GarantiaPendienteDto(c.Kind.ToString(), PorQueNoCuenta(c, fecha)))
                    : [new GarantiaPendienteDto(string.Join("|", reales),
                        $"falta registrar la garantía que exige la línea ({string.Join(" o ", reales.Select(Clase))}): regístrela en la solicitud")]);
            }
            else if (cobertura < exigida)
                faltas.Add(ErroresDeDesembolso.CoberturaInsuficiente(exigida, decimal.Round(cobertura, 6), regla.Order));
        }

        Error? simulado = null;
        if (regla.RequiredPromissoryNoteKind is not null || admitidas.Contains(CollateralKind.PromissoryNote))
        {
            var pagares = await db.PromissoryNotes.AsNoTracking()
                .Where(p => p.ApplicationId == s.Id && !p.IsDeleted && p.Status != PromissoryNoteStatus.Voided)
                .ToListAsync(ct);
            var deLaClase = pagares.Where(p => regla.RequiredPromissoryNoteKind is not { } k || p.Kind == k).ToList();
            var perfeccionado = deLaClase.FirstOrDefault(p => p.Perfeccionado);
            if (perfeccionado is null)
                pendientes.Add(new GarantiaPendienteDto(nameof(CollateralKind.PromissoryNote), deLaClase.Count == 0
                    ? pagares.Count > 0 && regla.RequiredPromissoryNoteKind is { } clase
                        ? $"falta el pagaré {FormaDelPagare(clase)}: el que tiene la solicitud es {FormaDelPagare(pagares[0].Kind)}"
                          + (clase == PromissoryNoteKind.SystemGenerated ? "; anúlelo y genere el pagaré con los documentos para firma de la solicitud" : string.Empty)
                        : "falta el pagaré: genérelo con los documentos para firma de la solicitud o regístrelo, y márquelo firmado cuando el deudor lo firme"
                    : PorQueNoCuenta(deLaClase[0])));
            else if (perfeccionado.Kind == PromissoryNoteKind.Dematerialized
                     && guardia.Evaluar(EfectoLegalDeCanal.PromissoryNotePerfection, perfeccionado.CustodianChannelCode, perfeccionado.IsSimulated).ComoError() is { } sinEfecto)
                simulado = sinEfecto;
        }

        return new GarantiasEvaluadas(regla, exige, pendientes, faltas, simulado);
    }

    /// <summary>Lo que exige la regla, una frase por requisito («pagaré físico firmado o en custodia», «2 codeudores»…).</summary>
    public static IReadOnlyList<string> Exige(CreditLineCollateralRule regla)
    {
        var lista = new List<string>();
        var admitidas = ListaDeEnums.Leer<CollateralKind>(regla.AdmittedKinds);
        if (regla.RequiredPromissoryNoteKind is { } forma)
            lista.Add(forma switch
            {
                PromissoryNoteKind.Physical => "pagaré físico firmado o en custodia",
                PromissoryNoteKind.SystemGenerated => "pagaré generado por el sistema y marcado firmado",
                _ => "pagaré desmaterializado en custodia del depósito de valores",
            });
        else if (admitidas.Contains(CollateralKind.PromissoryNote))
            lista.Add("pagaré firmado (generado por el sistema o físico, firmado o en custodia; o desmaterializado en custodia del depósito)");
        if (regla.RequiredCoDebtors > 0)
            lista.Add(regla.RequiredCoDebtors == 1 ? "1 codeudor" : $"{regla.RequiredCoDebtors} codeudores");
        var reales = Reales(admitidas);
        if (regla.MinimumCoverage is { } cobertura && reales.Count > 0)
            lista.Add($"garantía perfeccionada ({string.Join(" o ", reales.Select(Clase))}) que cubra el {cobertura.ToString("P0", Cultura)} del monto");
        return lista;
    }

    private static readonly CultureInfo Cultura = FormatoDelProducto.Cultura;

    private static HashSet<CollateralKind> Reales(IEnumerable<CollateralKind> admitidas) =>
        admitidas.Where(k => k is CollateralKind.Pledge or CollateralKind.Mortgage or CollateralKind.GuaranteeFund or CollateralKind.Contributions).ToHashSet();

    private static string PorQueNoCuenta(Collateral c, DateOnly fecha) =>
        c.Status is CollateralStatus.Constituted or CollateralStatus.Valid && c.ValidUntil is { } hasta && hasta < fecha
            ? $"la garantía {c.Description} venció el {hasta:dd/MM/yyyy}: renuévela o registre otra"
            : $"la garantía {c.Description} está {EstadoDeGarantia(c.Status)}: registre otra";

    private static string PorQueNoCuenta(PromissoryNote p)
    {
        var numero = p.Number is { Length: > 0 } n ? $" No. {n}" : string.Empty;
        return p.SeFirmaEnPapel
            ? p.Status switch
            {
                PromissoryNoteStatus.Created or PromissoryNoteStatus.PendingSignature when p.Kind == PromissoryNoteKind.SystemGenerated =>
                    $"el pagaré{numero} está generado y sin firmar: cuando el deudor lo firme, márquelo firmado en la solicitud",
                PromissoryNoteStatus.Created or PromissoryNoteStatus.PendingSignature =>
                    $"el pagaré{numero} está creado y sin firmar: cuando el deudor lo firme, márquelo firmado o registre su custodia en la solicitud",
                _ => $"el pagaré{numero} está {EstadoDelPagare(p.Status)}",
            }
            : $"el pagaré desmaterializado{numero} está {EstadoDelPagare(p.Status)}: falta que quede en custodia del depósito (use «Actualizar estado» en la solicitud)";
    }

    private static string Clase(CollateralKind k) => k switch
    {
        CollateralKind.Pledge => "prenda",
        CollateralKind.Mortgage => "hipoteca",
        CollateralKind.GuaranteeFund => "fondo de garantías",
        CollateralKind.Contributions => "aportes",
        CollateralKind.CoDebtor => "codeudor",
        _ => "pagaré",
    };

    private static string FormaDelPagare(PromissoryNoteKind k) => k switch
    {
        PromissoryNoteKind.Physical => "físico",
        PromissoryNoteKind.SystemGenerated => "generado por el sistema",
        _ => "desmaterializado",
    };

    private static string EstadoDeGarantia(CollateralStatus e) => e switch
    {
        CollateralStatus.Constituted => "constituida",
        CollateralStatus.Valid => "perfeccionada",
        CollateralStatus.Released => "liberada",
        CollateralStatus.Extinguished => "extinguida",
        CollateralStatus.Executed => "ejecutada",
        _ => e.ToString(),
    };

    private static string EstadoDelPagare(PromissoryNoteStatus e) => e switch
    {
        PromissoryNoteStatus.Created => "creado",
        PromissoryNoteStatus.PendingSignature => "pendiente de firma",
        PromissoryNoteStatus.Signed => "firmado",
        PromissoryNoteStatus.InCustody => "en custodia",
        PromissoryNoteStatus.Endorsed => "endosado",
        PromissoryNoteStatus.Voided => "anulado",
        _ => e.ToString(),
    };
}

/// <summary>El resultado de <see cref="GarantiasExigidas.EvaluarAsync"/>: la regla, lo que exige y lo que falta.</summary>
public sealed record GarantiasEvaluadas(
    CreditLineCollateralRule? Regla,
    IReadOnlyList<string> Exige,
    IReadOnlyList<GarantiaPendienteDto> Pendientes,
    IReadOnlyList<Error> Faltas,
    Error? Simulado);
