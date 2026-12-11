using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Adjustments;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>
/// Lo común de los comandos y consultas de las notas de ajuste (feature 035): leer una nota, armar su DTO con lo que la persona puede hacer, y convertir las filas
/// de la grilla o del plano en líneas (personas, productos, conceptos y cuentas por su <c>PublicId</c>, número o código), con un error por fila y columna. (nuevo)
/// </summary>
public sealed class NotasDeAjuste(IApplicationDbContext db, IAjustesEnRecaudo recaudo, IPermissionChecker permisos)
{
    public const string PermisoLeer = "Lending.Adjustments.Read";
    public const string PermisoRegistrar = "Lending.Adjustments.Register";
    public const string PermisoAprobar = "Lending.Adjustments.Approve";
    public const string PermisoImportar = "Lending.Adjustments.Import";
    public const string PermisoAnular = "Lending.Adjustments.Void";

    /// <summary>La nota con seguimiento, sin sus líneas.</summary>
    public Task<AdjustmentNote?> NotaAsync(Guid nota, CancellationToken ct) =>
        db.AdjustmentNotes.FirstOrDefaultAsync(n => n.PublicId == nota && !n.IsDeleted, ct);

    /// <summary>El DTO de la nota <paramref name="nota"/> como está guardada, o el error si no existe.</summary>
    public async Task<Result<AdjustmentNoteDto>> DtoAsync(Guid nota, CancellationToken ct)
    {
        var carga = await CargaDeLaNota.LeerAsync(db, recaudo, nota, seguimiento: false, ct);
        return carga is null ? Result.Failure<AdjustmentNoteDto>(ErroresDeAjustes.Inexistente()) : Result.Success(await DtoAsync(carga, ct));
    }

    public async Task<AdjustmentNoteDto> DtoAsync(CargaDeLaNota carga, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var n = carga.Nota;
        var preparo = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => u.Id == n.PreparedByUserId).Select(u => u.Username).FirstOrDefaultAsync(ct)
                      ?? string.Empty;
        var lineas = carga.Lineas.Select(l => Linea(carga, l)).ToList();
        return new AdjustmentNoteDto(n.PublicId, n.Number, n.Status.ToString(), n.ValueDate, carga.OficinaPublicId, carga.OficinaNombre, carga.Motivo?.PublicId,
            carga.Motivo?.Code, carga.Motivo?.Name, n.Description, n.SupportAttachmentPublicId, n.TotalAmount, n.LineCount, n.ContentSha256, n.ReviewedAt,
            n.ApprovalRequestPublicId, n.RejectionReason, preparo, n.CreatedAt, n.ApprovedByName, n.ApprovalMethod, n.AppliedAt, n.AccountingDocumentPublicId,
            n.VoucherNumber, n.VoidReason, n.VoidDate, n.VoidedAt, n.VoidAccountingDocumentPublicId, lineas, await AccionesAsync(n, ct));
    }

    /// <summary>Lo que la persona puede hacer con la nota ahora (estado y permisos; las reglas finas las dice el servidor al intentarlo).</summary>
    public async Task<AccionesDeLaNotaDto> AccionesAsync(AdjustmentNote nota, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(nota);
        var registrar = await permisos.HasPermissionAsync(PermisoRegistrar, ct);
        var borrador = nota.Status == AdjustmentNoteStatus.Draft;
        var pendiente = nota.Status == AdjustmentNoteStatus.PendingApproval;
        return new AccionesDeLaNotaDto(
            CanEdit: borrador && registrar,
            CanReview: borrador && registrar,
            CanSubmit: borrador && registrar && nota.ContentSha256 is not null,
            CanApprove: pendiente && await permisos.HasPermissionAsync(PermisoAprobar, ct),
            CanWithdraw: pendiente && registrar,
            CanVoid: nota.Status == AdjustmentNoteStatus.Applied && await permisos.HasPermissionAsync(PermisoAnular, ct),
            CanDiscard: borrador && registrar);
    }

    private static AdjustmentNoteLineDto Linea(CargaDeLaNota carga, AdjustmentNoteLine l)
    {
        var persona = carga.Persona(l.PersonId);
        var concepto = l.MiscConceptId is { } c && carga.Conceptos.TryGetValue(c, out var co) ? co : null;
        var cuenta = l.AccountId is { } a && carga.CuentasContables.TryGetValue(a, out var cu) ? cu : null;
        var tercero = l.ThirdPartyPersonId is { } t ? carga.Persona(t) : null;
        var centro = l.CostCenterId is { } cc && carga.Centros.TryGetValue(cc, out var ce) ? ce : ((Guid, string)?)null;
        var sucursal = l.AccountBranchId is { } b && carga.Sucursales.TryGetValue(b, out var su) ? su : ((Guid, string)?)null;
        return new AdjustmentNoteLineDto(l.Ordinal, persona.PublicId, persona.Document, persona.Name, l.Kind.ToString(), l.Operation.ToString(),
            ContenidoDeLaNota.Lado(l.Kind, l.Operation), l.Amount, l.ProductPublicId, l.ProductNumber, concepto?.PublicId, concepto?.Code, concepto?.Name,
            l.LoanModality, l.AccountModality, cuenta?.PublicId, cuenta?.Code, cuenta?.Name, tercero?.PublicId, tercero?.Name, centro?.Item1, centro?.Item2,
            sucursal?.Item1, sucursal?.Item2, l.CrossDocument, l.Detail, l.ReceiptPublicId, l.ReceiptNumber, l.CreditBalancePublicId, l.CrossDocumentType,
            cuenta is null ? null : ReglasDe(cuenta));
    }

    /// <summary>Lo que exige la cuenta contable de una línea, como lo da la lista de cuentas de la nota.</summary>
    public static CuentaDeAjusteDto ReglasDe(ChartOfAccount c) => new(c.PublicId, c.Code, c.Name, c.RequiresThirdParty, c.RequiresCrossDocument,
        c.RequiresCostCenter, c.Nature.ToString(), c.RequiresBranch, c.RequiresTaxBase);

    /// <summary>
    /// Convierte las filas en líneas nuevas de la nota <paramref name="nota"/> (ordinal = fila). Resuelve todo de una vez y devuelve <b>todos</b> los errores por
    /// fila y columna; con uno no se guarda ninguna. Una línea contable sin cuenta toma la que propone el motivo de la nota (D3). Las reglas de negocio (saldos,
    /// cuadre, permisos) son de la revisión, no de aquí.
    /// </summary>
    public async Task<Result<IReadOnlyList<AdjustmentNoteLine>>> ResolverAsync(AdjustmentNote nota, IReadOnlyList<AdjustmentLineInput> filas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(nota);
        ArgumentNullException.ThrowIfNull(filas);
        var errores = new List<ErrorDeFilaDeAjuste>();

        var personasPedidas = filas.Select(f => f.PersonPublicId).Concat(filas.Where(f => f.ThirdPartyPersonPublicId is not null)
            .Select(f => f.ThirdPartyPersonPublicId!.Value)).Where(g => g != Guid.Empty).Distinct().ToList();
        var personas = personasPedidas.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.People.AsNoTracking().Where(p => personasPedidas.Contains(p.PublicId) && !p.IsDeleted).ToDictionaryAsync(p => p.PublicId, p => p.Id, ct);

        var productos = filas.Where(f => f.ProductPublicId is not null).Select(f => f.ProductPublicId!.Value).Distinct().ToList();
        var numeros = filas.Where(f => f.ProductPublicId is null && !string.IsNullOrWhiteSpace(f.ProductNumber)).Select(f => f.ProductNumber!.Trim()).Distinct().ToList();
        var creditos = await db.Loans.AsNoTracking().Where(l => !l.IsDeleted && (productos.Contains(l.PublicId) || numeros.Contains(l.Number)))
            .Select(l => new { l.PublicId, l.Number }).ToListAsync(ct);
        var cuentas = await db.MemberAccounts.AsNoTracking().Where(a => !a.IsDeleted && (productos.Contains(a.PublicId) || numeros.Contains(a.Number)))
            .Select(a => new { a.PublicId, a.Number }).ToListAsync(ct);

        var conceptosPorId = await recaudo.ConceptosAsync(filas.Where(f => f.MiscConceptPublicId is not null).Select(f => f.MiscConceptPublicId!.Value)
            .Distinct().ToList(), ct);
        var conceptosPorCodigo = await recaudo.ConceptosPorCodigoAsync(filas.Where(f => f.MiscConceptPublicId is null && !string.IsNullOrWhiteSpace(f.MiscConceptCode))
            .Select(f => f.MiscConceptCode!.Trim().ToUpperInvariant()).Distinct().ToList(), ct);

        var cuentasPorId = filas.Where(f => f.AccountPublicId is not null).Select(f => f.AccountPublicId!.Value).Distinct().ToList();
        var cuentasPorCodigo = filas.Where(f => f.AccountPublicId is null && !string.IsNullOrWhiteSpace(f.AccountCode)).Select(f => f.AccountCode!.Trim()).Distinct()
            .ToList();
        var contables = await db.ChartOfAccounts.AsNoTracking().Where(c => !c.IsDeleted && (cuentasPorId.Contains(c.PublicId) || cuentasPorCodigo.Contains(c.Code)))
            .Select(c => new { c.Id, c.PublicId, c.Code }).ToListAsync(ct);
        var propuesta = nota.ReasonId is { } motivo
            ? await db.AdjustmentReasons.AsNoTracking().Where(r => r.Id == motivo).Select(r => r.ProposedAccountId).FirstOrDefaultAsync(ct)
            : null;

        // 2026-12-09 (entrega E): los tipos de documento cruce que nombran las líneas contables, para decir en la fila si alguno no existe.
        var tiposPedidos = filas.Where(f => f.Kind == AdjustmentLineKind.LedgerAccount && !string.IsNullOrWhiteSpace(f.CrossDocumentType))
            .Select(f => f.CrossDocumentType!.Trim().ToUpperInvariant()).Distinct().ToList();
        var tiposDeCruce = tiposPedidos.Count == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await db.CrossDocumentTypes.AsNoTracking().Where(t => tiposPedidos.Contains(t.Code) && t.IsActive && !t.IsDeleted).Select(t => t.Code)
                .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        var centrosPedidos = filas.Where(f => f.CostCenterPublicId is not null).Select(f => f.CostCenterPublicId!.Value).Distinct().ToList();
        var centros = centrosPedidos.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.CostCenters.AsNoTracking().Where(c => centrosPedidos.Contains(c.PublicId) && !c.IsDeleted).ToDictionaryAsync(c => c.PublicId, c => c.Id, ct);
        var sucursalesPedidas = filas.Where(f => f.AccountBranchPublicId is not null).Select(f => f.AccountBranchPublicId!.Value).Distinct().ToList();
        var sucursales = sucursalesPedidas.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.Branches.AsNoTracking().Where(b => sucursalesPedidas.Contains(b.PublicId) && !b.IsDeleted).ToDictionaryAsync(b => b.PublicId, b => b.Id, ct);

        var lineas = new List<AdjustmentNoteLine>(filas.Count);
        for (var i = 0; i < filas.Count; i++)
        {
            var f = filas[i];
            var fila = i + 1;
            void Falla(string columna, string mensaje) => errores.Add(new ErrorDeFilaDeAjuste(fila, columna, mensaje));

            if (!personas.TryGetValue(f.PersonPublicId, out var persona)) Falla("person", "La persona no existe.");
            if (!Enum.IsDefined(f.Kind)) { Falla("kind", "La clase de línea no existe."); continue; }
            if (!ContenidoDeLaNota.Admite(f.Kind, f.Operation))
                Falla("operation", $"«{ContenidoDeLaNota.NombreDeClase(f.Kind)}» admite {string.Join(" o ",
                    ContenidoDeLaNota.OperacionesDe(f.Kind).Select(o => $"«{ContenidoDeLaNota.NombreDeOperacion(f.Kind, o)}»"))}.");
            if (f.Amount <= 0m) Falla("amount", "El valor tiene que ser mayor que cero.");
            else if (decimal.Round(f.Amount, 2) != f.Amount) Falla("amount", "El valor admite a lo sumo dos decimales.");

            var linea = new AdjustmentNoteLine
            {
                NoteId = nota.Id,
                Ordinal = fila,
                PersonId = persona,
                Kind = f.Kind,
                Operation = f.Operation,
                Amount = f.Amount,
                CrossDocument = Texto(f.CrossDocument, 40),
                Detail = Texto(f.Detail, 200),
            };

            switch (f.Kind)
            {
                case AdjustmentLineKind.Loan:
                    var credito = f.ProductPublicId is { } pc ? creditos.FirstOrDefault(c => c.PublicId == pc)
                        : creditos.FirstOrDefault(c => string.Equals(c.Number, f.ProductNumber?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (credito is null) Falla("product", f.ProductPublicId is null && string.IsNullOrWhiteSpace(f.ProductNumber) ? "Diga el crédito." : "El crédito no existe.");
                    else { linea.ProductPublicId = credito.PublicId; linea.ProductNumber = credito.Number; }
                    linea.LoanModality = f.LoanModality;
                    break;
                case AdjustmentLineKind.Account:
                    var cuenta = f.ProductPublicId is { } pa ? cuentas.FirstOrDefault(c => c.PublicId == pa)
                        : cuentas.FirstOrDefault(c => string.Equals(c.Number, f.ProductNumber?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (cuenta is null) Falla("product", f.ProductPublicId is null && string.IsNullOrWhiteSpace(f.ProductNumber) ? "Diga la cuenta." : "La cuenta no existe.");
                    else { linea.ProductPublicId = cuenta.PublicId; linea.ProductNumber = cuenta.Number; }
                    // 2026-12-10: la cuenta que se baja no lleva modalidad (no consigna).
                    linea.AccountModality = f.Operation == AdjustmentOperation.Withdraw ? null : f.AccountModality;
                    break;
                case AdjustmentLineKind.Invoice:
                    if (string.IsNullOrWhiteSpace(f.ProductNumber)) Falla("product", "Diga el número de la factura.");
                    else linea.ProductNumber = f.ProductNumber.Trim();
                    break;
                case AdjustmentLineKind.MiscConcept:
                case AdjustmentLineKind.Advance:
                    var concepto = f.MiscConceptPublicId is { } pm ? conceptosPorId.GetValueOrDefault(pm)
                        : string.IsNullOrWhiteSpace(f.MiscConceptCode) ? null : conceptosPorCodigo.GetValueOrDefault(f.MiscConceptCode.Trim().ToUpperInvariant());
                    if (concepto is null)
                        Falla("concept", f.MiscConceptPublicId is null && string.IsNullOrWhiteSpace(f.MiscConceptCode) ? "Diga el concepto." : "El concepto no existe.");
                    else linea.MiscConceptId = concepto.Id;
                    break;
                case AdjustmentLineKind.LedgerAccount:
                    var contable = f.AccountPublicId is { } pl ? contables.FirstOrDefault(c => c.PublicId == pl)
                        : string.IsNullOrWhiteSpace(f.AccountCode) ? null : contables.FirstOrDefault(c => c.Code == f.AccountCode.Trim());
                    if (contable is not null) linea.AccountId = contable.Id;
                    else if (f.AccountPublicId is null && string.IsNullOrWhiteSpace(f.AccountCode) && propuesta is { } p) linea.AccountId = p;
                    else Falla("account", f.AccountPublicId is null && string.IsNullOrWhiteSpace(f.AccountCode)
                        ? "Diga la cuenta contable (el motivo de la nota no propone una)." : "La cuenta contable no existe.");
                    if (f.ThirdPartyPersonPublicId is { } tp)
                    {
                        if (personas.TryGetValue(tp, out var tercero)) linea.ThirdPartyPersonId = tercero;
                        else Falla("thirdParty", "El tercero no existe.");
                    }
                    if (f.CostCenterPublicId is { } cc)
                    {
                        if (centros.TryGetValue(cc, out var centro)) linea.CostCenterId = centro;
                        else Falla("costCenter", "El centro de costo no existe.");
                    }
                    if (f.AccountBranchPublicId is { } bs)
                    {
                        if (sucursales.TryGetValue(bs, out var sucursal)) linea.AccountBranchId = sucursal;
                        else Falla("branch", "La sucursal no existe.");
                    }
                    // El tipo del cruce sólo vale con su número; sin tipo el comprobante usa «OT», como antes de la entrega E.
                    if (linea.CrossDocument is not null && Texto(f.CrossDocumentType, 10)?.ToUpperInvariant() is { } tipoDeCruce)
                    {
                        if (tiposDeCruce.Contains(tipoDeCruce)) linea.CrossDocumentType = tipoDeCruce;
                        else Falla("crossDocumentType", $"El tipo de documento cruce «{tipoDeCruce}» no existe o está inactivo en Contabilidad.");
                    }
                    break;
            }
            lineas.Add(linea);
        }

        return errores.Count > 0
            ? Result.Failure<IReadOnlyList<AdjustmentNoteLine>>(ErroresDeAjustes.LineasInvalidas(errores))
            : Result.Success<IReadOnlyList<AdjustmentNoteLine>>(lineas);
    }

    private static string? Texto(string? texto, int largo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpio = texto.Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }
}
