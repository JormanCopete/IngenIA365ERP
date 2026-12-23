using FluentValidation;
using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;
using C = IngenIA365ERP.Application.Accounting.Budgets.PlantillaDePresupuesto.C;

namespace IngenIA365ERP.Application.Accounting.Budgets;

/// <summary>
/// <c>POST /api/accounting/budgets/plano/import?mode=review|apply</c> (feature 042): el presupuesto de un año desde un archivo. <c>review</c> no guarda
/// y dice qué cambia; <c>apply</c> vuelve a validar y guarda todo o nada. Con <see cref="ReplaceAll"/> lo que no viene en el archivo se retira; sin él
/// queda como estaba. <see cref="Revision"/> es la que se revisó: si alguien guardó entretanto, no se carga.
/// </summary>
public sealed record ImportBudgetCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, int Year, bool ReplaceAll, string? Revision, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportBudgetCommandValidator : AbstractValidator<ImportBudgetCommand>
{
    public ImportBudgetCommandValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(DateTime.UnixEpoch.Year, DateTime.MaxValue.Year).WithMessage("Elija el año del presupuesto.");
        RuleFor(x => x.Reason).MaximumLength(200);
        RuleFor(x => x.Revision).NotEmpty().When(x => x.Mode == ModoDeImportacion.Apply).WithMessage("Revise el archivo antes de cargarlo.");
    }
}

public sealed class ImportBudgetCommandHandler(IApplicationDbContext db, EjecutorDeImportacion ejecutor, IUserBranchScope alcance, IDateTimeService clock,
    ICurrentUserService user, AccountingAuditEmitter audit, FollowUp.GuardaDelPresupuesto guarda) : IRequestHandler<ImportBudgetCommand, Result<ImportResultDto>>
{
    /// <summary>Lo propio de esta plantilla en <c>extra</c>.</summary>
    public const string ExtraLineas = "lines", ExtraAntes = "totalBefore", ExtraDespues = "totalAfter", ExtraRevision = "revision", ExtraCruzadas = "overlappedAccounts";

    public const string SinCambios = "Accounting.Budget.FileWithoutChanges";
    public const string MesesYTotal = "Accounting.Budget.MonthsOrTotal";
    public const string SinEstacionalidad = "Accounting.Budget.NoSeasonality";
    private const string ColumnaArchivo = "archivo";
    private const int AniosDeHistoria = 3;

    private static bool EsHistorica(string? distribucion) => distribucion is not null && distribucion.Trim().ToLowerInvariant() is "historica" or "histórica";

    private readonly record struct ClaveDeLinea(int Cuenta, int? Sucursal, int? Centro);

    private sealed record Leida(FilaDeImportacion Fila, ClaveDeLinea Clave, IReadOnlyList<decimal> Meses, string? Cuenta, string? Sucursal, string? Centro);

    public Task<Result<ImportResultDto>> Handle(ImportBudgetCommand request, CancellationToken ct)
    {
        Budget? destino = null;
        return ejecutor.EjecutarAsync(PlantillaDePresupuesto.Definicion, request,
            async (ctx, c) => destino = await ProcesarAsync(request, ctx, c), ct,
            despuesDeGuardar: (ctx, c) => destino is null
                ? Task.CompletedTask
                : audit.EmitAsync("Accounting.Budget.Imported", nameof(Budget), destino.PublicId, new { total = ctx.Extra[ExtraAntes] },
                    new
                    {
                        request.Year, version = destino.Version, status = destino.Status.ToString(), reason = destino.ChangeReason, replaceAll = request.ReplaceAll,
                        file = request.File.NombreArchivo, sha256 = request.File.Sha256, total = ctx.Extra[ExtraDespues],
                    }, c));
    }

    private async Task<Budget?> ProcesarAsync(ImportBudgetCommand request, ContextoDeImportacion ctx, CancellationToken ct)
    {
        var ejercicio = await EscrituraDePresupuesto.EjercicioAsync(db, request.Year, ct);
        if (ejercicio is null)
        {
            ctx.ErrorSinFila(null, "año", BudgetErrors.FiscalYearNotFound.Code, BudgetErrors.FiscalYearNotFound.Message);
            return null;
        }
        if (ctx.Datos.Filas.Count == 0)
        {
            ctx.ErrorSinFila(null, ColumnaArchivo, ArchivosTabulares.Vacio.Code, "El archivo no trae ninguna fila.");
            return null;
        }

        var vigente = await ArmadoDePresupuesto.VigenteAsync(db, ejercicio.Id, ct);
        ctx.Extra[ExtraRevision] = RevisionDePresupuesto.De(vigente?.Presupuesto);
        if (ctx.Modo == ModoDeImportacion.Apply && EscrituraDePresupuesto.Cambiado(vigente, request.Revision) is { } cambiado)
        {
            ctx.ErrorSinFila(null, ColumnaArchivo, cambiado.Code, cambiado.Message);
            return null;
        }
        if (vigente?.Presupuesto.Status == BudgetStatus.Approved) ctx.PedirMotivo();

        var sucursales = await alcance.ObtenerAsync(ct);
        var leidas = await LeerAsync(ctx, request.Year, sucursales, ct);

        var (dentro, _) = LineasDePresupuesto.PartirPorAlcance(vigente?.Lineas ?? [], sucursales);
        var actuales = dentro.GroupBy(l => new ClaveDeLinea(l.AccountId, l.BranchId, l.CostCenterId)).ToDictionary(g => g.Key, g => g.ToList());

        var revision = new List<LineaDePresupuestoRevisadaDto>();
        var retirar = new List<BudgetLine>();
        var agregar = new List<BudgetLine>();
        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        foreach (var l in leidas)
        {
            var nombres = (l.Fila.Crudo(C.Cuenta) ?? string.Empty, l.Cuenta, l.Sucursal ?? l.Fila.Crudo(C.Sucursal), l.Centro ?? l.Fila.Crudo(C.CentroCosto));
            if (l.Fila.TieneErrores)
            {
                revision.Add(new(l.Fila.Numero, nombres.Item1, nombres.Cuenta, nombres.Item3, nombres.Item4, null, null, "Error"));
                continue;
            }
            var previas = actuales.GetValueOrDefault(l.Clave) ?? [];
            var antes = ALosMeses(previas);
            var despues = l.Meses.Sum();
            var iguales = previas.Count > 0 && antes.SequenceEqual(l.Meses);
            var estado = iguales || (previas.Count == 0 && despues == 0m) ? "Unchanged" : despues == 0m ? "Retired" : previas.Count == 0 ? "New" : "Changed";
            revision.Add(new(l.Fila.Numero, nombres.Item1, nombres.Cuenta, nombres.Item3, nombres.Item4, antes.Sum(), despues, estado));
            ctx.Registrar(l.Fila, nombres.Item1, estado switch
            {
                "Unchanged" => AccionDeImportacion.Unchanged,
                "New" => AccionDeImportacion.Create,
                _ => AccionDeImportacion.Update,
            });
            if (estado == "Unchanged") continue;
            retirar.AddRange(previas);
            for (var mes = 0; mes < ArmadoDePresupuesto.Meses; mes++)
                if (l.Meses[mes] != 0m)
                    agregar.Add(LineasDePresupuesto.Nueva(l.Clave.Cuenta, l.Clave.Sucursal, l.Clave.Centro, (byte)(mes + 1), l.Meses[mes], ahora, quien, BudgetLineOrigin.File));
        }

        if (request.ReplaceAll)
        {
            var enElArchivo = leidas.Select(l => l.Clave).ToHashSet();
            var ausentes = actuales.Where(a => !enElArchivo.Contains(a.Key)).ToList();
            retirar.AddRange(ausentes.SelectMany(a => a.Value));
            revision.AddRange(await DescribirAsync(ausentes.Select(a => (a.Key, a.Value.Sum(x => x.Amount))).ToList(), ct));
        }

        var antesTotal = dentro.Sum(l => l.Amount);
        var retiradas = retirar.ToHashSet();
        ctx.Extra[ExtraLineas] = revision;
        ctx.Extra[ExtraAntes] = antesTotal;
        ctx.Extra[ExtraDespues] = antesTotal - retirar.Sum(l => l.Amount) + agregar.Sum(l => l.Amount);
        await AvisarCrucesAsync(ctx, dentro.Where(l => !retiradas.Contains(l)).Concat(agregar), ct);
        if (!ctx.HayErrores && retirar.Count == 0 && agregar.Count == 0)
            ctx.ErrorSinFila(null, ColumnaArchivo, SinCambios, "El archivo es igual al presupuesto que ya está guardado: no hay nada que cargar.");
        // Se dice desde la revisión, no después de confirmar.
        var permiso = await guarda.RevisarAsync(vigente, retirar, agregar, ct);
        if (permiso.IsFailure) ctx.ErrorSinFila(null, ColumnaArchivo, permiso.Error.Code, permiso.Error.Message);
        if (ctx.HayErrores || ctx.Modo == ModoDeImportacion.Review) return null;

        if (vigente is null)
        {
            var nuevo = EscrituraDePresupuesto.NuevaVersion(ejercicio, 1, BudgetStatus.Draft, null, agregar, ahora, quien);
            db.Budgets.Add(nuevo);
            return nuevo;
        }
        // Sin motivo sobre un aprobado no se escribe: el ejecutor lo dice como error y no guarda.
        var r = EscrituraDePresupuesto.Aplicar(db, ejercicio, vigente, conservar: vigente.Lineas.Where(l => !retiradas.Contains(l)).ToList(), retirar, agregar,
            request.Reason, permitirVersionar: true, ahora, quien, comoBorrador: permiso.Value);
        return r.IsSuccess ? r.Value : null;
    }

    private async Task<List<Leida>> LeerAsync(ContextoDeImportacion ctx, int anio, AlcanceDeSucursales sucursales, CancellationToken ct)
    {
        var referencias = await ReferenciasDePlano.CargarAsync(db, [], ct);
        var codigos = ctx.Datos.Filas.Select(f => f.Crudo(C.Cuenta)).Where(c => c is not null).Select(c => c!).Distinct().ToList();
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(a => !a.IsDeleted && codigos.Contains(a.Code))
            .Select(a => new { a.Id, a.Code, a.Name, a.IsMovement, a.IsActive }).ToDictionaryAsync(a => a.Code, ct);

        // La historia se lee una vez y sólo si alguna fila la pide; es la de toda la empresa, así que exige ver todas las sucursales.
        var piden = ctx.Datos.Filas.Where(f => EsHistorica(f.Crudo(C.Distribucion))).ToList();
        var historia = new Dictionary<string, IReadOnlyList<HistoriaDelAnio>>(StringComparer.Ordinal);
        if (piden.Count > 0 && sucursales.Restringido)
            foreach (var f in piden) f.Error(C.Distribucion, ScenarioErrors.ScopeRestricted.Code, ScenarioErrors.ScopeRestricted.Message);
        else if (piden.Count > 0)
        {
            var plan = await JerarquiaDelPlan.CargarAsync(db, ct);
            var hasta = new DateOnly(anio - 1, 12, 31);
            var ultimoMes = new DateOnly(clock.HoyLocal.Year, clock.HoyLocal.Month, 1).AddDays(-1);
            var pedido = new PedidoDeHistoria(anio - AniosDeHistoria, ultimoMes < hasta ? ultimoMes : hasta, BudgetDetail.Company);
            if (pedido.Hasta.Year >= pedido.DesdeAnio)
                foreach (var (clave, h) in await HistoriaParaProyectar.LeerAsync(db, plan, pedido, ct))
                    if (plan.PorId(clave.Cuenta) is { } c) historia[c.Code] = h.Anios;
        }

        var vistas = new Dictionary<ClaveDeLinea, int>();
        var leidas = new List<Leida>(ctx.Datos.Filas.Count);
        foreach (var fila in ctx.Datos.Filas)
        {
            ReferenciaDePlano? Buscar(string columna, Func<string, BusquedaDePlano> buscar)
            {
                if (fila.Texto(columna) is not { } texto) return null;
                var b = buscar(texto);
                if (b.Encontrada is null) fila.Error(columna, b.Codigo!, b.Mensaje!);
                return b.Encontrada;
            }

            var codigo = fila.Texto(C.Cuenta);
            var cuenta = codigo is null ? null : cuentas.GetValueOrDefault(codigo);
            if (codigo is not null && cuenta is null) fila.Error(C.Cuenta, "Accounting.Budget.AccountNotFound", $"La cuenta {codigo} no existe en el plan.");
            var sucursal = Buscar(C.Sucursal, referencias.Sucursal);
            if (sucursal is not null && !sucursales.Permite(sucursal.Id))
                fila.Error(C.Sucursal, BudgetErrors.BranchOutOfScope(sucursal.Nombre).Code, BudgetErrors.BranchOutOfScope(sucursal.Nombre).Message);
            var centro = Buscar(C.CentroCosto, referencias.Centro);
            var meses = LeerMeses(fila, codigo, historia);
            if (cuenta is not null && (!cuenta.IsMovement || !cuenta.IsActive) && meses.Any(m => m != 0m))
                fila.Error(C.Cuenta, BudgetErrors.AccountNotMovement(cuenta.Code).Code, BudgetErrors.AccountNotMovement(cuenta.Code).Message);

            var clave = new ClaveDeLinea(cuenta?.Id ?? 0, sucursal?.Id, centro?.Id);
            if (cuenta is not null && !fila.TieneErrores && !vistas.TryAdd(clave, fila.Numero))
                fila.Error(C.Cuenta, BudgetErrors.LineDuplicate(cuenta.Code).Code,
                    $"La cuenta {cuenta.Code} ya viene en la fila {vistas[clave]} con la misma sucursal y centro: deje una sola.");
            leidas.Add(new Leida(fila, clave, meses, cuenta?.Name, sucursal?.Nombre, centro?.Nombre));
        }
        return leidas;
    }

    /// <summary>Los doce meses de la fila, escritos o repartidos del total. Lo ilegible queda señalado y vale cero.</summary>
    private decimal[] LeerMeses(FilaDeImportacion fila, string? cuenta, Dictionary<string, IReadOnlyList<HistoriaDelAnio>> historia)
    {
        var distribucion = fila.Crudo(C.Distribucion);
        if (distribucion is not null && !EsHistorica(distribucion) && !string.Equals(distribucion, "igual", StringComparison.OrdinalIgnoreCase))
            fila.Error(C.Distribucion, ImportErrors.CellFormat, $"«{distribucion}» no es una distribución: escriba igual o historica.");
        var conMeses = PlantillaDePresupuesto.Meses.Any(m => !fila.EstaVacia(m));
        var conTotal = !fila.EstaVacia(C.Total);
        if (conMeses == conTotal)
        {
            fila.Error(C.Total, MesesYTotal, conMeses
                ? "La fila trae los meses y también el total: deje sólo uno de los dos."
                : "La fila no trae valores: escriba los meses o el total del año (0 para retirar la cuenta del presupuesto).");
            return new decimal[ArmadoDePresupuesto.Meses];
        }
        if (!conTotal) return PlantillaDePresupuesto.Meses.Select(m => Importe(fila, m)).ToArray();

        var total = Importe(fila, C.Total);
        if (total != 0m && EsHistorica(distribucion))
        {
            var suya = historia.GetValueOrDefault(cuenta ?? string.Empty) ?? [];
            if (suya.Any(h => h.ConDetalle && h.Total > 0m))
                return [.. MotorDeProyeccion.Proyectar(int.MaxValue, suya, new ReglaDeProyeccion(MetodoDeProyeccion.Fixed, AumentoDeProyeccion.Ninguno, ValorFijo: total)).Meses];
            fila.Error(C.Distribucion, SinEstacionalidad, "Esta cuenta no tiene un año anterior con los doce meses: escriba igual, los meses, o cargue antes el histórico.");
            return new decimal[ArmadoDePresupuesto.Meses];
        }
        return total == 0m ? new decimal[ArmadoDePresupuesto.Meses] : DistribucionDeCuotas.Calcular(total, DistribucionDeCuotas.Igual, null).Value.ToArray();
    }

    private static decimal Importe(FilaDeImportacion fila, string columna)
    {
        if (fila.Crudo(columna) is not { } crudo) return 0m;
        if (ImporteDePlano.EsAmbiguo(crudo))
        {
            fila.Error(columna, ImportErrors.CellFormat, $"«{crudo}» no es claro: escríbalo en pesos, sin separador de miles (por ejemplo 150000).");
            return 0m;
        }
        if (fila.Monto(columna) is not { } valor) return 0m;
        var error = valor < 0m ? BudgetErrors.NegativeAmount
            : !LineasDePresupuesto.EsEnPesos(valor) ? BudgetErrors.DecimalsNotAllowed
            : valor > LineasDePresupuesto.TopeDeMonto ? BudgetErrors.AmountTooLarge
            : null;
        if (error is null) return valor;
        fila.Error(columna, error.Code, error.Message);
        return 0m;
    }

    private static decimal[] ALosMeses(IEnumerable<BudgetLine> lineas)
    {
        var meses = new decimal[ArmadoDePresupuesto.Meses];
        foreach (var l in lineas) meses[l.Month - 1] += l.Amount;
        return meses;
    }

    /// <summary>Lo que se retira porque no viene en el archivo, con sus nombres.</summary>
    private async Task<List<LineaDePresupuestoRevisadaDto>> DescribirAsync(List<(ClaveDeLinea Clave, decimal Total)> ausentes, CancellationToken ct)
    {
        if (ausentes.Count == 0) return [];
        var ids = ausentes.Select(a => a.Clave.Cuenta).Distinct().ToList();
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => new { a.Code, a.Name }, ct);
        var sucursales = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var centros = await db.CostCenters.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return ausentes.Select(a => new LineaDePresupuestoRevisadaDto(null, cuentas[a.Clave.Cuenta].Code, cuentas[a.Clave.Cuenta].Name,
                a.Clave.Sucursal is { } s ? sucursales.GetValueOrDefault(s) : null, a.Clave.Centro is { } c ? centros.GetValueOrDefault(c) : null, a.Total, 0m, "Retired"))
            .OrderBy(l => l.Account, StringComparer.Ordinal).ToList();
    }

    /// <summary>H8: si queda una cuenta con línea de toda la empresa y otra de una sucursal o centro, se dice (no se impide).</summary>
    private async Task AvisarCrucesAsync(ContextoDeImportacion ctx, IEnumerable<BudgetLine> quedan, CancellationToken ct)
    {
        var cruzadas = AlcancesCruzados.Cuentas(quedan.Select(l => (l.AccountId, l.BranchId, l.CostCenterId)));
        ctx.Extra[ExtraCruzadas] = cruzadas.Count == 0
            ? new List<string>()
            : await db.ChartOfAccounts.AsNoTracking().Where(a => cruzadas.Contains(a.Id)).OrderBy(a => a.Code).Select(a => a.Code).ToListAsync(ct);
    }
}
