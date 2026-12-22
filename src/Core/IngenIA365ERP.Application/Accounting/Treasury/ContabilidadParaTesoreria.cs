using System.Globalization;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Treasury;

/// <summary>
/// Lo que Contabilidad responde a Tesorería (feature 015, US10, T0137; E-04; R-22; FR-102, FR-103, FR-209; contracts/interfaces.md §3). Es el <b>único</b> que
/// escribe <c>ACC_OwnBankAccountLinks</c>: Tesorería pide el vínculo de su cuenta propia con la cuenta contable bancaria del plan y nunca ve la cuenta; sólo el
/// vínculo resuelto (código y nombre) para mostrarlo. Desde la fase 16 (T0259) la validación previa y el saldo de un rol salen de la matriz de Tesorería; las
/// cuentas por pagar (T2) siguen vacías.
/// El saldo en libros y los movimientos de la cuenta bancaria salen de <c>ACC_JournalEntries</c> contabilizados (no hay saldos guardados, FR-046 de la 009). Las
/// escrituras van a la unidad de trabajo de quien llama, sin guardar: el alta de la cuenta propia y su vínculo nacen en el mismo guardado. (nuevo)
/// </summary>
public sealed class ContabilidadParaTesoreria(IApplicationDbContext db, IDateTimeService reloj, MediatR.ISender sender,
    RecaudoYTesoreria.ResolutorDeLaMatriz? resolutor = null, RecaudoYTesoreria.EvaluacionPreviaDeModulo? evaluacion = null) : IContabilidadParaTesoreria
{
    public async Task<EstadoDelPeriodoDto> EstadoDelPeriodoAsync(DateOnly fecha, CancellationToken ct)
    {
        var estado = await sender.Send(new Lending.Consultas.GetAccountingPeriodStatusQuery(fecha), ct);
        return estado.IsSuccess ? estado.Value : new EstadoDelPeriodoDto(false, EstadoDePeriodoContable.NotFound, null);
    }

    public const string PoliticaProvisional = "SinMatriz";

    public const string CodigoYaVinculada = "Accounting.OwnBankAccount.AlreadyLinked";
    public const string CodigoNoBancaria = "Accounting.OwnBankAccount.NotBankAccount";

    /// <summary>La validación previa por la matriz <c>ACC_TreasuryPostingRules</c> (fase 16, T0259); sin evaluador, «contabilizable» con la política provisional.</summary>
    public Task<EvaluacionContableDto> EvaluarAsync(IReadOnlyList<CombinacionDeHecho> combinaciones, CancellationToken ct) =>
        evaluacion is null
            ? Task.FromResult(new EvaluacionContableDto(true, PoliticaProvisional, []))
            : evaluacion.EvaluarAsync(RecaudoYTesoreria.MatricesDeRecaudoYTesoreria.Tesoreria, combinaciones, ct);

    public async Task<IReadOnlyList<CuentaContableBancariaDto>> CuentasBancariasDelPlanAsync(Guid? bankPublicId, CancellationToken ct)
    {
        var consulta = db.ChartOfAccounts.AsNoTracking().Where(c => c.BankId != null && c.IsMovement && c.IsActive);
        if (bankPublicId is { } banco) consulta = consulta.Where(c => c.Bank!.PublicId == banco);
        return await consulta.OrderBy(c => c.Code)
            .Select(c => new CuentaContableBancariaDto(c.PublicId, c.Code, c.Name, c.Bank!.PublicId, c.BankAccountNumber))
            .ToListAsync(ct);
    }

    public async Task<Result> VincularCuentaBancariaAsync(Guid ownBankAccountPublicId, Guid chartAccountPublicId, DateOnly desde, CancellationToken ct)
    {
        var cuenta = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == chartAccountPublicId, ct);
        if (cuenta is null || !cuenta.EsBancaria || !cuenta.IsMovement || !cuenta.IsActive)
            return Result.Failure(new Error(CodigoNoBancaria,
                "La cuenta contable elegida no es una cuenta bancaria de movimiento activa del plan: elija la auxiliar del banco (tiene banco y número)."));

        var vigentes = await db.OwnBankAccountLinks.Where(l => l.ValidTo == null).ToListAsync(ct);
        var otra = vigentes.FirstOrDefault(l => l.ChartOfAccountId == cuenta.Id && l.OwnBankAccountPublicId != ownBankAccountPublicId);
        if (otra is not null)
            return Result.Failure(new ErrorConDatos(CodigoYaVinculada,
                string.Create(CultureInfo.InvariantCulture, $"La cuenta contable {cuenta.Code} ya representa a otra cuenta bancaria propia: el vínculo es único en los dos sentidos."),
                new { chartAccount = cuenta.Code }));

        var propia = vigentes.FirstOrDefault(l => l.OwnBankAccountPublicId == ownBankAccountPublicId);
        if (propia is not null)
        {
            if (propia.ChartOfAccountId == cuenta.Id) return Result.Success();
            if (propia.ValidFrom >= desde) propia.IsDeleted = true;
            else propia.ValidTo = desde.AddDays(-1);
        }
        db.OwnBankAccountLinks.Add(new OwnBankAccountLink
        {
            OwnBankAccountPublicId = ownBankAccountPublicId,
            ChartOfAccountId = cuenta.Id,
            ValidFrom = desde,
            CreatedAt = reloj.UtcNow,
        });
        return Result.Success();
    }

    public async Task<VinculoDto?> VinculoAsync(Guid ownBankAccountPublicId, CancellationToken ct) =>
        await (from l in db.OwnBankAccountLinks.AsNoTracking()
               join c in db.ChartOfAccounts.AsNoTracking() on l.ChartOfAccountId equals c.Id
               where l.OwnBankAccountPublicId == ownBankAccountPublicId && l.ValidTo == null
               select new VinculoDto(l.OwnBankAccountPublicId, c.PublicId, c.Code, l.ValidFrom)).FirstOrDefaultAsync(ct);

    public async Task<decimal> SaldoEnLibrosAsync(Guid ownBankAccountPublicId, DateOnly fecha, CancellationToken ct)
    {
        var cuenta = await CuentaVinculadaAsync(ownBankAccountPublicId, fecha, ct);
        if (cuenta is null) return 0m;
        return await db.JournalEntries.AsNoTracking()
            .Where(j => j.AccountId == cuenta && j.IsPosted && j.Date <= fecha)
            .SumAsync(j => (decimal?)(j.Debit - j.Credit), ct) ?? 0m;
    }

    /// <summary>
    /// Segunda ronda del 2026-10-27 (D-i; FR-103): de los documentos de Tesorería dados, los que tienen su hecho <paramref name="tipoDeHecho"/> contabilizado con fecha hasta
    /// <paramref name="fecha"/> (lo que los libros ya reflejan). Sólo lectura de los recibos <c>ACC_TreasuryPostings</c> y sus movimientos.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> ContabilizadosAsync(string tipoDeHecho, IReadOnlyCollection<Guid> origenes, DateOnly fecha, CancellationToken ct)
    {
        if (origenes.Count == 0) return new HashSet<Guid>();
        var ids = origenes.ToList();
        var filas = await (from p in db.TreasuryPostings.AsNoTracking()
                           join j in db.JournalEntries.AsNoTracking() on p.AccountingDocumentId equals j.DocumentId
                           where p.MessageType == tipoDeHecho && ids.Contains(p.SourcePublicId) && j.IsPosted && j.Date <= fecha
                           select p.SourcePublicId).Distinct().ToListAsync(ct);
        return filas.ToHashSet();
    }

    public async Task<IReadOnlyList<MovimientoContableDeCuentaDto>> MovimientosDeCuentaBancariaAsync(Guid ownBankAccountPublicId, DateOnly desde, DateOnly hasta,
        CancellationToken ct)
    {
        var cuenta = await CuentaVinculadaAsync(ownBankAccountPublicId, hasta, ct);
        if (cuenta is null) return [];
        var filas = await (from j in db.JournalEntries.AsNoTracking()
                           join d in db.AccountingDocuments.AsNoTracking() on j.DocumentId equals d.Id
                           join t in db.VoucherTypes.AsNoTracking() on d.VoucherTypeId equals t.Id
                           where j.AccountId == cuenta && j.IsPosted && j.Date >= desde && j.Date <= hasta
                           orderby j.Date, d.Id, j.LineNumber
                           select new { j.PublicId, t.Code, d.Number, j.Date, j.Debit, j.Credit, j.Description, d.OriginModule }).ToListAsync(ct);
        return filas.Select(f => new MovimientoContableDeCuentaDto(f.PublicId,
            string.Create(CultureInfo.InvariantCulture, $"{f.Code}-{f.Number}"), f.Date, f.Debit, f.Credit, f.Description, f.OriginModule)).ToList();
    }

    /// <summary>El saldo contable de un rol de la matriz de Tesorería (fase 16, T0259).</summary>
    public Task<IReadOnlyList<SaldoContableDto>> SaldoContableAsync(SolicitudDeSaldo solicitud, CancellationToken ct) =>
        resolutor is null
            ? Task.FromResult<IReadOnlyList<SaldoContableDto>>([])
            : RecaudoYTesoreria.SaldosPorRol.SaldoAsync(db, resolutor, RecaudoYTesoreria.MatricesDeRecaudoYTesoreria.Tesoreria, solicitud, ct);

    /// <summary>
    /// Feature 015, T2 (fase 42, T0455; E-04; FR-125, FR-167): las cuentas por pagar contables que Tesorería puede pagar: lo pendiente por tercero y documento cruce en las
    /// cuentas que la matriz de Tesorería tuvo para el rol <c>CuentaPorPagarContable</c> —«las cuentas que Contabilidad marca por pagar»—, con los pagos de Tesorería ya
    /// restados (debitan la misma cuenta con el mismo cruce). Sin reglas para el rol, ninguna. La fecha es el vencimiento si es una factura de servicios (feature 039) y,
    /// si no, la del primer movimiento del documento (el libro no guarda el vencimiento); el filtro <c>DueUntil</c> la compara con ella.
    /// </summary>
    public async Task<IReadOnlyList<CuentaPorPagarDto>> CuentasPorPagarAsync(FiltroDeCuentasPorPagar filtro, CancellationToken ct)
    {
        var cuentas = await CuentasPorPagarContables.IdsAsync(db, ct);
        if (cuentas.Count == 0) return [];
        int? persona = filtro.PersonPublicId is { } pp
            ? await db.People.AsNoTracking().Where(p => p.PublicId == pp).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct)
            : null;
        if (filtro.PersonPublicId is not null && persona is null) return [];
        // Feature 030: también lo causado a mano en Contabilidad (comprobante del módulo contable, vivo) sin documento cruce: su clave es el comprobante
        // (ClaveDeCuentaPorPagar), y el pago de Tesorería lleva esa clave como cruce, así que se restan igual que con un cruce digitado.
        const string contable = AccountingDocument.ModuloContabilidad;
        var filas = await (from l in db.JournalEntries.AsNoTracking()
                           join d in db.AccountingDocuments.AsNoTracking() on l.DocumentId equals d.Id
                           join v in db.VoucherTypes.AsNoTracking().IgnoreQueryFilters() on d.VoucherTypeId equals v.Id
                           join p in db.People.AsNoTracking().IgnoreQueryFilters() on l.PersonId equals p.Id
                           where l.IsPosted && cuentas.Contains(l.AccountId) && l.PersonId != null
                                 && (l.CrossDocumentNumber != null
                                     || (d.OriginModule == contable && d.Number != null && d.ReversedByDocumentId == null && d.ReversesDocumentId == null))
                                 && (persona == null || l.PersonId == persona)
                           select new { l.CrossDocumentNumber, Tipo = v.Code, d.Number, PersonaPublica = p.PublicId, l.Date, l.Debit, l.Credit, l.Id, d.PublicId }).ToListAsync(ct);
        var vencimientos = await VencimientosDeFacturasDeServiciosAsync(persona, ct);
        return filas.GroupBy(f => (Clave: f.CrossDocumentNumber ?? ClaveDeCuentaPorPagar.DelComprobante(f.Tipo, f.Number!.Value), f.PersonaPublica))
            .Select(g => new CuentaPorPagarDto(g.OrderBy(x => x.Id).First().PublicId, g.Key.PersonaPublica, g.Key.Clave,
                vencimientos.TryGetValue((g.Key.PersonaPublica, g.Key.Clave), out var vence) ? vence : g.Min(x => x.Date), g.Sum(x => x.Credit - x.Debit)))
            .Where(c => c.Pending > 0m && (filtro.DueUntil == null || c.DueDate <= filtro.DueUntil)).OrderBy(c => c.DueDate).ToList();
    }

    /// <summary>
    /// Feature 039: lo pendiente de un tercero y un documento cruce en las cuentas por pagar contables y en las del rol <c>CuentasPorPagarProveedores</c>, sin los
    /// comprobantes de los orígenes dados (los recibos <c>ACC_InventoryPostings</c> y <c>ACC_TreasuryPostings</c> dicen cuáles son).
    /// </summary>
    public async Task<decimal> PendienteDelCruceAsync(Guid personPublicId, string cruce, IReadOnlyCollection<Guid> sinOrigenes, CancellationToken ct)
    {
        const string proveedores = IngenIA365ERP.Application.Common.Integration.Contracts.Treasury.RolesDeTesoreriaT2.CuentasPorPagarProveedores;
        var cuentas = (await CuentasPorPagarContables.IdsAsync(db, ct))
            .Union(await db.TreasuryPostingRules.AsNoTracking().Where(r => r.Role == proveedores).Select(r => r.AccountId).Distinct().ToListAsync(ct)).ToList();
        var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.PublicId == personPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (cuentas.Count == 0 || persona is null) return 0m;
        var origenes = sinOrigenes.ToList();
        var excluidos = await db.InventoryPostings.AsNoTracking().Where(p => origenes.Contains(p.SourcePublicId) && p.AccountingDocumentId != null)
            .Select(p => p.AccountingDocumentId!.Value).ToListAsync(ct);
        excluidos.AddRange(await db.TreasuryPostings.AsNoTracking().Where(p => origenes.Contains(p.SourcePublicId) && p.AccountingDocumentId != null)
            .Select(p => p.AccountingDocumentId!.Value).ToListAsync(ct));
        var lineas = db.JournalEntries.AsNoTracking()
            .Where(l => l.IsPosted && l.PersonId == persona && l.CrossDocumentNumber == cruce && cuentas.Contains(l.AccountId) && !excluidos.Contains(l.DocumentId));
        // Feature 030: la causada en Contabilidad sin cruce tiene por clave su comprobante.
        if (ClaveDeCuentaPorPagar.TryLeer(cruce, out var tipo, out var numero))
            lineas = lineas.Concat(
                from l in db.JournalEntries.AsNoTracking()
                join d in db.AccountingDocuments.AsNoTracking() on l.DocumentId equals d.Id
                join v in db.VoucherTypes.AsNoTracking().IgnoreQueryFilters() on d.VoucherTypeId equals v.Id
                where l.IsPosted && l.PersonId == persona && l.CrossDocumentNumber == null && cuentas.Contains(l.AccountId) && v.Code == tipo && d.Number == numero
                      && d.OriginModule == AccountingDocument.ModuloContabilidad && d.ReversedByDocumentId == null && d.ReversesDocumentId == null
                select l);
        return await lineas.SumAsync(l => (decimal?)(l.Credit - l.Debit), ct) ?? 0m;
    }

    /// <summary>Feature 039: el vencimiento de cada factura de servicios confirmada, por proveedor y número (su documento cruce).</summary>
    private async Task<Dictionary<(Guid Persona, string Numero), DateOnly>> VencimientosDeFacturasDeServiciosAsync(int? persona, CancellationToken ct)
    {
        var facturas = await db.ServiceInvoices.AsNoTracking()
            .Where(f => f.Status == Domain.Enums.Accounting.ServiceInvoiceStatus.Confirmed && f.CorrectsInvoiceId == null && f.DueDate != null && (persona == null || f.SupplierPersonId == persona))
            .Select(f => new { f.Supplier!.PublicId, f.Prefix, f.Number, f.DueDate }).ToListAsync(ct);
        var vencimientos = new Dictionary<(Guid, string), DateOnly>();
        foreach (var f in facturas) vencimientos[(f.PublicId, $"{f.Prefix}{f.Number}")] = f.DueDate!.Value;
        return vencimientos;
    }

    /// <summary>El rol de la matriz de Tesorería de las cuentas por pagar contables (contabilidad.md §5, T2).</summary>
    /// <remarks>2026-12-01: las cuentas que Tesorería paga como cuentas por pagar contables las dice <see cref="CuentasPorPagarContables"/>.</remarks>
    public const string RolCuentaPorPagarContable = IngenIA365ERP.Application.Common.Integration.Contracts.Treasury.RolesDeTesoreriaT2.CuentaPorPagarContable;

    /// <summary>La cuenta contable vinculada a la cuenta propia en la fecha (el vínculo vigente entonces).</summary>
    private async Task<int?> CuentaVinculadaAsync(Guid propia, DateOnly fecha, CancellationToken ct) =>
        await db.OwnBankAccountLinks.AsNoTracking()
            .Where(l => l.OwnBankAccountPublicId == propia && l.ValidFrom <= fecha && (l.ValidTo == null || l.ValidTo >= fecha))
            .OrderByDescending(l => l.ValidFrom)
            .Select(l => (int?)l.ChartOfAccountId)
            .FirstOrDefaultAsync(ct);

    /// <summary>La completitud de la matriz de Tesorería (fase 19, T0303).</summary>
    public async Task<CompletitudContableDeModuloDto> CompletitudDeLaMatrizAsync(DateOnly fecha, CancellationToken ct) =>
        await Receipts.CompletitudDeModulo.LeerAsync(sender, Posting.ModuloContable.Tesoreria, await EstadoDelPeriodoAsync(fecha, ct), fecha, ct);
}

/// <summary>
/// La clave de una cuenta por pagar causada en Contabilidad sin documento cruce (feature 030): el comprobante, «tipo#número» (CG#12). Es el cruce que lleva su orden
/// y su pago; el «#» la separa de un cruce digitado. (nuevo)
/// </summary>
public static class ClaveDeCuentaPorPagar
{
    public static string DelComprobante(string tipo, long numero) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{tipo}#{numero}");

    public static bool TryLeer(string? clave, out string tipo, out long numero)
    {
        tipo = string.Empty;
        numero = 0;
        var i = clave?.LastIndexOf('#') ?? -1;
        if (i <= 0 || clave is null) return false;
        tipo = clave[..i];
        return long.TryParse(clave.AsSpan(i + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out numero);
    }
}

/// <summary>
/// Las cuentas que Tesorería paga como cuentas por pagar contables (por tercero y documento cruce): las del rol <c>CuentaPorPagarContable</c> de su matriz y, desde el
/// 2026-12-01 (pedido del dueño: SOAT en 24109503 y SOLIDARIA en 24109504), las cuentas de pasivo (clase 2) a las que la matriz de Recaudo lleva un concepto vario —lo
/// recaudado para un tercero—, sin repetirlas en la matriz de Tesorería; y desde el 2026-12-07, las del rol <c>PagoATerceroPorPagar</c> de la matriz de Cartera (el
/// giro a un tercero que queda por pagar, con el crédito de cruce). Lo leen la consulta de cuentas por pagar y el pago de una de ellas. (nuevo)
/// </summary>
public static class CuentasPorPagarContables
{
    public static async Task<IReadOnlyList<int>> IdsAsync(IApplicationDbContext db, CancellationToken ct)
    {
        var deTesoreria = await db.TreasuryPostingRules.AsNoTracking().Where(r => r.Role == ContabilidadParaTesoreria.RolCuentaPorPagarContable)
            .Select(r => r.AccountId).Distinct().ToListAsync(ct);
        const string concepto = IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.RolesDeRecaudo.ConceptoVario;
        var deConceptos = await (from r in db.ReceiptsPostingRules.AsNoTracking()
                                 join a in db.ChartOfAccounts.AsNoTracking() on r.AccountId equals a.Id
                                 where r.Role == concepto && a.Code.StartsWith("2")
                                 select r.AccountId).Distinct().ToListAsync(ct);
        // 2026-12-07 (pedido del dueño, SOAT financiado): también las del giro a un tercero que Cartera deja como cuenta por pagar (rol PagoATerceroPorPagar
        // de su matriz), con el beneficiario de tercero y el crédito de cruce.
        const string giroPorPagar = Lending.Reglas.RolesDeCuentaDeCartera.PagoATerceroPorPagar;
        var deCartera = await db.LendingPostingRules.AsNoTracking().Where(r => r.Role == giroPorPagar).Select(r => r.AccountId).Distinct().ToListAsync(ct);
        // Feature 039 (frente D): y las de las facturas de servicios confirmadas en Contabilidad, sin repetirlas en la matriz de Tesorería.
        var deServicios = await db.ServiceInvoices.AsNoTracking().Where(f => f.Status == Domain.Enums.Accounting.ServiceInvoiceStatus.Confirmed && f.PayableAccountId != null)
            .Select(f => f.PayableAccountId!.Value).Distinct().ToListAsync(ct);
        return deTesoreria.Union(deConceptos).Union(deCartera).Union(deServicios).ToList();
    }
}
