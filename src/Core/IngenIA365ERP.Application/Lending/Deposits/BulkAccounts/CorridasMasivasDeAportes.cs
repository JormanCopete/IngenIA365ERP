using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Lending.Deposits.Activation;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Application.Lending.Deposits.Lines;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Processes;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.BulkCharges;
using IngenIA365ERP.Domain.Lending.Deposits;
using Microsoft.EntityFrameworkCore;
using M = IngenIA365ERP.Domain.Lending.Deposits.ReglasDeCorridasDeAportes.Motivos;

namespace IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;

/// <summary>Lo que la vista previa decide de una cuenta o un asociado (antes de escribirlo como <see cref="ContributionBulkRunLine"/>).</summary>
public sealed record LineaDeCorridaCalculada(
    int PersonId,
    int? AccountId,
    string? AccountNumber,
    int? BranchId,
    int? SourceRow,
    decimal? BeforeAmount,
    RepaymentChannel? BeforeChannel,
    decimal? EffectiveBefore,
    decimal? AfterAmount,
    RepaymentChannel? AfterChannel,
    decimal? EffectiveAfter,
    string? RequestedNumber,
    DateOnly? FirstDueDate,
    string? Reason,
    string? Detail)
{
    public bool Incluida => Reason is null;
}

/// <summary>El resultado de calcular una corrida: sus líneas, su huella y la cuota de la línea.</summary>
public sealed record CalculoDeCorridaDeAportes(IReadOnlyList<LineaDeCorridaCalculada> Lineas, string Huella, decimal? CuotaDeLaLinea)
{
    public int Incluidas => Lineas.Count(l => l.Incluida);
}

/// <summary>
/// El corazón de las corridas masivas de aportes (2026-12-01, pedido del dueño): lee la línea en el alcance y su versión vigente, valida los datos, arma la
/// población (las cuentas de la línea o los asociados, por filtros o por el plano), decide cuenta por cuenta —o asociado por asociado— qué pasa y por qué
/// queda fuera, y sella la huella. No escribe en las cuentas: eso es de <see cref="AplicacionDeCuotasMasivas"/> y <see cref="AperturaMasivaDeAportes"/>. (nuevo)
/// </summary>
public sealed class CorridasMasivasDeAportes(
    IApplicationDbContext db,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    ReglasDeParametrosDeCartera parametros,
    IDateTimeService reloj,
    IValoresNacionales? valores = null)
{
    private static readonly DeceasedCaseStatus[] CasosVivos = [DeceasedCaseStatus.Registered, DeceasedCaseStatus.DeliveryPending, DeceasedCaseStatus.Approved];

    /// <summary>La corrida viva de la clase pedida (otra clase = la misma respuesta que si no existiera: cada clase tiene su permiso).</summary>
    public async Task<ContributionBulkRun?> LeerAsync(Guid publicId, ContributionBulkRunKind clase, bool seguir, CancellationToken ct)
    {
        var consulta = seguir ? db.ContributionBulkRuns : db.ContributionBulkRuns.AsNoTracking();
        var run = await consulta.FirstOrDefaultAsync(r => r.PublicId == publicId && r.Kind == clase && !r.IsDeleted, ct);
        return run is not null && await EnAlcanceAsync(run, ct) ? run : null;
    }

    /// <summary>¿Está la línea de la corrida en el alcance de quien la toca? Fuera, la corrida responde como si no existiera.</summary>
    public async Task<bool> EnAlcanceAsync(ContributionBulkRun run, CancellationToken ct) => (await alcance.ObtenerAsync(ct)).IncluyeLinea(run.CreditLineId);

    /// <summary>¿Rigen los aportes hoy en la cooperativa?</summary>
    public async Task<bool> AportesActivadosAsync(CancellationToken ct) =>
        (await ActivacionesDeCaptacion.LeerAsync(db, ct)).RigeEn(LineNature.Contribution, reloj.HoyLocal);

    /// <summary>
    /// Pone los datos de la entrada en el borrador: la línea de aportes en el alcance, el origen (cambiar de origen descarta las filas del plano) y los
    /// datos de su clase. Las reglas de los valores las revisa <see cref="CalcularAsync"/>.
    /// </summary>
    public async Task<Result> AplicarEntradaAsync(ContributionBulkRun run, ContributionBulkRunInput e, CancellationToken ct)
    {
        var linea = await LectorDeLineasDeCaptacion.LineaEnAlcanceAsync(db, alcance, auditoria, e.CreditLinePublicId, seguir: false, ct);
        if (linea.IsFailure || linea.Value.Nature != LineNature.Contribution) return Result.Failure(ErroresDeCorridasDeAportes.LineaInexistente());
        int? oficina = null;
        if (e.OfficePublicId is { } publica)
        {
            oficina = await db.Branches.AsNoTracking().Where(b => b.PublicId == publica && !b.IsDeleted).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
            if (oficina is null) return Result.Failure(ErroresDeCorridasDeAportes.Datos("La oficina no existe.", "officePublicId"));
        }

        var anterior = OrigenDeCorridaDeAportes.Leer(run.FiltersJson);
        var mismaLinea = run.CreditLineId == linea.Value.Id;
        run.CreditLineId = linea.Value.Id;
        run.FiltersJson = (e.Source == ContributionBulkSource.File
            ? new OrigenDeCorridaDeAportes(null, run.Source == ContributionBulkSource.File && mismaLinea ? anterior.Rows ?? [] : [])
            : new OrigenDeCorridaDeAportes(e.Filters ?? new ContributionBulkFiltersInput(), null)).Escribir();
        run.Source = e.Source;
        run.Amount = e.Amount;
        run.RepaymentChannel = e.RepaymentChannel;
        if (run.Kind == ContributionBulkRunKind.InstallmentUpdate)
        {
            run.Action = e.Action;
            run.Percent = e.Action == ContributionInstallmentAction.ChangePercent ? e.Percent : null;
            if (e.Action is ContributionInstallmentAction.FollowLine or ContributionInstallmentAction.KeepAmount or ContributionInstallmentAction.ChangePercent)
                run.Amount = null;
            run.EffectiveFrom = e.EffectiveFrom;
        }
        else
        {
            run.FirstDueDate = e.FirstDueDate;
            run.OfficeId = oficina;
        }
        return Result.Success();
    }

    // ------------------------------------------------------------------------------------------------------ calcular --

    /// <summary>Calcula la corrida sin escribir nada: la de su clase.</summary>
    public Task<Result<CalculoDeCorridaDeAportes>> CalcularAsync(ContributionBulkRun run, CancellationToken ct) =>
        run.Kind == ContributionBulkRunKind.InstallmentUpdate ? CalcularActualizacionAsync(run, ct) : CalcularAperturaAsync(run, ct);

    private async Task<Result<CalculoDeCorridaDeAportes>> CalcularActualizacionAsync(ContributionBulkRun run, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        if (run.Action is not { } accion) return Falla(ErroresDeCorridasDeAportes.Datos("Elija qué se le hace a la cuota.", "action"));
        if (ReglasDeCorridasDeAportes.ValidarActualizacion(accion, run.Amount, run.Percent, run.RepaymentChannel) is { } invalida) return Falla(invalida);
        if (run.RepaymentChannel is { } canalNuevo && !CuotaPropiaDeAportes.Canales.Contains(canalNuevo))
            return Falla(ErroresDeCorridasDeAportes.Datos("El canal de pago de una cuenta de aportes es caja, nómina o pagaduría.", "repaymentChannel"));
        if (run.EffectiveFrom is not { } desde) return Falla(ErroresDeCorridasDeAportes.Datos("Diga desde qué mes rige.", "effectiveFrom"));
        if (ReglasDeCorridasDeAportes.ValidarRigeDesde(desde, hoy) is { } mesInvalido) return Falla(mesInvalido);

        var linea = await db.CreditLines.AsNoTracking().FirstAsync(l => l.Id == run.CreditLineId, ct);
        var version = await LectorDeLineasDeCaptacion.VigenteDeAportesAsync(db, linea.Id, desde, null, ct);
        if (version is null) return Falla(ErroresDeCorridasDeAportes.LineaSinVersion(linea.Code, desde));
        var cuotaDeLaLinea = (await CondicionesDeCuotaDeAportes.DeLaLineaAsync(db, valores, linea.Id, desde, ct))?.Valor;
        var alcanceLeido = await alcance.ObtenerAsync(ct);
        var origen = OrigenDeCorridaDeAportes.Leer(run.FiltersJson);

        // La población: las cuentas de la línea con los filtros, o las de las filas del plano (cada una con su motivo si no sirve).
        var filas = new List<(MemberAccount? Cuenta, FilaDeCorridaDeAportes? Fila, string? Motivo, string? Detalle)>();
        if (run.Source == ContributionBulkSource.File)
        {
            var ids = (origen.Rows ?? []).Where(r => r.AccountId is not null).Select(r => r.AccountId!.Value).Distinct().ToList();
            var cuentas = new Dictionary<int, MemberAccount>();
            foreach (var trozo in ids.Chunk(1000))
                foreach (var c in await db.MemberAccounts.AsNoTracking().Where(a => trozo.Contains(a.Id)).ToListAsync(ct))
                    cuentas[c.Id] = c;
            var vistas = new HashSet<int>();
            foreach (var f in origen.Rows ?? [])
            {
                var cuenta = f.AccountId is { } id && cuentas.TryGetValue(id, out var c) ? c : null;
                string? motivo = cuenta switch
                {
                    null => M.CuentaInexistente,
                    { IsDeleted: true } => M.CuentaInexistente,
                    _ when cuenta.CreditLineId != run.CreditLineId => M.OtraLinea,
                    { Status: MemberAccountStatus.Closed } => M.CuentaCerrada,
                    _ when cuenta.Status is not (MemberAccountStatus.Active or MemberAccountStatus.Inactive) => M.CuentaCerrada,
                    _ when !alcanceLeido.IncluyeOficina(cuenta.BranchId) => M.FueraDeAlcance,
                    _ when !vistas.Add(cuenta.Id) => M.Repetida,
                    _ => null,
                };
                filas.Add((cuenta, f, motivo, null));
            }
        }
        else
        {
            var filtros = origen.Filters ?? new ContributionBulkFiltersInput();
            var consulta = db.MemberAccounts.AsNoTracking().Where(a => a.CreditLineId == run.CreditLineId && a.Nature == LineNature.Contribution && !a.IsDeleted
                && (a.Status == MemberAccountStatus.Active || a.Status == MemberAccountStatus.Inactive));
            if (filtros.Statuses is { Count: > 0 } estados) consulta = consulta.Where(a => estados.Contains(a.Status));
            if (filtros.BranchPublicIds is { Count: > 0 } agencias)
            {
                var oficinas = await db.Branches.AsNoTracking().Where(b => agencias.Contains(b.PublicId)).Select(b => b.Id).ToListAsync(ct);
                consulta = consulta.Where(a => oficinas.Contains(a.BranchId));
            }
            if (filtros.Channels is { Count: > 0 } || filtros.WithoutChannel)
            {
                var canales = filtros.Channels ?? [];
                var sinCanal = filtros.WithoutChannel;
                consulta = consulta.Where(a => (a.ContributionPaymentChannel != null && canales.Contains(a.ContributionPaymentChannel.Value))
                                               || (sinCanal && a.ContributionPaymentChannel == null));
            }
            if (filtros.OwnInstallment is true) consulta = consulta.Where(a => a.ContributionInstallmentAmount != null);
            if (filtros.OwnInstallment is false) consulta = consulta.Where(a => a.ContributionInstallmentAmount == null);
            foreach (var c in (await consulta.OrderBy(a => a.Id).ToListAsync(ct)).Where(a => alcanceLeido.IncluyeOficina(a.BranchId)))
                filas.Add((c, null, null, null));
        }

        var vivas = filas.Where(f => f.Cuenta is not null && f.Motivo is null).Select(f => f.Cuenta!).ToList();
        var condiciones = await CondicionesDeCuotaDeAportes.DeCuentasAsync(db, valores, vivas, desde, ct);
        var programadas = await ProgramadasEnOtrasAsync(run.Id, vivas.Select(c => c.Id).ToList(), ct);
        var filtrosDeMonto = run.Source == ContributionBulkSource.Filters ? origen.Filters : null;

        var lineas = new List<LineaDeCorridaCalculada>(filas.Count);
        foreach (var (cuenta, fila, motivoDeFila, _) in filas)
        {
            if (cuenta is null)
            {
                lineas.Add(new LineaDeCorridaCalculada(fila!.PersonId, null, null, null, fila.Row, null, null, null, null, null, null, null, null,
                    motivoDeFila ?? M.CuentaInexistente, null));
                continue;
            }
            var rige = condiciones.TryGetValue(cuenta.Id, out var cond) ? cond.Valor : null;
            if (filtrosDeMonto is { } fm && (fm.AmountFrom is { } min && (rige is null || rige < min) || fm.AmountTo is { } max && (rige is null || rige > max)))
                continue;
            LineaDeCorridaCalculada Linea(decimal? despues, RepaymentChannel? canal, decimal? rigeDespues, string? motivo, string? detalle) =>
                new(cuenta.HolderPersonId, cuenta.Id, cuenta.Number, cuenta.BranchId, fila?.Row, cuenta.ContributionInstallmentAmount,
                    cuenta.ContributionPaymentChannel, rige, despues, canal, rigeDespues, null, null, motivo, detalle);
            if (motivoDeFila is not null)
            {
                lineas.Add(Linea(cuenta.ContributionInstallmentAmount, cuenta.ContributionPaymentChannel, rige, motivoDeFila, null));
                continue;
            }
            if (programadas.TryGetValue(cuenta.Id, out var otra))
            {
                lineas.Add(Linea(cuenta.ContributionInstallmentAmount, cuenta.ContributionPaymentChannel, rige, M.EnOtraProgramada,
                    $"La corrida {otra} ya la cambia cuando llegue su mes."));
                continue;
            }
            // La fila del plano con su propia cuota la pone tal cual; sin ella, la acción de la corrida.
            var accionDeFila = fila?.Amount is not null ? ContributionInstallmentAction.SetAmount : accion;
            var nueva = ReglasDeCorridasDeAportes.Decidir(accionDeFila, cuenta.ContributionInstallmentAmount, cuenta.ContributionPaymentChannel,
                fila?.Amount ?? run.Amount, run.Percent, fila?.Channel ?? run.RepaymentChannel, version.InstallmentRoundingUnit, version.InstallmentRoundingMode);
            lineas.Add(Linea(nueva.Propia, nueva.Canal, nueva.Omision is null ? nueva.Propia ?? cuotaDeLaLinea : rige, nueva.Omision, null));
        }
        return Result.Success(new CalculoDeCorridaDeAportes(lineas, Huella(run, version.Id, lineas), cuotaDeLaLinea));
    }

    /// <summary>Las cuentas que ya están en otra corrida programada (por cuenta, el número de esa corrida).</summary>
    private async Task<Dictionary<int, string>> ProgramadasEnOtrasAsync(int runId, IReadOnlyList<int> cuentas, CancellationToken ct)
    {
        var resultado = new Dictionary<int, string>();
        foreach (var trozo in cuentas.Chunk(1000))
        {
            var filas = await (from l in db.ContributionBulkRunLines.AsNoTracking()
                               join r in db.ContributionBulkRuns.AsNoTracking() on l.RunId equals r.Id
                               where r.Status == ContributionBulkRunStatus.Scheduled && r.Id != runId && !r.IsDeleted && !l.IsDeleted
                                     && l.Status == ContributionBulkLineStatus.Included && l.MemberAccountId != null && trozo.Contains(l.MemberAccountId.Value)
                               select new { Cuenta = l.MemberAccountId!.Value, r.Number }).ToListAsync(ct);
            foreach (var f in filas) resultado.TryAdd(f.Cuenta, f.Number);
        }
        return resultado;
    }

    private async Task<Result<CalculoDeCorridaDeAportes>> CalcularAperturaAsync(ContributionBulkRun run, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var linea = await db.CreditLines.AsNoTracking().FirstAsync(l => l.Id == run.CreditLineId, ct);
        if (linea.Status != CreditLineStatus.Active) return Falla(ErroresDeCuentas.LineaNoAbre(linea.Code, linea.Status.ToString()));
        var version = await LectorDeLineasDeCaptacion.VigenteDeAportesAsync(db, linea.Id, hoy, null, ct);
        if (version is null) return Falla(ErroresDeCorridasDeAportes.LineaSinVersion(linea.Code, hoy));
        var deLaCuenta = await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct);
        var varias = await CuentasDeAportesPorAsociado.VariasAsync(parametros, hoy, ct);
        var cuotaDeLaLinea = (await CondicionesDeCuotaDeAportes.DeLaLineaAsync(db, valores, linea.Id, hoy, ct))?.Valor;

        if (run.FirstDueDate is not { } primerDescuento)
            return Falla(ErroresDeCorridasDeAportes.Datos("Diga la fecha del primer descuento de las cuentas nuevas.", "firstDueDate"));
        if (primerDescuento < hoy)
            return Falla(ErroresDeCorridasDeAportes.Datos($"La fecha del primer descuento no puede ser anterior a hoy ({hoy:dd/MM/yyyy}).", "firstDueDate"));
        if (!deLaCuenta && run.Amount is not null)
            return Falla(ErroresDeCorridasDeAportes.Datos(
                "La cooperativa toma la cuota de la línea («Aportes.OrigenDeLaCuota» en «DeLaLinea»): no se digita la cuota de cada cuenta.", "amount"));
        if (run.Amount is < 0m) return Falla(ErroresDeCorridasDeAportes.Datos("La cuota es cero o más (cero = la cuenta no cobra cuota).", "amount"));
        if (deLaCuenta && run.RepaymentChannel is null)
            return Falla(ErroresDeCorridasDeAportes.Datos("Elija el canal de pago de las cuentas nuevas.", "repaymentChannel"));
        if (run.RepaymentChannel is { } canal0 && !CuotaPropiaDeAportes.Canales.Contains(canal0))
            return Falla(ErroresDeCorridasDeAportes.Datos("El canal de pago de una cuenta de aportes es caja, nómina o pagaduría.", "repaymentChannel"));
        if (deLaCuenta && run.Amount is null && cuotaDeLaLinea is null)
            return Falla(ErroresDeCorridasDeAportes.Datos("La cuota de la línea depende del ingreso de cada asociado: diga la cuota de las cuentas nuevas.", "amount"));

        var alcanceLeido = await alcance.ObtenerAsync(ct);
        var origen = OrigenDeCorridaDeAportes.Leer(run.FiltersJson);
        var candidatos = new List<(int PersonId, FilaDeCorridaDeAportes? Fila)>();
        if (run.Source == ContributionBulkSource.File)
        {
            candidatos.AddRange((origen.Rows ?? []).Select(f => (f.PersonId, (FilaDeCorridaDeAportes?)f)));
        }
        else
        {
            var filtros = origen.Filters ?? new ContributionBulkFiltersInput();
            var consulta = db.Associates.AsNoTracking().Where(a => !a.IsDeleted && a.Status != null && a.Status.Trim().ToUpper() == "A");
            if (filtros.BranchPublicIds is { Count: > 0 } agencias)
            {
                var ids = await db.Branches.AsNoTracking().Where(b => agencias.Contains(b.PublicId)).Select(b => b.Id).ToListAsync(ct);
                consulta = consulta.Where(a => a.BranchId != null && ids.Contains(a.BranchId.Value));
            }
            if (filtros.DeductionTypes is { Count: > 0 } tipos)
            {
                var t = tipos.Select(x => x.Trim().ToUpperInvariant()).ToList();
                consulta = consulta.Where(a => a.DeductionType != null && t.Contains(a.DeductionType.Trim().ToUpper()));
            }
            if (filtros.DeductionPeriods is { Count: > 0 } periodos)
            {
                var p = periodos.Select(x => x.Trim().ToUpperInvariant()).ToList();
                consulta = consulta.Where(a => a.DeductionPeriod != null && p.Contains(a.DeductionPeriod.Trim().ToUpper()));
            }
            if (filtros.EmployerCompanyPublicIds is { Count: > 0 } empresas)
            {
                var ids = await db.EmployerCompanies.AsNoTracking().Where(e => empresas.Contains(e.PublicId)).Select(e => e.Id).ToListAsync(ct);
                consulta = consulta.Where(a => a.EmployerCompanyId != null && ids.Contains(a.EmployerCompanyId.Value));
            }
            candidatos.AddRange((await consulta.Select(a => a.PersonId).Distinct().ToListAsync(ct)).Order().Select(p => (p, (FilaDeCorridaDeAportes?)null)));
        }

        var personas = candidatos.Select(c => c.PersonId).Distinct().ToList();
        var contexto = await ContextoDeAperturaAsync(personas, ct);

        var lineas = new List<LineaDeCorridaCalculada>(candidatos.Count);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (personaId, fila) in candidatos)
        {
            contexto.Personas.TryGetValue(personaId, out var persona);
            contexto.Fichas.TryGetValue(personaId, out var ficha);
            var oficina = ficha.Oficina ?? run.OfficeId;
            var cuota = deLaCuenta ? fila?.Amount ?? run.Amount ?? cuotaDeLaLinea : null;
            var canal = fila?.Channel ?? run.RepaymentChannel;
            var fecha = fila?.FirstDueDate ?? primerDescuento;
            LineaDeCorridaCalculada Linea(string? motivo, string? detalle, string? numero = null) =>
                new(personaId, null, numero, oficina, fila?.Row, null, null, null, cuota, canal, cuota ?? cuotaDeLaLinea, fila?.Number, fecha, motivo, detalle);

            if (persona is null)
            {
                lineas.Add(Linea(M.NoAsociado, "La persona no existe."));
                continue;
            }
            var exclusion = ReglasDeCargoMasivo.Exclusion(new ReglasDeCargoMasivo.Asociado(persona.IsAssociate && ficha.Existe, ficha.Estado, ficha.Retiro,
                ficha.Reingreso, persona.IsDeceased, contexto.ConCaso.Contains(personaId), contexto.ConRetiro.Contains(personaId)), hoy);
            if (exclusion is not null)
            {
                lineas.Add(Linea(exclusion, null));
                continue;
            }
            var vivas = contexto.Cuentas.TryGetValue(personaId, out var cs) ? cs : [];
            var enLaLinea = vivas.Where(c => c.Linea == run.CreditLineId).ToList();
            if (run.Source == ContributionBulkSource.Filters && (varias ? enLaLinea.Count > 0 : vivas.Count > 0)) continue;
            if (!varias && vivas.Count > 0)
            {
                lineas.Add(Linea(M.YaTieneCuenta, $"Ya tiene la cuenta de aportes {vivas[0].Numero}."));
                continue;
            }
            string? numero = null;
            if (fila?.Number is { } elegido)
            {
                numero = CuentasDeAportesPorAsociado.Prefijo(linea.Code, CuentasDeAportesPorAsociado.UsuarioDe(persona)) + elegido;
                if (contexto.Numeros.Contains(numero))
                {
                    lineas.Add(Linea(M.NumeroEnUso, $"La cuenta {numero} ya existe.", numero));
                    continue;
                }
            }
            if (!vistos.Add($"{personaId}|{fila?.Number ?? (varias ? $"#{fila?.Row}" : string.Empty)}"))
            {
                lineas.Add(Linea(M.Repetida, null, numero));
                continue;
            }
            if (oficina is null)
            {
                lineas.Add(Linea(M.SinOficina, "El asociado no tiene oficina en su ficha: elija la oficina de la corrida."));
                continue;
            }
            if (!alcanceLeido.IncluyeOficina(oficina.Value))
            {
                lineas.Add(Linea(M.FueraDeAlcance, null, numero));
                continue;
            }
            if (LectorDeCuentas.DatosFaltantes(persona) is { Count: > 0 } faltan)
            {
                lineas.Add(Linea(M.SinDatos, $"Le falta: {string.Join(", ", faltan)}.", numero));
                continue;
            }
            lineas.Add(Linea(null, null, numero));
        }
        return Result.Success(new CalculoDeCorridaDeAportes(lineas, Huella(run, version.Id, lineas), cuotaDeLaLinea));
    }

    /// <summary>Lo de los asociados que se consulta de una vez para la apertura.</summary>
    private sealed record ContextoDeApertura(
        Dictionary<int, Person> Personas,
        Dictionary<int, FichaDeAsociado> Fichas,
        HashSet<int> ConCaso,
        HashSet<int> ConRetiro,
        Dictionary<int, List<(int Linea, string Numero)>> Cuentas,
        HashSet<string> Numeros);

    private readonly record struct FichaDeAsociado(bool Existe, int? Oficina, string? Estado, DateOnly? Retiro, DateOnly? Reingreso);

    private async Task<ContextoDeApertura> ContextoDeAperturaAsync(IReadOnlyList<int> personas, CancellationToken ct)
    {
        var p = new Dictionary<int, Person>();
        var f = new Dictionary<int, FichaDeAsociado>();
        var casos = new HashSet<int>();
        var retiros = new HashSet<int>();
        var cuentas = new Dictionary<int, List<(int, string)>>();
        var numeros = new HashSet<string>(StringComparer.Ordinal);
        var vivos = MembershipWithdrawal.Vivos.ToArray();
        foreach (var trozo in personas.Chunk(1000))
        {
            foreach (var x in await db.People.AsNoTracking().Where(x => trozo.Contains(x.Id) && !x.IsDeleted).ToListAsync(ct)) p[x.Id] = x;
            foreach (var a in await db.Associates.AsNoTracking().Where(a => trozo.Contains(a.PersonId) && !a.IsDeleted).OrderByDescending(a => a.Id)
                         .Select(a => new { a.PersonId, a.BranchId, a.Status, a.WithdrawalDate, a.RejoinDate }).ToListAsync(ct))
                f.TryAdd(a.PersonId, new FichaDeAsociado(true, a.BranchId, a.Status, a.WithdrawalDate, a.RejoinDate));
            casos.UnionWith(await db.DeceasedHolderCases.AsNoTracking()
                .Where(d => trozo.Contains(d.PersonId) && !d.IsDeleted && CasosVivos.Contains(d.Status)).Select(d => d.PersonId).ToListAsync(ct));
            retiros.UnionWith(await db.MembershipWithdrawals.AsNoTracking()
                .Where(w => trozo.Contains(w.PersonId) && !w.IsDeleted && vivos.Contains(w.Status)).Select(w => w.PersonId).ToListAsync(ct));
            foreach (var c in await db.MemberAccounts.AsNoTracking().IgnoreQueryFilters()
                         .Where(a => trozo.Contains(a.HolderPersonId) && a.Nature == LineNature.Contribution)
                         .Select(a => new { a.HolderPersonId, a.CreditLineId, a.Number, a.Status, a.IsDeleted }).ToListAsync(ct))
            {
                numeros.Add(c.Number);
                if (c.IsDeleted || c.Status == MemberAccountStatus.Closed) continue;
                if (!cuentas.TryGetValue(c.HolderPersonId, out var lista)) cuentas[c.HolderPersonId] = lista = [];
                lista.Add((c.CreditLineId, c.Number));
            }
        }
        return new ContextoDeApertura(p, f, casos, retiros, cuentas, numeros);
    }

    // --------------------------------------------------------------------------------------------- escribir la vista --

    /// <summary>Reemplaza las líneas del borrador por las del cálculo (las anteriores quedan de baja) y sella la vista previa.</summary>
    public async Task EscribirVistaAsync(ContributionBulkRun run, CalculoDeCorridaDeAportes calculo, DateTime ahora, CancellationToken ct)
    {
        foreach (var a in await db.ContributionBulkRunLines.Where(l => l.RunId == run.Id && !l.IsDeleted).ToListAsync(ct))
        {
            a.IsDeleted = true;
            a.DeletedAt = ahora;
        }
        foreach (var l in calculo.Lineas)
        {
            var fila = new ContributionBulkRunLine
            {
                RunId = run.Id, PersonId = l.PersonId, MemberAccountId = l.AccountId, AccountNumber = l.AccountNumber, BranchId = l.BranchId,
                SourceRow = l.SourceRow, BeforeAmount = l.BeforeAmount, BeforeChannel = l.BeforeChannel, EffectiveBefore = l.EffectiveBefore,
                AfterAmount = l.AfterAmount, AfterChannel = l.AfterChannel, EffectiveAfter = l.EffectiveAfter, RequestedNumber = l.RequestedNumber,
                FirstDueDate = l.FirstDueDate,
            };
            if (l.Reason is { } motivo) fila.Omitir(motivo, l.Detail);
            db.ContributionBulkRunLines.Add(fila);
        }
        run.SellarVistaPrevia(calculo.Huella, calculo.Lineas.Count, calculo.Incluidas, ahora);
    }

    /// <summary>Recuenta la corrida desde sus líneas.</summary>
    public async Task RecontarAsync(ContributionBulkRun run, CancellationToken ct)
    {
        var porEstado = await db.ContributionBulkRunLines.AsNoTracking().Where(l => l.RunId == run.Id && !l.IsDeleted)
            .GroupBy(l => l.Status).Select(g => new { g.Key, Cuantas = g.Count() }).ToListAsync(ct);
        int N(ContributionBulkLineStatus s) => porEstado.Where(x => x.Key == s).Sum(x => x.Cuantas);
        run.Recontar(porEstado.Sum(x => x.Cuantas), N(ContributionBulkLineStatus.Included), N(ContributionBulkLineStatus.Skipped),
            N(ContributionBulkLineStatus.Applied), N(ContributionBulkLineStatus.Failed), N(ContributionBulkLineStatus.Undone));
    }

    /// <summary>
    /// La huella de la corrida: sus datos y la decisión de cada cuenta o asociado, en orden. Cambia si una cuenta cambió de cuota o de canal, se cerró o
    /// se abrió otra, o si la versión de la línea cambió.
    /// </summary>
    public static string Huella(ContributionBulkRun run, int versionId, IReadOnlyList<LineaDeCorridaCalculada> lineas)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(inv, $"{run.Kind}|{run.CreditLineId}|{versionId}|{run.Source}|{run.Action}|{run.Amount:0.00}|{run.Percent:0.0000}|{run.RepaymentChannel}|")
            .Append(inv, $"{run.EffectiveFrom:yyyy-MM-dd}|{run.FirstDueDate:yyyy-MM-dd}|{run.OfficeId}\n");
        foreach (var l in lineas.OrderBy(l => l.PersonId).ThenBy(l => l.AccountId).ThenBy(l => l.SourceRow).ThenBy(l => l.RequestedNumber, StringComparer.Ordinal))
            sb.Append(inv, $"{l.PersonId}|{l.AccountId}|{l.SourceRow}|{l.Reason}|{l.BeforeAmount:0.00}|{l.BeforeChannel}|{l.AfterAmount:0.00}|{l.AfterChannel}|")
                .Append(inv, $"{l.EffectiveAfter:0.00}|{l.RequestedNumber}|{l.FirstDueDate:yyyy-MM-dd}|{l.BranchId}\n");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    // ---------------------------------------------------------------------------------------------------------- dto --

    public async Task<ContributionBulkRunDto> DtoAsync(ContributionBulkRun run, decimal? cuotaDeLaLinea, CancellationToken ct)
    {
        var linea = await db.CreditLines.AsNoTracking().Where(l => l.Id == run.CreditLineId).Select(l => new { l.PublicId, l.Code, l.Name }).FirstAsync(ct);
        var oficina = run.OfficeId is { } o
            ? await db.Branches.AsNoTracking().Where(b => b.Id == o).Select(b => new { b.PublicId, b.Name }).FirstOrDefaultAsync(ct)
            : null;
        var usuarios = new[] { (int?)run.PreparedByUserId, run.ConfirmedByUserId }.OfType<int>().Distinct().ToList();
        var nombres = await db.Users.AsNoTracking().Where(u => usuarios.Contains(u.Id)).Select(u => new { u.Id, u.Username }).ToListAsync(ct);
        string? Nombre(int? id) => id is { } i ? nombres.FirstOrDefault(n => n.Id == i)?.Username : null;
        var omitidas = await db.ContributionBulkRunLines.AsNoTracking()
            .Where(l => l.RunId == run.Id && !l.IsDeleted && (l.Status == ContributionBulkLineStatus.Skipped || l.Status == ContributionBulkLineStatus.Failed))
            .GroupBy(l => l.Reason).Select(g => new { Motivo = g.Key, Cuantas = g.Count() }).ToListAsync(ct);
        var origen = OrigenDeCorridaDeAportes.Leer(run.FiltersJson);
        var hoy = reloj.HoyLocal;
        if (cuotaDeLaLinea is null)
            cuotaDeLaLinea = (await CondicionesDeCuotaDeAportes.DeLaLineaAsync(db, valores, run.CreditLineId, run.EffectiveFrom ?? hoy, ct))?.Valor;
        return new ContributionBulkRunDto
        {
            PublicId = run.PublicId, Number = run.Number, Kind = run.Kind, Status = run.Status, CreditLinePublicId = linea.PublicId,
            CreditLineCode = linea.Code, CreditLineName = linea.Name, Source = run.Source, Filters = origen.Filters ?? new ContributionBulkFiltersInput(),
            FileRows = origen.Rows?.Count ?? 0, Action = run.Action, Amount = run.Amount, Percent = run.Percent, RepaymentChannel = run.RepaymentChannel,
            EffectiveFrom = run.EffectiveFrom,
            WillBeScheduled = run.Kind == ContributionBulkRunKind.InstallmentUpdate && run.EffectiveFrom is { } d && ReglasDeCorridasDeAportes.Programada(d, hoy),
            FirstDueDate = run.FirstDueDate, OfficePublicId = oficina?.PublicId, OfficeName = oficina?.Name, LineInstallment = cuotaDeLaLinea,
            Reason = run.Reason, PreviewSha256 = run.PreviewSha256, PreviewedAt = run.PreviewedAt, TotalLines = run.TotalLines,
            IncludedCount = run.IncludedCount, SkippedCount = run.SkippedCount, AppliedCount = run.AppliedCount, FailedCount = run.FailedCount,
            UndoneCount = run.UndoneCount,
            SkippedByReason = omitidas.Select(x => new ContributionBulkReasonCountDto(x.Motivo ?? string.Empty, x.Cuantas)).OrderByDescending(x => x.Count).ToList(),
            CanConfirm = run.EsBorrador && run.IncludedCount > 0 && run.PreviewSha256 is not null,
            CanUndo = run.Kind == ContributionBulkRunKind.InstallmentUpdate && run.Status == ContributionBulkRunStatus.Completed && run.AppliedCount > 0,
            PreparedByName = Nombre(run.PreparedByUserId), ConfirmedByName = Nombre(run.ConfirmedByUserId), ConfirmedAt = run.ConfirmedAt,
            CompletedAt = run.CompletedAt, DiscardReason = run.DiscardReason, DiscardedAt = run.DiscardedAt, UndoReason = run.UndoReason, UndoneAt = run.UndoneAt,
            CreatedAt = run.CreatedAt,
        };
    }

    private static Result<CalculoDeCorridaDeAportes> Falla(Error e) => Result.Failure<CalculoDeCorridaDeAportes>(e);

    private static Result<CalculoDeCorridaDeAportes> Falla(Domain.Lending.ProblemaDeCartera p) => Falla(ErroresDeCorridasDeAportes.De(p));
}
