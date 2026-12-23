using FluentValidation;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

/// <summary>
/// La plantilla del histórico (feature 042, D-02): lo movido por cada cuenta en años anteriores al ERP, con los años que la empresa quiera en un solo
/// archivo. Es informativo: sirve para proyectar y comparar, y nunca toca el libro.
/// </summary>
public static class PlantillaDeHistoria
{
    public const string Clave = "accounting.budget-history";
    public const string Nombre = "Histórico para presupuesto";
    public const string RutaBase = "/api/accounting/budgets/history/plano";

    public static class C
    {
        public const string Anio = "anio", Cuenta = "cuenta", Sucursal = "sucursal", CentroCosto = "centroCosto", Total = "total";
    }

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, Nombre, ModuloDeAuditoria.Accounting,
    [
        new HojaDePlantilla("Datos",
        [
            new(C.Anio, TipoDeValor.Entero, Obligatoria: true, Reglas: "el año, con cuatro cifras; un archivo puede traer varios años", Ejemplo: $"{2025}"),
            new(C.Cuenta, TipoDeValor.CuentaContable, Obligatoria: true, Largo: 20, Reglas: "código completo de una cuenta de movimiento del plan de hoy", Ejemplo: "5110XXXX (el código completo de la auxiliar)"),
            new(C.Sucursal, TipoDeValor.Sucursal, Largo: 120, Reglas: "código, sigla o nombre; vacía = toda la empresa", Ejemplo: ""),
            new(C.CentroCosto, TipoDeValor.CentroDeCosto, Largo: 120, Reglas: "código o nombre; vacío = todos los centros", Ejemplo: ""),
            .. PlantillaDePresupuesto.Meses.Select((m, i) => new ColumnaDePlantilla(m, TipoDeValor.Monto,
                Reglas: "lo movido en ese mes, no el saldo acumulado; un mes vacío es «sin dato» y uno en 0 es cero", Ejemplo: i == 0 ? "150000.00" : "")),
            new(C.Total, TipoDeValor.Monto, Reglas: "el total del año, si no se tienen los meses. En una misma fila van los meses o el total, no ambos", Ejemplo: ""),
        ]),
    ]);

    public static IReadOnlyList<string> Pasos { get; } =
    [
        "Descargue la plantilla.",
        "Llene una fila por cuenta y año con lo movido en cada mes, o sólo con el total del año.",
        "Escriba los ingresos y los gastos en positivo. Un mes va en negativo sólo si se devolvió más de lo que se causó.",
        "Suba el archivo y pulse «Revisar»: no guarda nada y dice qué está mal, con la fila y la columna.",
        "Pulse «Cargar». Un año que ya estaba cargado se reemplaza completo, después de confirmarlo.",
    ];

    public static GuiaDePlantillaDto Guia { get; } = GuiaDePlantilla.Armar(Definicion, Pasos);
}

/// <summary><c>POST /api/accounting/budgets/history/plano/import</c>: cada año del archivo reemplaza el que estuviera cargado, si se confirma.</summary>
public sealed record ImportBudgetHistoryCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, bool ConfirmReplace, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportBudgetHistoryCommandHandler(IApplicationDbContext db, EjecutorDeImportacion ejecutor, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user,
    AccountingAuditEmitter audit) : IRequestHandler<ImportBudgetHistoryCommand, Result<ImportResultDto>>
{
    /// <summary>En <c>extra</c>: los años del archivo y los que ya estaban cargados.</summary>
    public const string ExtraAnios = "years", ExtraReemplazados = "replacedYears";
    public const string FaltaConfirmar = "Accounting.BudgetHistory.ConfirmReplace";
    private const string ColumnaArchivo = "archivo";
    private const decimal Tope = 9_999_999_999_999m;

    /// <summary>Un año del archivo, para la revisión: cuántas cuentas trae y cuánto suman ingresos y gastos.</summary>
    public sealed record AnioRevisado(int Year, int Rows, decimal Income, decimal Expense, bool Replaces);

    public Task<Result<ImportResultDto>> Handle(ImportBudgetHistoryCommand request, CancellationToken ct) =>
        ejecutor.EjecutarAsync(PlantillaDeHistoria.Definicion, request, (ctx, c) => ProcesarAsync(request, ctx, c), ct,
            despuesDeGuardar: (ctx, c) => audit.EmitAsync("Accounting.BudgetHistory.Imported", nameof(BudgetHistory), Guid.Empty, null,
                new { years = ctx.Extra[ExtraAnios], replaced = ctx.Extra[ExtraReemplazados], file = request.File.NombreArchivo, sha256 = request.File.Sha256 }, c));

    private async Task ProcesarAsync(ImportBudgetHistoryCommand request, ContextoDeImportacion ctx, CancellationToken ct)
    {
        ctx.Extra[ExtraAnios] = new List<AnioRevisado>();
        ctx.Extra[ExtraReemplazados] = new List<int>();
        if ((await alcance.ObtenerAsync(ct)).Restringido) { ctx.ErrorSinFila(null, ColumnaArchivo, ScenarioErrors.ScopeRestricted.Code, ScenarioErrors.ScopeRestricted.Message); return; }
        if (ctx.Datos.Filas.Count == 0) { ctx.ErrorSinFila(null, ColumnaArchivo, ArchivosTabulares.Vacio.Code, "El archivo no trae ninguna fila."); return; }

        var referencias = await ReferenciasDePlano.CargarAsync(db, [], ct);
        var codigos = ctx.Datos.Filas.Select(f => f.Crudo(PlantillaDeHistoria.C.Cuenta)).OfType<string>().Distinct().ToList();
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(a => !a.IsDeleted && codigos.Contains(a.Code)).Select(a => new { a.Id, a.Code, a.IsMovement }).ToDictionaryAsync(a => a.Code, ct);
        var ahora = clock.UtcNow;
        var quien = user.UserName ?? "system";
        var vistas = new Dictionary<(int, int, int?, int?), int>();
        var nuevas = new List<(string Cuenta, BudgetHistory Fila)>();
        foreach (var fila in ctx.Datos.Filas)
        {
            int? Buscar(string columna, Func<string, BusquedaDePlano> buscar)
            {
                if (fila.Texto(columna) is not { } texto) return null;
                var b = buscar(texto);
                if (b.Encontrada is null) fila.Error(columna, b.Codigo!, b.Mensaje!);
                return b.Encontrada?.Id;
            }

            var anio = fila.Entero(PlantillaDeHistoria.C.Anio);
            if (anio is { } a && (a < DateTime.UnixEpoch.Year || a > clock.HoyLocal.Year))
                fila.Error(PlantillaDeHistoria.C.Anio, ImportErrors.CellFormat, $"El año {a} no es de historia: escriba uno entre {DateTime.UnixEpoch.Year} y {clock.HoyLocal.Year}.");
            var codigo = fila.Texto(PlantillaDeHistoria.C.Cuenta);
            var cuenta = codigo is null ? null : cuentas.GetValueOrDefault(codigo);
            if (codigo is not null && cuenta is null) fila.Error(PlantillaDeHistoria.C.Cuenta, "Accounting.Budget.AccountNotFound", $"La cuenta {codigo} no existe en el plan: use el código de hoy.");
            else if (cuenta is { IsMovement: false }) fila.Error(PlantillaDeHistoria.C.Cuenta, "Accounting.Budget.AccountNotMovement", $"La cuenta {codigo} no es de movimiento: escriba sus auxiliares.");
            var sucursal = Buscar(PlantillaDeHistoria.C.Sucursal, referencias.Sucursal);
            var centro = Buscar(PlantillaDeHistoria.C.CentroCosto, referencias.Centro);

            var conMeses = PlantillaDePresupuesto.Meses.Any(m => !fila.EstaVacia(m));
            if (conMeses != fila.EstaVacia(PlantillaDeHistoria.C.Total))
                fila.Error(PlantillaDeHistoria.C.Total, ImportBudgetCommandHandler.MesesYTotal, conMeses
                    ? "La fila trae los meses y también el total: deje sólo uno de los dos."
                    : "La fila no trae valores: escriba los meses o el total del año.");
            var valores = conMeses
                ? PlantillaDePresupuesto.Meses.Select((m, i) => (Mes: (byte?)(i + 1), Valor: Importe(fila, m))).ToList()
                : [(null, Importe(fila, PlantillaDeHistoria.C.Total))];
            if (fila.TieneErrores || cuenta is null || anio is null) continue;
            if (!vistas.TryAdd((anio.Value, cuenta.Id, sucursal, centro), fila.Numero))
            {
                fila.Error(PlantillaDeHistoria.C.Cuenta, "Accounting.Budget.LineDuplicate",
                    $"La cuenta {cuenta.Code} de {anio} ya viene en la fila {vistas[(anio.Value, cuenta.Id, sucursal, centro)]} con la misma sucursal y centro: deje una sola.");
                continue;
            }
            ctx.Registrar(fila, $"{anio} {cuenta.Code}", AccionDeImportacion.Create);
            nuevas.AddRange(valores.Where(v => v.Valor is not null).Select(v => (cuenta.Code, new BudgetHistory
            {
                Year = anio.Value, Month = v.Mes, AccountId = cuenta.Id, BranchId = sucursal, CostCenterId = centro, Amount = v.Valor!.Value,
                FileName = request.File.NombreArchivo.Length > 260 ? request.File.NombreArchivo[^260..] : request.File.NombreArchivo, CreatedAt = ahora, CreatedBy = quien,
            })));
        }

        var anios = nuevas.Select(n => n.Fila.Year).Distinct().Order().ToList();
        var anteriores = await db.BudgetHistory.Where(h => !h.IsDeleted && anios.Contains(h.Year)).ToListAsync(ct);
        var reemplazados = anteriores.Select(h => h.Year).Distinct().Order().ToList();
        decimal Suma(IEnumerable<(string Cuenta, BudgetHistory Fila)> filas, Func<string, bool> cuales) => filas.Where(f => cuales(f.Cuenta)).Sum(f => f.Fila.Amount);
        ctx.Extra[ExtraAnios] = nuevas.GroupBy(n => n.Fila.Year).OrderBy(g => g.Key).Select(g => new AnioRevisado(g.Key, vistas.Keys.Count(v => v.Item1 == g.Key),
            Suma(g, c => c.StartsWith('4')), Suma(g, c => HistoriaParaProyectar.EsDeResultado(c) && !c.StartsWith('4')), reemplazados.Contains(g.Key))).ToList();
        ctx.Extra[ExtraReemplazados] = reemplazados;
        if (ctx.Modo == ModoDeImportacion.Review || ctx.HayErrores) return;
        if (reemplazados.Count > 0 && !request.ConfirmReplace)
        {
            ctx.ErrorSinFila(null, ColumnaArchivo, FaltaConfirmar, $"Ya hay histórico de {string.Join(", ", reemplazados)}: confirme que lo reemplaza.");
            return;
        }
        foreach (var h in anteriores) EscrituraDeEscenario.Retirar(h, ahora, quien);
        db.BudgetHistory.AddRange(nuevas.Select(n => n.Fila));
    }

    private static decimal? Importe(FilaDeImportacion fila, string columna)
    {
        if (fila.Crudo(columna) is not { } crudo) return null;
        if (ImporteDePlano.EsAmbiguo(crudo))
        {
            fila.Error(columna, ImportErrors.CellFormat, $"«{crudo}» no es claro: escríbalo en pesos, sin separador de miles (por ejemplo 150000).");
            return null;
        }
        if (fila.Monto(columna) is not { } valor) return null;
        if (Math.Abs(valor) <= Tope) return valor;
        fila.Error(columna, BudgetErrors.AmountTooLarge.Code, BudgetErrors.AmountTooLarge.Message);
        return null;
    }
}

/// <summary>Quita el histórico cargado de un año. El libro no cambia.</summary>
public sealed record DeleteBudgetHistoryCommand(int Year) : IRequest<Result>;

public sealed class DeleteBudgetHistoryCommandHandler(IApplicationDbContext db, IUserBranchScope alcance, IDateTimeService clock, ICurrentUserService user, AccountingAuditEmitter audit)
    : IRequestHandler<DeleteBudgetHistoryCommand, Result>
{
    public static readonly Error NoHay = new("Accounting.BudgetHistory.NotFound", "Ese año no tiene histórico cargado.");

    public async Task<Result> Handle(DeleteBudgetHistoryCommand request, CancellationToken ct)
    {
        if ((await alcance.ObtenerAsync(ct)).Restringido) return Result.Failure(ScenarioErrors.ScopeRestricted);
        var filas = await db.BudgetHistory.Where(h => h.Year == request.Year && !h.IsDeleted).ToListAsync(ct);
        if (filas.Count == 0) return Result.Failure(NoHay);
        foreach (var h in filas) EscrituraDeEscenario.Retirar(h, clock.UtcNow, user.UserName ?? "system");
        await db.SaveChangesAsync(ct);
        await audit.EmitAsync("Accounting.BudgetHistory.Deleted", nameof(BudgetHistory), Guid.Empty, new { request.Year, rows = filas.Count, file = filas[0].FileName }, null, ct);
        return Result.Success();
    }
}
