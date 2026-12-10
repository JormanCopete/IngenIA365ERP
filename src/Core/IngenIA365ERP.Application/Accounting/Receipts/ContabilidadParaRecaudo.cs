using IngenIA365ERP.Application.Accounting.Lending.Consultas;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Receipts;

/// <summary>
/// Lo que Contabilidad responde a Recaudo (feature 015, T0091, T0259; R-22, R-23; FR-004, FR-209; contracts/interfaces.md §3):
/// <list type="bullet">
/// <item>la validación previa por la matriz <c>ACC_ReceiptsPostingRules</c> (<see cref="EvaluacionPreviaDeModulo"/>), con la política
/// <c>Contabilidad.FaltaDeRegla</c> de <c>RCD</c>;</item>
/// <item>el estado del período es el de siempre (<see cref="GetAccountingPeriodStatusQuery"/>, el mismo que lee Cartera);</item>
/// <item>el saldo contable de un rol (caja por oficina, partidas, saldos a favor) a una fecha, por <see cref="SaldosPorRol"/>: sin regla para el rol, «sin dato».</item>
/// </list>
/// Recaudo no conoce nada de esto: sólo la interfaz (<c>RecaudoNoConoceContabilidad</c>). Las cuentas por cobrar comerciales llegan con R1. Sin evaluador (las
/// pruebas que construyen la clase a mano) responde como antes de la fase 16: «contabilizable» y saldo «sin dato». (nuevo)
/// </summary>
public sealed class ContabilidadParaRecaudo(
    ISender sender, IApplicationDbContext? db = null, ResolutorDeLaMatriz? resolutor = null, EvaluacionPreviaDeModulo? evaluacion = null)
    : IContabilidadParaRecaudo
{
    /// <summary>La política que informa la validación previa sin evaluador.</summary>
    public const string PoliticaProvisional = "SinMatriz";

    public Task<EvaluacionContableDto> EvaluarAsync(IReadOnlyList<CombinacionDeHecho> combinaciones, CancellationToken ct) =>
        evaluacion is null
            ? Task.FromResult(new EvaluacionContableDto(true, PoliticaProvisional, []))
            : evaluacion.EvaluarAsync(MatricesDeRecaudoYTesoreria.Recaudo, combinaciones, ct);

    public async Task<EstadoDelPeriodoDto> EstadoDelPeriodoAsync(DateOnly fecha, CancellationToken ct)
    {
        var estado = await sender.Send(new GetAccountingPeriodStatusQuery(fecha), ct);
        return estado.IsSuccess ? estado.Value : new EstadoDelPeriodoDto(false, EstadoDePeriodoContable.NotFound, null);
    }

    public Task<IReadOnlyList<SaldoContableDto>> SaldoContableAsync(SolicitudDeSaldo solicitud, CancellationToken ct) =>
        db is null || resolutor is null
            ? Task.FromResult<IReadOnlyList<SaldoContableDto>>([])
            : SaldosPorRol.SaldoAsync(db, resolutor, MatricesDeRecaudoYTesoreria.Recaudo, solicitud, ct);

    /// <summary>
    /// Feature 015, R1 (T0396; FR-049, FR-167; E-04): las cuentas por cobrar comerciales pendientes de la persona, por factura (documento cruce), sobre las cuentas que la
    /// matriz de Recaudo tiene (o tuvo) para el rol <c>CuentasPorCobrarComerciales</c>: lo contabilizado por los demás módulos (la venta de Comercial, sus notas) neto
    /// de débitos y créditos. Lo que cobró Recaudo no entra aquí —Recaudo lo descuenta con sus propias aplicaciones, contabilizadas o no—, así un recibo que espera su lote
    /// no deja cobrar dos veces. Sin base o sin cuentas, nada. (nuevo)
    /// </summary>
    public async Task<IReadOnlyList<CuentaPorCobrarComercialDto>> CuentasPorCobrarComercialesAsync(Guid personPublicId, CancellationToken ct)
    {
        if (db is null) return [];
        // Toda cuenta que la matriz tuvo para el rol, vigente o no: una factura vieja sigue pendiente en la cuenta donde se cargó.
        var cuentas = await db.ReceiptsPostingRules.AsNoTracking().Where(r => r.Role == RolCuentasPorCobrarComerciales).Select(r => r.AccountId).Distinct()
            .ToListAsync(ct);
        if (cuentas.Count == 0) return [];
        var persona = await db.People.AsNoTracking().Where(p => p.PublicId == personPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (persona is null) return [];
        var filas = await (from l in db.JournalEntries.AsNoTracking()
                           join d in db.AccountingDocuments.AsNoTracking() on l.DocumentId equals d.Id
                           where l.IsPosted && l.PersonId == persona && cuentas.Contains(l.AccountId) && l.CrossDocumentNumber != null
                                 && d.OriginModule != Posting.ModuloContable.Recaudo
                           select new { l.CrossDocumentNumber, l.Date, l.Debit, l.Credit, l.Id, d.PublicId }).ToListAsync(ct);
        return filas.GroupBy(f => f.CrossDocumentNumber!)
            .Select(g => new CuentaPorCobrarComercialDto(g.OrderBy(x => x.Id).First().PublicId, g.Key, g.Min(x => x.Date), g.Sum(x => x.Debit - x.Credit)))
            .Where(c => c.Pending > 0m).OrderBy(c => c.Date).ToList();
    }

    /// <summary>El rol de la matriz de Recaudo de las cuentas por cobrar comerciales (contabilidad.md §5).</summary>
    public const string RolCuentasPorCobrarComerciales = "CuentasPorCobrarComerciales";

    /// <summary>La completitud de la matriz de Recaudo (fase 19, T0303): la misma consulta que la pantalla de completitud.</summary>
    public async Task<CompletitudContableDeModuloDto> CompletitudDeLaMatrizAsync(DateOnly fecha, CancellationToken ct) =>
        await CompletitudDeModulo.LeerAsync(sender, Posting.ModuloContable.Recaudo, await EstadoDelPeriodoAsync(fecha, ct), fecha, ct);

    /// <summary>
    /// 2026-11-16 (pedido del dueño): la cuenta de cada concepto vario en la matriz de Recaudo a la fecha, resuelta como la resuelve el consumo del recibo
    /// (<see cref="MatrizVigente.Resolver"/>: el rol <c>ConceptoVario</c> de <c>ReciboEmitido</c> con el código del concepto, la regla más específica). Sólo las otras
    /// dimensiones que la regla no fije cuentan: una regla de una sola oficina no casa sin la oficina, así que la que se informa es la general del concepto. Un empate o
    /// la falta de regla dejan el concepto fuera. Informativa: no se guarda en Recaudo. (nuevo)
    /// </summary>
    public Task<IReadOnlyDictionary<string, CuentaDeConceptoVarioDto>> CuentasDeConceptosVariosAsync(IReadOnlyCollection<string> codigos, DateOnly fecha,
        CancellationToken ct) => CuentasPorRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.ConceptoVario, codigos, fecha, ct);

    /// <summary>Feature 032 (2026-12-03): la cuenta del descuento de las opciones del concepto vario a la fecha; nula sin regla. (nuevo)</summary>
    public async Task<CuentaDeConceptoVarioDto?> CuentaDelDescuentoDeConceptoAsync(string codigoDelConcepto, DateOnly fecha, CancellationToken ct) =>
        (await CuentasPorRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.DescuentoDeConceptoVario, [codigoDelConcepto], fecha, ct))
            .GetValueOrDefault(codigoDelConcepto);

    /// <summary>2026-12-10: la cuenta del IVA descontable del egreso vario a la fecha; nula sin regla. (nuevo)</summary>
    public async Task<CuentaDeConceptoVarioDto?> CuentaDelIvaDeEgresoVarioAsync(string codigoDelConcepto, DateOnly fecha, CancellationToken ct) =>
        (await CuentasPorRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.IvaDeEgresoVario, [codigoDelConcepto], fecha, ct,
            Common.Integration.Contracts.Receipts.EgresoDeCajaEntregadoV1.Type)).GetValueOrDefault(codigoDelConcepto);

    /// <summary>2026-12-10: la regla propia del IVA del egreso vario, como la cuenta del concepto. (nuevo)</summary>
    public Task<Result> FijarCuentaDelIvaDeEgresoVarioAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        FijarCuentaDeRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.IvaDeEgresoVario, "Cuenta del IVA del egreso vario", codigoDelConcepto,
            cuentaPublicId, desde, ct);

    /// <summary>
    /// 2026-12-10 (pedido del dueño): lo legalizado de cada egreso: la cuenta del concepto en el egreso (la matriz a su fecha) y, en ella, lo contabilizado por
    /// fuera de Recaudo con el mismo tercero y cruce (crédito − débito). El tipo de cruce sale de la línea con que Recaudo contabilizó el egreso. (nuevo)
    /// </summary>
    public async Task<IReadOnlyList<LegalizacionDeEgresoDto>> LegalizacionDeEgresosAsync(IReadOnlyList<EgresoPorLegalizarConsulta> egresos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(egresos);
        var salida = new List<LegalizacionDeEgresoDto>(egresos.Count);
        if (db is null || resolutor is null || egresos.Count == 0)
            return egresos.Select(e => new LegalizacionDeEgresoDto(e.Key, null, null, null, null, 0m)).ToList();
        var personas = egresos.Select(e => e.PersonPublicId).Distinct().ToList();
        var idsDePersona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.PublicId))
            .ToDictionaryAsync(p => p.PublicId, p => p.Id, ct);
        foreach (var porFecha in egresos.GroupBy(e => e.Date))
        {
            var cuentas = await CuentasPorRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.ConceptoVario,
                porFecha.Select(e => e.ConceptCode).ToList(), porFecha.Key, ct, Common.Integration.Contracts.Receipts.EgresoDeCajaEntregadoV1.Type);
            foreach (var e in porFecha)
            {
                if (!cuentas.TryGetValue(e.ConceptCode, out var cuenta) || !idsDePersona.TryGetValue(e.PersonPublicId, out var persona))
                {
                    salida.Add(new LegalizacionDeEgresoDto(e.Key, null, null, null, null, 0m));
                    continue;
                }
                var cuentaId = await db.ChartOfAccounts.AsNoTracking().Where(a => a.PublicId == cuenta.AccountPublicId).Select(a => a.Id).FirstAsync(ct);
                var filas = await (from l in db.JournalEntries.AsNoTracking()
                                   join d in db.AccountingDocuments.AsNoTracking() on l.DocumentId equals d.Id
                                   where l.IsPosted && l.AccountId == cuentaId && l.PersonId == persona && l.CrossDocumentNumber == e.CrossDocument
                                   select new { d.OriginModule, l.Debit, l.Credit, l.CrossDocumentTypeId }).ToListAsync(ct);
                var legalizado = filas.Where(f => f.OriginModule != Posting.ModuloContable.Recaudo).Sum(f => f.Credit - f.Debit);
                var tipoId = filas.Where(f => f.OriginModule == Posting.ModuloContable.Recaudo && f.Debit > 0m).Select(f => f.CrossDocumentTypeId).FirstOrDefault();
                var tipo = tipoId is { } t
                    ? await db.CrossDocumentTypes.AsNoTracking().Where(x => x.Id == t).Select(x => x.Code).FirstOrDefaultAsync(ct)
                    : null;
                salida.Add(new LegalizacionDeEgresoDto(e.Key, cuenta.AccountCode, cuenta.AccountName, cuenta.AccountPublicId, tipo, legalizado));
            }
        }
        return salida;
    }

    private async Task<IReadOnlyDictionary<string, CuentaDeConceptoVarioDto>> CuentasPorRolAsync(string rolDelConcepto, IReadOnlyCollection<string> codigos,
        DateOnly fecha, CancellationToken ct, string hecho = Common.Integration.Contracts.Receipts.ReciboEmitidoV1.Type)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        var salida = new Dictionary<string, CuentaDeConceptoVarioDto>(StringComparer.OrdinalIgnoreCase);
        if (resolutor is null || codigos.Count == 0) return salida;
        var matriz = await resolutor.CargarAsync(MatricesDeRecaudoYTesoreria.Recaudo, fecha, fecha, ct);
        foreach (var codigo in codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var linea = new LineaDeHecho(rolDelConcepto, false, 0m, null, null,
                new Dictionary<string, string>(StringComparer.Ordinal) { [MatricesDeRecaudoYTesoreria.Concepto] = codigo }, null);
            var resuelta = matriz.Resolver(hecho, linea, fecha);
            if (resuelta.IsFailure) continue;
            // 2026-12-01: ¿la regla que gana es la propia del concepto o una general que lo captura?
            var regla = matriz.Reglas.FirstOrDefault(r => r.PublicId == resuelta.Value.ReglaPublicId);
            var propia = regla is not null && string.Equals(regla.MiscConceptCode?.Trim(), codigo, StringComparison.OrdinalIgnoreCase);
            salida[codigo] = Dto(codigo, resuelta.Value.Cuenta, propia, resuelta.Value.CostCenterId is not null);
        }
        return salida;
    }

    private static CuentaDeConceptoVarioDto Dto(string codigo, Domain.Entities.Accounting.ChartOfAccount c, bool propia, bool conCentro) =>
        new(codigo, c.Code, c.Name, c.PublicId, propia, c.RequiresThirdParty, c.RequiresCrossDocument, c.RequiresCostCenter, conCentro);

    /// <summary>La cuenta elegida no sirve para Recaudo. (nuevo)</summary>
    public const string CodigoCuentaNoElegible = "Receipts.MiscConcept.AccountNotEligible";

    /// <summary>2026-12-01 (pedido del dueño): la cuenta elegida para un concepto vario, si sirve para Recaudo, con lo que exige. (nuevo)</summary>
    public async Task<Result<CuentaDeConceptoVarioDto>> CuentaParaConceptoAsync(string codigoDelConcepto, Guid cuentaPublicId, CancellationToken ct)
    {
        if (db is null) return Result.Failure<CuentaDeConceptoVarioDto>(SinContabilidadParaConceptos.Error);
        var cuenta = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.PublicId == cuentaPublicId, ct);
        if (cuenta is null) return Result.Failure<CuentaDeConceptoVarioDto>(new Error(CodigoCuentaNoElegible, "No existe esa cuenta."));
        if (!cuenta.IsMovement || !cuenta.IsActive)
            return Result.Failure<CuentaDeConceptoVarioDto>(new Error(CodigoCuentaNoElegible,
                $"La cuenta {cuenta.Code} no sirve para un concepto: tiene que ser auxiliar (de movimiento) y estar activa."));
        if (!Posting.ModuloContable.Habilitada(cuenta.EnabledModules, Posting.ModuloContable.Recaudo))
            return Result.Failure<CuentaDeConceptoVarioDto>(new Error(CodigoCuentaNoElegible,
                $"La cuenta {cuenta.Code} · {cuenta.Name} no está habilitada para Recaudo: habilítela en el plan de cuentas (módulos de la cuenta) y vuelva a guardar."));
        return Result.Success(Dto(codigoDelConcepto, cuenta, true, false));
    }

    /// <summary>
    /// 2026-12-01 (pedido del dueño): la regla propia del concepto en la matriz de Recaudo. Si la vigente a <paramref name="desde"/> ya va a la cuenta, nada. Si la
    /// propia empezó ese mismo día o después y nada se contabilizó con ella, se corrige en su sitio (un error del mismo día no deja una versión de un día); si no,
    /// versión nueva por <see cref="CreateModulePostingRuleCommand"/>, que cierra la anterior la víspera y rechaza lo retroactivo. (nuevo)
    /// </summary>
    public Task<Result> FijarCuentaDeConceptoVarioAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        FijarCuentaDeRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.ConceptoVario, "Cuenta del concepto vario", codigoDelConcepto, cuentaPublicId,
            desde, ct);

    /// <summary>Feature 032 (2026-12-03): la regla propia del descuento de las opciones del concepto, como la cuenta del concepto. (nuevo)</summary>
    public Task<Result> FijarCuentaDelDescuentoDeConceptoAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        FijarCuentaDeRolAsync(Common.Integration.Contracts.Receipts.RolesDeRecaudo.DescuentoDeConceptoVario, "Cuenta del descuento del concepto vario",
            codigoDelConcepto, cuentaPublicId, desde, ct);

    private async Task<Result> FijarCuentaDeRolAsync(string rol, string rotulo, string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct)
    {
        if (db is null) return Result.Failure(SinContabilidadParaConceptos.Error);
        var elegible = await CuentaParaConceptoAsync(codigoDelConcepto, cuentaPublicId, ct);
        if (elegible.IsFailure) return Result.Failure(elegible.Error);
        var codigo = codigoDelConcepto.Trim();
        const string cualquiera = Domain.Entities.Accounting.Integration.ReglaContableDeModulo.Cualquiera;
        var propias = await db.ReceiptsPostingRules
            .Where(r => r.Role == rol && r.FactType == cualquiera && r.MiscConceptCode == codigo
                        && r.BranchCode == null && r.CollectionPointCode == null && r.CashBoxCode == null && r.MeansCode == null && r.MeansClass == null
                        && r.TargetModule == null && r.TargetNature == null && r.CollectorClass == null && r.OwnBankAccountCode == null && r.OrderOrigin == null
                        && r.OrderKind == null && r.Cause == null)
            .ToListAsync(ct);
        var cuentaId = await db.ChartOfAccounts.AsNoTracking().Where(a => a.PublicId == cuentaPublicId).Select(a => a.Id).FirstAsync(ct);
        var vigente = propias.Where(r => r.VigenteEn(desde)).OrderByDescending(r => r.ValidFrom).FirstOrDefault();
        if (vigente is not null && vigente.AccountId == cuentaId && propias.All(r => r.ValidFrom <= desde)) return Result.Success();
        var posterior = propias.Where(r => r.ValidFrom >= desde).OrderByDescending(r => r.ValidFrom).FirstOrDefault();
        if (posterior is not null)
        {
            var modulo = MatricesDeRecaudoYTesoreria.De(Posting.ModuloContable.Recaudo)!;
            if (await CreateModulePostingRuleCommandHandler.UltimoContabilizadoQueCoincideAsync(db, modulo, posterior, ct) is null)
            {
                posterior.AccountId = cuentaId;
                await db.SaveChangesAsync(ct);
                return Result.Success();
            }
        }
        var creada = await sender.Send(new CreateModulePostingRuleCommand(Posting.ModuloContable.Recaudo, null, rol,
            new DimensionesDeReglaDeModuloDto(MiscConceptCode: codigo), cuentaPublicId, null, desde, $"{rotulo} {codigo}",
            $"{rotulo} {codigo}, desde su configuración en Recaudo."), ct);
        return creada.IsSuccess ? Result.Success() : Result.Failure(creada.Error);
    }
}

/// <summary>Lo común de la completitud de Recaudo y Tesorería para su activación (fase 19, T0303). (nuevo)</summary>
public static class CompletitudDeModulo
{
    public static async Task<CompletitudContableDeModuloDto> LeerAsync(ISender sender, string modulo, EstadoDelPeriodoDto estado, DateOnly fecha, CancellationToken ct)
    {
        if (!estado.AccountingInitialized) return new CompletitudContableDeModuloDto(false, false, 100m, 0);
        var r = await sender.Send(new GetModuleCompletenessQuery(modulo, fecha), ct);
        if (r.IsFailure) return new CompletitudContableDeModuloDto(true, false, 0m, 0);
        return new CompletitudContableDeModuloDto(true, r.Value.NotPosted, r.Value.Percent, r.Value.Total - r.Value.Complete);
    }
}
