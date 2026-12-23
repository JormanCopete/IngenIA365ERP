using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

// Escenarios de proyección (feature 042, P2): un escenario no es un presupuesto. Se arma, se calcula, se ajusta, se compara y uno se convierte en
// borrador (o en versión nueva del aprobado, con motivo). Todos exigen un usuario sin restricción de sucursal: la historia es de toda la empresa.

// ------------------------------------------------------------------------------------------------- crear --

/// <summary>Un escenario nuevo: con lo publicado y las reglas de la plantilla de la empresa, o como copia de otro del mismo año (sin sus valores).</summary>
public sealed record CreateBudgetScenarioCommand(int Year, string Name, Guid? CopyFrom) : IRequest<Result<ScenarioDto>>;

public sealed class CreateBudgetScenarioCommandValidator : AbstractValidator<CreateBudgetScenarioCommand>
{
    public CreateBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80).WithMessage("Póngale un nombre al escenario, de hasta 80 letras.");
    }
}

public sealed class CreateBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, SupuestosPublicados publicados, IDateTimeService clock, ICurrentUserService user,
    AccountingAuditEmitter audit, Reports.ConfiguracionDePresupuesto configuracion) : IRequestHandler<CreateBudgetScenarioCommand, Result<ScenarioDto>>
{
    /// <summary>Años de historia que se miran si no se dice otra cosa. Un año sin datos no cuenta.</summary>
    private const int AniosDeHistoria = 3;

    public async Task<Result<ScenarioDto>> Handle(CreateBudgetScenarioCommand request, CancellationToken ct)
    {
        if (await armado.SinAlcanceAsync(ct) is { } restringido) return Result.Failure<ScenarioDto>(restringido);
        if (await EscrituraDePresupuesto.EjercicioAsync(db, request.Year, ct) is null) return Result.Failure<ScenarioDto>(BudgetErrors.FiscalYearNotFound);
        var nombre = request.Name.Trim();
        if (await db.BudgetScenarios.AnyAsync(e => e.Year == request.Year && e.Name == nombre && !e.IsDeleted, ct)) return Result.Failure<ScenarioDto>(ScenarioErrors.NameTaken);

        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        BudgetScenario nuevo;
        int? origenId = null;
        if (request.CopyFrom is { } copia)
        {
            var origen = await db.BudgetScenarios.AsNoTracking().FirstOrDefaultAsync(e => e.PublicId == copia && e.Year == request.Year && !e.IsDeleted, ct);
            if (origen is null) return Result.Failure<ScenarioDto>(ScenarioErrors.NotFound);
            origenId = origen.Id;
            nuevo = new BudgetScenario
            {
                Year = request.Year, Name = nombre, Notes = origen.Notes, Detail = origen.Detail, HistoryFromYear = origen.HistoryFromYear, HistoryUntil = origen.HistoryUntil,
                ExcludedMonths = origen.ExcludedMonths, ExcludedVouchers = origen.ExcludedVouchers, RoundTo = origen.RoundTo, CreatedAt = ahora, CreatedBy = quien,
            };
            foreach (var a in await db.BudgetAssumptions.AsNoTracking().Where(a => a.ScenarioId == origenId && !a.IsDeleted).ToListAsync(ct))
                nuevo.Assumptions.Add(new BudgetAssumption { Kind = a.Kind, BaseValue = a.BaseValue, Value = a.Value, IsEstimated = a.IsEstimated, Source = a.Source, CreatedAt = ahora, CreatedBy = quien });
        }
        else
        {
            var finDelAnioBase = new DateOnly(request.Year - 1, 12, 31);
            var reglas = await configuracion.LeerAsync(ct);
            if (reglas.IsFailure) return Result.Failure<ScenarioDto>(reglas.Error);
            var hoy = clock.HoyLocal;
            var ultimoMesTerminado = new DateOnly(hoy.Year, hoy.Month, 1).AddDays(-1);
            nuevo = new BudgetScenario
            {
                Year = request.Year, Name = nombre, HistoryFromYear = request.Year - AniosDeHistoria,
                HistoryUntil = ultimoMesTerminado < finDelAnioBase ? ultimoMesTerminado : finDelAnioBase, RoundTo = reglas.Value.Redondeo, CreatedAt = ahora, CreatedBy = quien,
            };
            // Un escenario de un año todavía lejano no puede empezar su historia después de terminarla.
            if (nuevo.HistoryFromYear > nuevo.HistoryUntil.Year) nuevo.HistoryFromYear = nuevo.HistoryUntil.Year;
            foreach (var p in (await publicados.LeerAsync(request.Year, ct)).Where(p => p.Value is not null && (p.Kind == BudgetFactor.Ipc || p.BaseValue is > 0m)))
                nuevo.Assumptions.Add(new BudgetAssumption { Kind = p.Kind, BaseValue = p.BaseValue, Value = p.Value!.Value, Source = p.Source, CreatedAt = ahora, CreatedBy = quien });
        }
        foreach (var r in await db.BudgetRules.AsNoTracking().Where(r => r.ScenarioId == origenId && !r.IsDeleted).ToListAsync(ct)) nuevo.Rules.Add(EscrituraDeEscenario.Copiar(r, ahora, quien));

        db.BudgetScenarios.Add(nuevo);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Created", nameof(BudgetScenario), nuevo.PublicId, null, new { nuevo.Year, nuevo.Name, copyFrom = request.CopyFrom }, ct);
        return await armado.ArmarAsync(nuevo.PublicId, ct);
    }
}

// --------------------------------------------------------------------------------------------- configurar --

/// <summary>Guarda de dónde sale la historia, los supuestos y las reglas. No recalcula: los valores siguen siendo los del último cálculo.</summary>
public sealed record UpdateBudgetScenarioCommand(Guid Id, string? Revision, ScenarioInput Input) : IRequest<Result<ScenarioDto>>;

public sealed partial class UpdateBudgetScenarioCommandValidator : AbstractValidator<UpdateBudgetScenarioCommand>
{
    public UpdateBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.Input).NotNull();
        When(x => x.Input is not null, () =>
        {
            RuleFor(x => x.Input.Name).NotEmpty().MaximumLength(80).WithMessage("Póngale un nombre al escenario, de hasta 80 letras.");
            RuleFor(x => x.Input.Notes).MaximumLength(500);
            RuleFor(x => x.Input.Detail).IsInEnum();
            RuleFor(x => x.Input.HistoryFromYear).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year);
            RuleFor(x => x.Input).Must(i => i.HistoryUntil.Year >= i.HistoryFromYear).WithMessage("La historia termina antes de empezar: revise los años.");
            RuleFor(x => x.Input.RoundTo).Must(r => r is 1 or 1000).WithMessage("Los valores se redondean a pesos o a miles.");
            RuleForEach(x => x.Input.ExcludedMonths).Must(m => Mes().IsMatch(m)).WithMessage("Un mes excluido se escribe año-mes, por ejemplo 2026-03.");
            RuleFor(x => x.Input.ExcludedMonths).Must(m => m is null || m.Count <= 60).WithMessage("No se pueden excluir más de 60 meses.");
            RuleForEach(x => x.Input.ExcludedVouchers).Must(v => Comprobante().IsMatch(v)).WithMessage("Un comprobante excluido se escribe tipo-número, por ejemplo CG-15.");
            RuleFor(x => x.Input.ExcludedVouchers).Must(v => v is null || v.Count <= 80).WithMessage("No se pueden excluir más de 80 comprobantes.");
            RuleForEach(x => x.Input.Assumptions).ChildRules(a =>
            {
                a.RuleFor(x => x.Kind).IsInEnum().NotEqual(BudgetFactor.None);
                a.RuleFor(x => x.Source).MaximumLength(200);
                a.RuleFor(x => x.Value).InclusiveBetween(-50m, 1000m).When(x => x.Kind == BudgetFactor.Ipc).WithMessage("El IPC es una variación en porcentaje, por ejemplo 6.62.");
                a.RuleFor(x => x).Must(x => x.BaseValue > 0m && x.Value > 0m && x.Value < 1_000_000_000m && x.BaseValue < 1_000_000_000m).When(x => x.Kind != BudgetFactor.Ipc)
                    .WithMessage("Escriba el valor del año anterior y el del año nuevo, los dos mayores que cero.");
            });
            RuleForEach(x => x.Input.Rules).ChildRules(r =>
            {
                r.RuleFor(x => x.AccountPrefix).NotEmpty().Matches("^[0-9]{1,20}$").WithMessage("La cuenta de una regla es un código: clase, grupo o cuenta.");
                r.RuleFor(x => x.Method).IsInEnum();
                r.RuleFor(x => x.Factor).IsInEnum();
                r.RuleFor(x => x.Spread).IsInEnum();
                r.RuleFor(x => x.ExtraPercent).InclusiveBetween(-100m, 1000m).WithMessage("El porcentaje va entre -100 y 1000.");
                r.RuleFor(x => x.FromMonth).InclusiveBetween(1, MotorDeProyeccion.Meses);
                r.RuleFor(x => x.FixedAmount).NotNull().InclusiveBetween(0m, LineasDePresupuesto.TopeDeMonto).When(x => x.Method == MetodoDeProyeccion.Fixed).WithMessage("Escriba el valor fijo del año.");
                r.RuleFor(x => x.LastMonths).NotNull().InclusiveBetween(1, 60).When(x => x.Method == MetodoDeProyeccion.LastMonths).WithMessage("Diga cuántos meses se promedian, de 1 a 60.");
                r.RuleFor(x => x.SpreadPercents).Must(p => p is { Count: MotorDeProyeccion.Meses } && p.All(v => v >= 0m) && p.Sum() == 100m).When(x => x.Spread == RepartoMensual.Percent)
                    .WithMessage("El reparto por porcentajes necesita doce valores que sumen 100.");
                r.RuleFor(x => x.YearWeights).Must(w => w is null || (w.Count <= 20 && w.Values.All(v => v is >= 0m and <= 1000m))).WithMessage("Los pesos de los años van entre 0 y 1000.");
            });
        });
    }

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$")]
    private static partial Regex Mes();

    [GeneratedRegex(@"^[A-Za-z0-9]{1,6}-\d{1,12}$")]
    private static partial Regex Comprobante();
}

public sealed class UpdateBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<UpdateBudgetScenarioCommand, Result<ScenarioDto>>
{
    public async Task<Result<ScenarioDto>> Handle(UpdateBudgetScenarioCommand request, CancellationToken ct)
    {
        var leido = await armado.ParaEscribirAsync(request.Id, request.Revision, conLineas: false, ct);
        if (leido.IsFailure) return Result.Failure<ScenarioDto>(leido.Error);
        var (e, i) = (leido.Value, request.Input);
        var nombre = i.Name.Trim();
        if (await db.BudgetScenarios.AnyAsync(x => x.Year == e.Year && x.Name == nombre && x.Id != e.Id && !x.IsDeleted, ct)) return Result.Failure<ScenarioDto>(ScenarioErrors.NameTaken);
        if (i.HistoryUntil.Year >= e.Year) return Result.Failure<ScenarioDto>(ScenarioErrors.Invalid($"La historia para {e.Year} llega hasta diciembre de {e.Year - 1}."));

        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var supuestos = i.Assumptions ?? [];
        if (supuestos.Select(a => a.Kind).Distinct().Count() != supuestos.Count) return Result.Failure<ScenarioDto>(ScenarioErrors.Invalid("Un supuesto está dos veces."));
        var reglas = await ReglasAsync(i, ahora, quien, ct);
        if (reglas.IsFailure) return Result.Failure<ScenarioDto>(reglas.Error);

        e.Name = nombre;
        e.Notes = string.IsNullOrWhiteSpace(i.Notes) ? null : i.Notes.Trim();
        e.Detail = i.Detail;
        e.HistoryFromYear = i.HistoryFromYear;
        e.HistoryUntil = new DateOnly(i.HistoryUntil.Year, i.HistoryUntil.Month, 1).AddMonths(1).AddDays(-1);
        e.ExcludedMonths = string.Join(';', (i.ExcludedMonths ?? []).Distinct().Order(StringComparer.Ordinal));
        e.ExcludedVouchers = string.Join(';', (i.ExcludedVouchers ?? []).Select(v => v.ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal));
        e.RoundTo = i.RoundTo;
        var comprobantes = await EscrituraDeEscenario.ComprobantesAsync(db, ArmadoDeEscenario.Partes(e.ExcludedVouchers), ct);
        if (comprobantes.IsFailure) return Result.Failure<ScenarioDto>(comprobantes.Error);

        // Los supuestos y las reglas se reemplazan enteros: son pocos y se editan juntos.
        foreach (var viejo in e.Assumptions.Cast<AuditableEntity>().Concat(e.Rules).ToList()) EscrituraDeEscenario.Retirar(viejo, ahora, quien);
        foreach (var a in supuestos)
            db.BudgetAssumptions.Add(new BudgetAssumption
            {
                ScenarioId = e.Id, Kind = a.Kind, BaseValue = a.Kind == BudgetFactor.Ipc ? null : a.BaseValue, Value = a.Value, IsEstimated = a.IsEstimated,
                Source = string.IsNullOrWhiteSpace(a.Source) ? null : a.Source.Trim(), CreatedAt = ahora, CreatedBy = quien,
            });
        foreach (var r in reglas.Value) { r.ScenarioId = e.Id; db.BudgetRules.Add(r); }
        EscrituraDeEscenario.Tocar(e, ahora, quien);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Configured", nameof(BudgetScenario), e.PublicId, null,
            new { e.Year, e.Name, assumptions = supuestos.Select(a => new { kind = a.Kind.ToString(), a.BaseValue, a.Value, a.IsEstimated, a.Source }), rules = reglas.Value.Count }, ct);
        return await armado.ArmarAsync(e.PublicId, ct);
    }

    private async Task<Result<List<BudgetRule>>> ReglasAsync(ScenarioInput i, DateTime ahora, string quien, CancellationToken ct)
    {
        Result<List<BudgetRule>> No(string detalle) => Result.Failure<List<BudgetRule>>(ScenarioErrors.Invalid(detalle));
        var sucursales = await db.Branches.AsNoTracking().Where(b => !b.IsDeleted).ToDictionaryAsync(b => b.PublicId, b => b.Id, ct);
        var centros = await db.CostCenters.AsNoTracking().Where(c => !c.IsDeleted).ToDictionaryAsync(c => c.PublicId, c => c.Id, ct);
        var plan = await JerarquiaDelPlan.CargarAsync(db, ct);
        var reglas = new List<BudgetRule>();
        foreach (var r in i.Rules ?? [])
        {
            var prefijo = r.AccountPrefix.Trim();
            if (!plan.Cuentas.Any(c => c.Code.StartsWith(prefijo, StringComparison.Ordinal))) return No($"Ninguna cuenta del plan empieza por {prefijo}.");
            if (r.Method == MetodoDeProyeccion.Fixed && plan.PorCodigo(prefijo) is not { IsMovement: true, IsActive: true })
                return No($"Un valor fijo va en una cuenta de movimiento activa, y {prefijo} no lo es.");
            if ((r.BranchPublicId is not null && i.Detail == BudgetDetail.Company) || (r.CostCenterPublicId is not null && i.Detail != BudgetDetail.BranchAndCenter))
                return No($"La regla de {prefijo} dice una sucursal o un centro: elija ese detalle para el escenario.");
            int? sucursal = null, centro = null;
            if (r.BranchPublicId is { } s) { if (!sucursales.TryGetValue(s, out var id)) return Result.Failure<List<BudgetRule>>(BudgetErrors.BranchNotFound); sucursal = id; }
            if (r.CostCenterPublicId is { } c) { if (!centros.TryGetValue(c, out var id)) return Result.Failure<List<BudgetRule>>(BudgetErrors.CostCenterNotFound); centro = id; }
            var fijo = r.Method == MetodoDeProyeccion.Fixed;
            reglas.Add(new BudgetRule
            {
                AccountPrefix = prefijo, BranchId = sucursal, CostCenterId = centro, Method = r.Method,
                // A un valor fijo no se le suma nada: es lo que se escribió.
                Factor = fijo ? BudgetFactor.None : r.Factor, ExtraPercent = fijo ? 0m : r.ExtraPercent, FromMonth = fijo ? (byte)1 : (byte)r.FromMonth, Spread = r.Spread,
                SpreadPercents = r.Spread == RepartoMensual.Percent ? r.SpreadPercents!.ToArray() : null, FixedAmount = fijo ? r.FixedAmount : null,
                LastMonths = r.Method == MetodoDeProyeccion.LastMonths ? (byte)r.LastMonths!.Value : null,
                YearWeights = r.Method == MetodoDeProyeccion.MultiYearAverage ? ArmadoDeEscenario.Pesos(r.YearWeights) : string.Empty, CreatedAt = ahora, CreatedBy = quien,
            });
        }
        return SeleccionDeRegla.Repetido(reglas.Select(ArmadoDeEscenario.Alcance)) is { } repetido
            ? No($"Hay dos reglas para {repetido.Prefijo} con la misma sucursal y centro: deje una sola.")
            : Result.Success(reglas);
    }
}

// ----------------------------------------------------------------------------------------------- calcular --

/// <summary>Calcula todas las cuentas del escenario. Los ajustes manuales se conservan salvo que se pida quitarlos.</summary>
public sealed record CalculateBudgetScenarioCommand(Guid Id, string? Revision, bool DiscardManual) : IRequest<Result<ScenarioDto>>;

public sealed class CalculateBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<CalculateBudgetScenarioCommand, Result<ScenarioDto>>
{
    public async Task<Result<ScenarioDto>> Handle(CalculateBudgetScenarioCommand request, CancellationToken ct)
    {
        var leido = await armado.ParaEscribirAsync(request.Id, request.Revision, conLineas: true, ct);
        if (leido.IsFailure) return Result.Failure<ScenarioDto>(leido.Error);
        var e = leido.Value;
        if (e.Rules.Count == 0) return Result.Failure<ScenarioDto>(ScenarioErrors.WithoutRules);
        var supuestos = e.Assumptions.ToDictionary(a => a.Kind);
        if (e.Rules.Select(r => r.Factor).FirstOrDefault(f => f != BudgetFactor.None && !supuestos.ContainsKey(f)) is var falta && falta != BudgetFactor.None)
            return Result.Failure<ScenarioDto>(ScenarioErrors.AssumptionMissing(NombresDeProyeccion.De(falta)));
        var comprobantes = await EscrituraDeEscenario.ComprobantesAsync(db, ArmadoDeEscenario.Partes(e.ExcludedVouchers), ct);
        if (comprobantes.IsFailure) return Result.Failure<ScenarioDto>(comprobantes.Error);

        var plan = await JerarquiaDelPlan.CargarAsync(db, ct);
        var historia = await HistoriaParaProyectar.LeerAsync(db, plan, new PedidoDeHistoria(e.HistoryFromYear, e.HistoryUntil, e.Detail)
        {
            MesesExcluidos = ArmadoDeEscenario.Partes(e.ExcludedMonths).Select(m => (int.Parse(m[..4], CultureInfo.InvariantCulture), int.Parse(m[5..], CultureInfo.InvariantCulture))).ToHashSet(),
            ComprobantesExcluidos = comprobantes.Value,
        }, ct);

        var sinRegla = new List<string>();
        var calculadas = new Dictionary<ClaveDeProyeccion, (ResultadoDeProyeccion Resultado, string Explicacion)>();
        // Un valor fijo es uno solo para lo que dice su regla: no se repite en cada sucursal que tenga historia.
        var fijas = e.Rules.Where(r => r.Method == MetodoDeProyeccion.Fixed).Select(r => new ClaveDeProyeccion(plan.PorCodigo(r.AccountPrefix)?.Id ?? 0, r.BranchId, r.CostCenterId)).ToHashSet();
        foreach (var clave in historia.Keys.Union(fijas))
        {
            if (plan.PorId(clave.Cuenta) is not { IsMovement: true, IsActive: true } cuenta) continue;
            var regla = SeleccionDeRegla.Para(e.Rules, ArmadoDeEscenario.Alcance, cuenta.Code, clave.Sucursal, clave.Centro);
            if (regla is null)
            {
                if (HistoriaParaProyectar.EsDeResultado(cuenta.Code)) sinRegla.Add(cuenta.Code);
                continue;
            }
            if (regla.Method == MetodoDeProyeccion.Fixed && !fijas.Contains(clave)) continue;
            var suya = historia.GetValueOrDefault(clave);
            var aumento = (regla.Factor == BudgetFactor.None ? 0m : supuestos[regla.Factor].Increase) + regla.ExtraPercent / 100m;
            var r = MotorDeProyeccion.Proyectar(e.Year, suya?.Anios ?? [], new ReglaDeProyeccion(regla.Method, new AumentoDeProyeccion(aumento, regla.FromMonth), regla.Spread,
                regla.FixedAmount, regla.LastMonths, regla.YearWeights.Length == 0 ? null : ArmadoDeEscenario.Pesos(regla.YearWeights), regla.SpreadPercents, e.RoundTo));
            if (r.Total == 0m && !r.PorRevisar) continue;
            calculadas[clave] = (r, Explicar(regla, supuestos.GetValueOrDefault(regla.Factor), aumento, suya, r));
        }

        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var existentes = e.Lines.ToDictionary(l => new ClaveDeProyeccion(l.AccountId, l.BranchId, l.CostCenterId));
        foreach (var (clave, linea) in existentes)
        {
            if (request.DiscardManual) linea.Manual = null;
            if (calculadas.ContainsKey(clave)) continue;
            if (linea.Manual is null) { EscrituraDeEscenario.Retirar(linea, ahora, quien); continue; }
            // Lo escrito a mano no se pierde porque la regla ya no la alcance.
            Poner(linea, new decimal[MotorDeProyeccion.Meses], 0m, false, "Escrito a mano: hoy ninguna regla la calcula.");
        }
        foreach (var (clave, (r, explicacion)) in calculadas)
        {
            if (!existentes.TryGetValue(clave, out var linea))
            {
                linea = new BudgetScenarioLine { ScenarioId = e.Id, AccountId = clave.Cuenta, BranchId = clave.Sucursal, CostCenterId = clave.Centro, CreatedAt = ahora, CreatedBy = quien };
                db.BudgetScenarioLines.Add(linea);
            }
            Poner(linea, [.. r.Meses], Math.Round(r.BaseAnual, 2, MidpointRounding.AwayFromZero), r.PorRevisar, explicacion);
        }
        e.CalculatedAt = ahora;
        EscrituraDeEscenario.Tocar(e, ahora, quien);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Calculated", nameof(BudgetScenario), e.PublicId, null,
            new { e.Year, e.Name, lines = calculadas.Count, pending = calculadas.Values.Count(c => c.Resultado.PorRevisar), total = calculadas.Values.Sum(c => c.Resultado.Total), request.DiscardManual }, ct);
        return await armado.ArmarAsync(e.PublicId, ct, sinRegla.Distinct().Order(StringComparer.Ordinal).ToList());

        void Poner(BudgetScenarioLine l, decimal[] meses, decimal baseAnual, bool porRevisar, string explicacion)
        {
            (l.Calculated, l.BaseAmount, l.NeedsReview, l.Explanation) = (meses, baseAnual, porRevisar, explicacion);
            if (l.Id != 0) (l.UpdatedAt, l.UpdatedBy) = (ahora, quien);
        }
    }

    private static string Explicar(BudgetRule regla, BudgetAssumption? supuesto, decimal aumento, HistoriaDeCuenta? historia, ResultadoDeProyeccion r)
    {
        var partes = new List<string> { $"Regla {regla.AccountPrefix}: {NombresDeProyeccion.De(regla.Method)}" };
        if (regla.Method == MetodoDeProyeccion.Fixed) partes.Add($"{regla.FixedAmount:N0}");
        else
        {
            partes.Add($"base {r.BaseAnual:N0} ({string.Join(", ", r.AniosUsados)}; {r.MesesUsados} meses{(historia is { Fuentes.Count: > 0 } ? $"; {string.Join(" y ", historia.Fuentes)}" : string.Empty)})");
            var de = regla.Factor == BudgetFactor.None ? string.Empty
                : $" ({NombresDeProyeccion.De(regla.Factor)}{(supuesto?.IsEstimated == true ? " estimado" : string.Empty)}{(regla.ExtraPercent == 0m ? string.Empty : $" {(regla.ExtraPercent > 0m ? "+" : "−")} {Math.Abs(regla.ExtraPercent):0.##} puntos")})";
            if (aumento != 0m) partes.Add($"aumento {aumento * 100m:0.##} %{de}{(regla.FromMonth > 1 ? $" desde el mes {regla.FromMonth}" : string.Empty)}");
        }
        partes.AddRange(r.Notas);
        partes.AddRange(historia?.Notas ?? []);
        var texto = string.Join(" · ", partes);
        return texto.Length <= 1000 ? texto : texto[..999] + "…";
    }
}

// ------------------------------------------------------------------------------------------------ ajustar --

/// <summary>Escribe a mano los meses de unas líneas, o las devuelve a lo calculado.</summary>
public sealed record AdjustBudgetScenarioCommand(Guid Id, string? Revision, IReadOnlyList<ScenarioAdjustment> Changes) : IRequest<Result<ScenarioDto>>;

public sealed class AdjustBudgetScenarioCommandValidator : AbstractValidator<AdjustBudgetScenarioCommand>
{
    public AdjustBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.Changes).NotEmpty().WithMessage("No hay ajustes que guardar.");
        RuleForEach(x => x.Changes).Must(c => c.Amounts is null || (c.Amounts.Count == MotorDeProyeccion.Meses
                && c.Amounts.All(a => a >= 0m && a <= LineasDePresupuesto.TopeDeMonto && LineasDePresupuesto.EsEnPesos(a))))
            .WithMessage("Un ajuste son doce valores en pesos enteros, sin negativos.");
    }
}

public sealed class AdjustBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<AdjustBudgetScenarioCommand, Result<ScenarioDto>>
{
    public async Task<Result<ScenarioDto>> Handle(AdjustBudgetScenarioCommand request, CancellationToken ct)
    {
        var leido = await armado.ParaEscribirAsync(request.Id, request.Revision, conLineas: true, ct);
        if (leido.IsFailure) return Result.Failure<ScenarioDto>(leido.Error);
        var e = leido.Value;
        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var lineas = e.Lines.ToDictionary(l => l.PublicId);
        if (request.Changes.Any(c => !lineas.ContainsKey(c.LinePublicId))) return Result.Failure<ScenarioDto>(ScenarioErrors.LineNotFound);
        foreach (var c in request.Changes)
        {
            var l = lineas[c.LinePublicId];
            l.Manual = c.Amounts?.ToArray();
            (l.UpdatedAt, l.UpdatedBy) = (ahora, quien);
        }
        EscrituraDeEscenario.Tocar(e, ahora, quien);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Adjusted", nameof(BudgetScenario), e.PublicId, null, new { e.Year, e.Name, lines = request.Changes.Count }, ct);
        return await armado.ArmarAsync(e.PublicId, ct);
    }
}

// ----------------------------------------------------------------------------------------------- eliminar --

public sealed record DeleteBudgetScenarioCommand(Guid Id, string? Revision) : IRequest<Result>;

public sealed class DeleteBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<DeleteBudgetScenarioCommand, Result>
{
    public async Task<Result> Handle(DeleteBudgetScenarioCommand request, CancellationToken ct)
    {
        var leido = await armado.ParaEscribirAsync(request.Id, request.Revision, conLineas: false, ct);
        if (leido.IsFailure) return Result.Failure(leido.Error);
        EscrituraDeEscenario.Retirar(leido.Value, clock.UtcNow, user.UserName ?? "system");
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Deleted", nameof(BudgetScenario), leido.Value.PublicId, new { leido.Value.Year, leido.Value.Name }, null, ct);
        return Result.Success();
    }
}

// ---------------------------------------------------------------------------------------------- convertir --

/// <summary>
/// Pasa el escenario al presupuesto con las reglas de siempre: en un borrador escribe en su sitio; en un aprobado exige motivo y crea versión. Lo que está
/// por revisar no pasa. <see cref="ReplaceAll"/> retira lo que no esté en el escenario; sin él queda como estaba.
/// </summary>
public sealed record ConvertBudgetScenarioCommand(Guid Id, string? Revision, string? BudgetRevision, bool ReplaceAll, string? Reason) : IRequest<Result<BudgetDto>>;

public sealed class ConvertBudgetScenarioCommandValidator : AbstractValidator<ConvertBudgetScenarioCommand>
{
    public ConvertBudgetScenarioCommandValidator()
    {
        RuleFor(x => x.BudgetRevision).NotEmpty().WithMessage("Falta la revisión del presupuesto que se leyó: actualice la pantalla.");
        RuleFor(x => x.Reason).MaximumLength(200);
    }
}

public sealed class ConvertBudgetScenarioCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit,
    GuardaDelPresupuesto guarda)
    : IRequestHandler<ConvertBudgetScenarioCommand, Result<BudgetDto>>
{
    public async Task<Result<BudgetDto>> Handle(ConvertBudgetScenarioCommand request, CancellationToken ct)
    {
        var leido = await armado.ParaEscribirAsync(request.Id, request.Revision, conLineas: true, ct);
        if (leido.IsFailure) return Result.Failure<BudgetDto>(leido.Error);
        var e = leido.Value;
        var pasan = e.Lines.Where(l => !l.Pending).ToList();
        if (pasan.Count == 0) return Result.Failure<BudgetDto>(ScenarioErrors.NotCalculated);
        if (pasan.Any(l => l.Current.Any(v => v > LineasDePresupuesto.TopeDeMonto))) return Result.Failure<BudgetDto>(BudgetErrors.AmountTooLarge);

        var ejercicio = await EscrituraDePresupuesto.EjercicioAsync(db, e.Year, ct);
        if (ejercicio is null) return Result.Failure<BudgetDto>(BudgetErrors.FiscalYearNotFound);
        var vigente = await ArmadoDePresupuesto.VigenteAsync(db, ejercicio.Id, ct);
        if (EscrituraDePresupuesto.Cambiado(vigente, request.BudgetRevision) is { } cambiado) return Result.Failure<BudgetDto>(cambiado);
        // Una cuenta pudo inactivarse después del cálculo.
        var ids = pasan.Select(l => l.AccountId).Distinct().ToList();
        var inactiva = await db.ChartOfAccounts.AsNoTracking().Where(a => ids.Contains(a.Id) && (!a.IsActive || !a.IsMovement || a.IsDeleted)).OrderBy(a => a.Code).Select(a => a.Code).FirstOrDefaultAsync(ct);
        if (inactiva is not null) return Result.Failure<BudgetDto>(BudgetErrors.AccountNotMovement(inactiva));

        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var nuevas = pasan.SelectMany(l => l.Current.Select((valor, mes) => (l, valor, mes))).Where(x => x.valor != 0m).Select(x =>
        {
            var linea = LineasDePresupuesto.Nueva(x.l.AccountId, x.l.BranchId, x.l.CostCenterId, (byte)(x.mes + 1), x.valor, ahora, quien, BudgetLineOrigin.Projection);
            linea.ScenarioLineId = x.l.Id;
            return linea;
        }).ToList();

        var claves = pasan.Select(l => (l.AccountId, l.BranchId, l.CostCenterId)).ToHashSet();
        var retirar = vigente?.Lineas.Where(l => request.ReplaceAll || claves.Contains((l.AccountId, l.BranchId, l.CostCenterId))).ToList() ?? [];
        var permiso = await guarda.RevisarAsync(vigente, retirar, nuevas, ct);
        if (permiso.IsFailure) return Result.Failure<BudgetDto>(permiso.Error);
        Budget destino;
        if (vigente is null)
        {
            destino = EscrituraDePresupuesto.NuevaVersion(ejercicio, 1, BudgetStatus.Draft, null, nuevas, ahora, quien);
            db.Budgets.Add(destino);
        }
        else
        {
            var r = EscrituraDePresupuesto.Aplicar(db, ejercicio, vigente, vigente.Lineas.Except(retirar).ToList(), retirar, nuevas, request.Reason, permitirVersionar: true, ahora, quien, comoBorrador: permiso.Value);
            if (r.IsFailure) return Result.Failure<BudgetDto>(r.Error);
            destino = r.Value;
        }
        (e.ConvertedAt, e.ConvertedBy) = (ahora, quien);
        EscrituraDeEscenario.Tocar(e, ahora, quien);
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.Converted", nameof(BudgetScenario), e.PublicId, null,
            new { e.Year, e.Name, version = destino.Version, status = destino.Status.ToString(), request.ReplaceAll, reason = destino.ChangeReason, lines = pasan.Count, pending = e.Lines.Count - pasan.Count }, ct);
        return await ArmadoDePresupuesto.ArmarAsync(db, e.Year, null, AlcanceDeSucursales.SinRestriccion, ct);
    }
}

// ---------------------------------------------------------------------------------------------- plantilla --

/// <summary>Deja las reglas de un escenario como plantilla de la empresa: con ellas empieza el siguiente escenario nuevo.</summary>
public sealed record SaveBudgetRuleTemplateCommand(Guid ScenarioId) : IRequest<Result>;

public sealed class SaveBudgetRuleTemplateCommandHandler(IApplicationDbContext db, ArmadoDeEscenario armado, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<SaveBudgetRuleTemplateCommand, Result>
{
    public async Task<Result> Handle(SaveBudgetRuleTemplateCommand request, CancellationToken ct)
    {
        if (await armado.SinAlcanceAsync(ct) is { } restringido) return Result.Failure(restringido);
        var e = await db.BudgetScenarios.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == request.ScenarioId && !x.IsDeleted, ct);
        if (e is null) return Result.Failure(ScenarioErrors.NotFound);
        var reglas = await db.BudgetRules.AsNoTracking().Where(r => r.ScenarioId == e.Id && !r.IsDeleted).ToListAsync(ct);
        if (reglas.Count == 0) return Result.Failure(ScenarioErrors.WithoutRules);
        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        foreach (var vieja in await db.BudgetRules.Where(r => r.ScenarioId == null && !r.IsDeleted).ToListAsync(ct)) EscrituraDeEscenario.Retirar(vieja, ahora, quien);
        db.BudgetRules.AddRange(reglas.Select(r => EscrituraDeEscenario.Copiar(r, ahora, quien)));
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetScenario.TemplateSaved", nameof(BudgetScenario), e.PublicId, null, new { e.Year, e.Name, rules = reglas.Count }, ct);
        return Result.Success();
    }
}

internal static class EscrituraDeEscenario
{
    public static void Tocar(BudgetScenario e, DateTime ahora, string quien)
    {
        e.Revision++;
        (e.UpdatedAt, e.UpdatedBy) = (ahora, quien);
    }

    public static void Retirar(AuditableEntity x, DateTime ahora, string quien) => (x.IsDeleted, x.DeletedAt, x.DeletedBy) = (true, ahora, quien);

    public static BudgetRule Copiar(BudgetRule r, DateTime ahora, string quien) => new()
    {
        AccountPrefix = r.AccountPrefix, BranchId = r.BranchId, CostCenterId = r.CostCenterId, Method = r.Method, Factor = r.Factor, ExtraPercent = r.ExtraPercent, FromMonth = r.FromMonth,
        Spread = r.Spread, SpreadPercents = r.SpreadPercents, FixedAmount = r.FixedAmount, LastMonths = r.LastMonths, YearWeights = r.YearWeights, CreatedAt = ahora, CreatedBy = quien,
    };

    /// <summary>Los comprobantes contabilizados que se escribieron como tipo-número; el primero que no exista se dice.</summary>
    public static async Task<Result<IReadOnlyList<long>>> ComprobantesAsync(IApplicationDbContext db, IReadOnlyList<string> escritos, CancellationToken ct)
    {
        if (escritos.Count == 0) return Result.Success<IReadOnlyList<long>>([]);
        var partes = escritos.Select(x => x.Split('-')).Select(p => (Tipo: p[0], Numero: long.Parse(p[1], CultureInfo.InvariantCulture))).ToList();
        var tipos = partes.Select(p => p.Tipo).Distinct().ToList();
        var numeros = partes.Select(p => (long?)p.Numero).Distinct().ToList();
        var hallados = await db.AccountingDocuments.AsNoTracking().Where(d => !d.IsDeleted && d.Status != DocumentStatus.Draft && numeros.Contains(d.Number) && tipos.Contains(d.VoucherType!.Code))
            .Select(d => new { d.Id, d.VoucherType!.Code, d.Number }).ToListAsync(ct);
        var faltan = partes.Where(p => !hallados.Any(h => h.Code == p.Tipo && h.Number == p.Numero)).Select(p => $"{p.Tipo}-{p.Numero}").ToList();
        return faltan.Count > 0
            ? Result.Failure<IReadOnlyList<long>>(ScenarioErrors.Invalid($"No hay un comprobante contabilizado {string.Join(", ", faltan)}."))
            : Result.Success<IReadOnlyList<long>>(hallados.Where(h => partes.Contains((h.Code, h.Number!.Value))).Select(h => h.Id).ToList());
    }
}
