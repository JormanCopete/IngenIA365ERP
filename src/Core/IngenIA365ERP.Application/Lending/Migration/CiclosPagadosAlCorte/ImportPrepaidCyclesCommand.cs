using System.Globalization;
using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Accrual;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Lending.Engine;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Application.Lending.Payments;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Loans;
using IngenIA365ERP.Domain.Entities.Lending.Operations;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Migration.CiclosPagadosAlCorte;

// 2026-11-29 (pedido del dueño): las cuotas que el deudor pagó por adelantado en el sistema anterior. El saldo cargado ya las descuenta (el pago bajó
// capital e interés allá), pero el plan migrado quedó con la siguiente cuota pendiente en el mes del ciclo pagado, y la opción «el período en curso al
// corte se causa completo» le sumó en la activación el interés de un período que ya estaba pagado. Con la carga activada no hay cómo corregirla: esta
// plantilla corre el plan de cada crédito los ciclos pagados (operación PrepaidCyclesAtCutoff) y reversa ese ajuste con un InteresDelCorte negativo. (nuevo)

/// <summary>La plantilla <c>lending.prepaid-cycles-at-cutoff</c>: una hoja «Datos», una fila por ciclo pagado por adelantado. (nuevo)</summary>
public static class PlantillaDeCiclosPagadosAlCorte
{
    public const string Clave = "lending.prepaid-cycles-at-cutoff";

    public static class Columnas
    {
        public const string Documento = "documento";
        public const string NumeroDeCredito = "numeroDeCredito";
        public const string Ciclo = "ciclo";
        public const string Valor = "valor";
        public const string Observaciones = "observaciones";
    }

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, "Ciclos pagados al corte", ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(Columnas.Documento, TipoDeValor.Texto, Obligatoria: true, Largo: 20, Reglas: "el documento del deudor del crédito", Ejemplo: "1098765432"),
            new(Columnas.NumeroDeCredito, TipoDeValor.Texto, Obligatoria: true, Largo: 30,
                Reglas: "llave con el ciclo; un crédito migrado y activo, con el número que tiene en Cartera, sin operaciones después de la carga", Ejemplo: "CR-000123"),
            new(Columnas.Ciclo, TipoDeValor.Texto, Obligatoria: true, Largo: 6,
                Reglas: "AAAAMM del ciclo pagado; los de un crédito son seguidos y el primero es el mes de su primera cuota sin vencer al corte", Ejemplo: "202612"),
            new(Columnas.Valor, TipoDeValor.Monto, Reglas: "lo pagado por el ciclo (informativo)", Ejemplo: "250000"),
            new(Columnas.Observaciones, TipoDeValor.Texto, Largo: 200, Reglas: "nota libre", Ejemplo: ""),
        ]),
    ]);
}

/// <summary>
/// La decisión que guarda la operación <c>PrepaidCyclesAtCutoff</c> en su <c>Payload</c> y que la reconstrucción lee
/// (<see cref="ContenidoDeCiclosPagadosAlCorte"/>): cuántos ciclos y cuáles, con lo pagado por cada uno. (nuevo)
/// </summary>
public sealed record DecisionDeCiclosPagados
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public IReadOnlyList<CicloPagado> Cycles { get; init; } = [];

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    public ContenidoDeCiclosPagadosAlCorte Contenido() => new(Cycles.Count);

    public static DecisionDeCiclosPagados? Leer(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Trim() == "{}") return null;
        try
        {
            var d = JsonSerializer.Deserialize<DecisionDeCiclosPagados>(payload, Json);
            return d is null || d.Cycles.Count == 0 ? null : d;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Un ciclo pagado en la decisión: AAAAMM, lo pagado (informativo) y la nota. (nuevo)</summary>
public sealed record CicloPagado(string Cycle, decimal? Amount, string? Note);

/// <summary><c>POST /api/lending/migration/prepaid-cycles-at-cutoff/import?mode=review|apply</c>, con <c>Lending.Migration.Load</c>. (nuevo)</summary>
public sealed record ImportPrepaidCyclesCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportPrepaidCyclesCommandValidator : AbstractValidator<ImportPrepaidCyclesCommand>
{
    public ImportPrepaidCyclesCommandValidator()
    {
        RuleFor(x => x.File).NotNull();
        RuleFor(x => x.Reason).MaximumLength(ValidadorConMotivo<ImportPrepaidCyclesCommand>.LargoMaximo);
    }
}

/// <summary>Los errores de la plantilla de ciclos pagados al corte. (nuevo)</summary>
public static class ErroresDeCiclosPagados
{
    public const string CodigoCartera = "Lending.PrepaidCycles.LendingNotActivated";
    public const string CodigoCredito = "Lending.PrepaidCycles.LoanNotEligible";
    public const string CodigoDeudor = "Lending.PrepaidCycles.DebtorMismatch";
    public const string CodigoCiclos = "Lending.PrepaidCycles.CyclesInvalid";
    public const string CodigoCausado = "Lending.PrepaidCycles.AlreadyAccrued";
    public const string CodigoLibro = "Lending.PrepaidCycles.LedgerChanged";

    public static Error CarteraSinActivar() =>
        new(CodigoCartera, "Cartera no está activada: los ciclos pagados se corrigen en la carga de migración, no en esta plantilla.");
}

/// <summary>
/// La carga de los ciclos pagados al corte sobre el ejecutor común (<see cref="EjecutorDeImportacion"/>: revisión previa, todo o nada, errores por fila
/// y columna). Reglas, por crédito:
/// <list type="bullet">
/// <item>migrado, activo, mensual, en pesos, con el documento de su deudor y <b>sin ninguna operación después del saldo inicial</b>;</item>
/// <item>los ciclos son meses seguidos y el primero es el mes de la primera cuota que vence después del corte;</item>
/// <item>si Cartera ya causó días después del corte con el plan anterior (2026-11-30: el ciclo diario corrió antes de cargar la plantilla), lo causado
/// de más se corrige con filas de ajuste de causación y su <c>AjusteDeCausacionPorFechaValor</c>, como el recálculo del corte; cualquier otra
/// diferencia con el libro (hechos, saldo a favor, pagos) no se escribe;</item>
/// <item>aplicar escribe por <see cref="RegistroDeCartera"/> la operación <c>PrepaidCyclesAtCutoff</c> fechada al corte (sin filas), la versión del
/// plan corrido y, si la activación le sumó el interés del período completo, su reversa: una fila <c>CutoverInterestAdjustment</c> negativa en la misma
/// cuota y fecha con su <c>InteresDelCorte</c> negativo (una corrida <c>CutoverRecalculation</c> ya terminada, como la de la activación).</item>
/// </list>
/// </summary>
public sealed class ImportPrepaidCyclesCommandHandler(
    IApplicationDbContext db,
    EjecutorDeImportacion ejecutor,
    CargadorDeReconstruccion cargador,
    PartesDeHechosDeCartera partes,
    RegistroDeCartera registro,
    NumeradorDeCartera numerador,
    FechaContable fechaContable,
    ICerrojoDeCartera cerrojo,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<ImportPrepaidCyclesCommand, Result<ImportResultDto>>
{
    public const string PrefijoDeOperacion = "CPC-";

    private sealed record FilaLeida(FilaDeImportacion Fila, int LoanId, int Anio, int Mes, decimal? Valor, string? Nota);

    private sealed record CreditoACorrer(int LoanId, IReadOnlyList<FilaLeida> Filas);

    public async Task<Result<ImportResultDto>> Handle(ImportPrepaidCyclesCommand request, CancellationToken ct)
    {
        var activada = await db.LendingSetups.AsNoTracking().AnyAsync(s => s.Id == LendingSetup.IdDeLaFilaUnica && s.ActivationDate != null, ct);
        if (!activada) return Result.Failure<ImportResultDto>(ErroresDeCiclosPagados.CarteraSinActivar());
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is null) return Result.Failure<ImportResultDto>(ErroresDeGobierno.SinUsuario());
        var registradas = new List<(LoanOperation Operacion, string Numero, int Ciclos, decimal Reversado)>();

        return await ejecutor.EjecutarAsync(PlantillaDeCiclosPagadosAlCorte.Definicion, request, ProcesarAsync, ct, DespuesDeGuardarAsync);

        async Task ProcesarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            var numeros = ctx.Datos.Filas.Select(f => f.Texto(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, 30)?.Trim())
                .OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            var creditos = await db.Loans.AsNoTracking().Where(l => numeros.Contains(l.Number) && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Number, StringComparer.Ordinal, token);
            var deudores = creditos.Values.Select(c => c.DebtorPersonId).Distinct().ToList();
            var documentos = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => deudores.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.TaxId, token);

            // 1. Cada fila por sí sola.
            var leidas = new List<FilaLeida>();
            foreach (var fila in ctx.Datos.Filas)
            {
                var documento = fila.Texto(PlantillaDeCiclosPagadosAlCorte.Columnas.Documento, 20)?.Trim();
                var numero = fila.Texto(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, 30)?.Trim();
                var ciclo = Ciclo(fila);
                var valor = fila.Monto(PlantillaDeCiclosPagadosAlCorte.Columnas.Valor);
                var nota = fila.Texto(PlantillaDeCiclosPagadosAlCorte.Columnas.Observaciones, 200)?.Trim();
                if (valor is < 0m) fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.Valor, ImportErrors.CellFormat, "El valor no puede ser negativo.");
                if (numero is null || documento is null || ciclo is null || fila.TieneErrores) continue;
                if (!creditos.TryGetValue(numero, out var credito) || credito.Origin != LoanOrigin.Migration || credito.Status != LoanStatus.Active)
                {
                    fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, ErroresDeCiclosPagados.CodigoCredito,
                        $"El crédito {numero} no existe o no es un crédito migrado y activo.");
                    continue;
                }
                if (!string.Equals(documentos.GetValueOrDefault(credito.DebtorPersonId), documento, StringComparison.Ordinal))
                {
                    fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.Documento, ErroresDeCiclosPagados.CodigoDeudor,
                        $"El documento {documento} no es el del deudor del crédito {numero}.");
                    continue;
                }
                var llave = string.Create(CultureInfo.InvariantCulture, $"{numero}|{ciclo.Value.Anio:0000}{ciclo.Value.Mes:00}");
                if (!ctx.Datos.LlaveUnica(fila, llave, PlantillaDeCiclosPagadosAlCorte.Columnas.Ciclo) || fila.TieneErrores) continue;
                leidas.Add(new FilaLeida(fila, credito.Id, ciclo.Value.Anio, ciclo.Value.Mes, valor, string.IsNullOrWhiteSpace(nota) ? null : nota));
                ctx.Registrar(fila, llave, AccionDeImportacion.Create);
            }

            // 2. Cada crédito con todos sus ciclos.
            var aCorrer = new List<CreditoACorrer>();
            foreach (var grupo in leidas.GroupBy(l => l.LoanId))
            {
                var filas = grupo.OrderBy(f => f.Anio).ThenBy(f => f.Mes).ToList();
                var primera = filas[0].Fila;
                var numero = creditos.Values.First(c => c.Id == grupo.Key).Number;
                var problema = await ProblemaAsync(grupo.Key, numero, filas, token);
                if (problema is { } p)
                {
                    primera.Error(p.Columna, p.Codigo, p.Mensaje);
                    continue;
                }
                aCorrer.Add(new CreditoACorrer(grupo.Key, filas));
            }

            if (ctx.Modo != ModoDeImportacion.Apply || ctx.HayErrores || aCorrer.Count == 0) return;

            await cerrojo.TomarSetupAsync(exclusivo: false, token);
            await cerrojo.BloquearCreditosAsync(aCorrer.Select(c => c.LoanId).OrderBy(i => i).ToList(), ModoDeEspera.Esperar, token);
            await RegistrarAsync(aCorrer, token);
        }

        // La validación de un crédito con sus ciclos (también en la revisión): nula si se puede correr.
        async Task<(string Columna, string Codigo, string Mensaje)?> ProblemaAsync(int loanId, string numero, IReadOnlyList<FilaLeida> filas,
            CancellationToken token)
        {
            const string Credito = PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito;
            const string Ciclo = PlantillaDeCiclosPagadosAlCorte.Columnas.Ciclo;
            // Un pago anulado y su reverso no cuentan: la reconstrucción los descarta en pareja (2026-12-02, un pago cobrado antes de correr el plan y
            // anulado en la caja). Cualquier otra operación viva sí bloquea.
            var operaciones = await db.LoanOperations.AsNoTracking()
                .Where(o => o.LoanId == loanId && o.ReversedByOperationId == null && o.ReversesOperationId == null)
                .Select(o => new { o.Kind, o.ValueDate }).ToListAsync(token);
            if (operaciones.Count != 1 || operaciones[0].Kind != LoanOperationKind.OpeningBalance)
                return (Credito, ErroresDeCiclosPagados.CodigoCredito,
                    $"El crédito {numero} ya tiene operaciones después de la carga (pagos, novedades o una corrección anterior): sus ciclos se corrigen por novedad.");
            var corte = operaciones[0].ValueDate;
            var cargado = await cargador.CargarAsync(loanId, null, corte, token);
            if (cargado is not { Listo: true })
                return (Credito, ErroresDeCiclosPagados.CodigoCredito, $"El crédito {numero} no se pudo leer: {cargado?.Error?.Message}");
            EstadoDelCredito estado;
            try
            {
                estado = MotorDeCartera.Reconstruir(cargado.Entrada!, corte);
            }
            catch (ReglaDeCarteraException ex)
            {
                return (Credito, ex.Problema.Codigo, ex.Problema.Mensaje);
            }
            if (estado.Plan is not { } plan || estado.EnUvr || cargado.Entrada!.Condiciones.Periodicidad != RepaymentPeriodicity.Monthly)
                return (Credito, ErroresDeCiclosPagados.CodigoCredito, $"El crédito {numero} no tiene un plan mensual en pesos: no se corre por esta plantilla.");
            var siguiente = plan.Cuotas.FirstOrDefault(q => q.Vencimiento > corte);
            if (siguiente is null)
                return (Credito, ErroresDeCiclosPagados.CodigoCiclos, $"El crédito {numero} no tiene cuotas que venzan después del corte.");
            var esperado = new DateOnly(siguiente.Vencimiento.Year, siguiente.Vencimiento.Month, 1);
            for (var i = 0; i < filas.Count; i++)
            {
                var mes = new DateOnly(filas[i].Anio, filas[i].Mes, 1);
                if (mes != esperado.AddMonths(i))
                    return (Ciclo, ErroresDeCiclosPagados.CodigoCiclos, string.Create(CultureInfo.InvariantCulture,
                        $"Los ciclos del crédito {numero} tienen que ser meses seguidos desde {esperado:yyyyMM}, el de su primera cuota sin vencer al corte (cuota {siguiente.Numero}, vence el {siguiente.Vencimiento:yyyy-MM-dd})."));
            }
            return null;
        }

        async Task RegistrarAsync(IReadOnlyList<CreditoACorrer> aCorrer, CancellationToken token)
        {
            var ahora = reloj.UtcNow;
            var usuario = actor.CentralUserId is { } central ? new UserRefV1 { CentralUserId = central, Name = actor.Clave } : null;
            var ids = aCorrer.Select(c => c.LoanId).ToList();
            var aperturas = (await db.LoanOperations.Where(o => ids.Contains(o.LoanId) && o.Kind == LoanOperationKind.OpeningBalance).ToListAsync(token))
                .ToDictionary(o => o.LoanId);
            var versiones = await db.RepaymentScheduleVersions.AsNoTracking().Where(v => ids.Contains(v.LoanId))
                .GroupBy(v => v.LoanId).Select(g => new { LoanId = g.Key, Ultima = g.Max(v => v.VersionNumber) }).ToDictionaryAsync(x => x.LoanId, x => x.Ultima, token);
            var reversas = new List<(CreditoCargado Cargado, AjusteDelCorte Ajuste)>();
            var corridos = new List<(CreditoACorrer Credito, CreditoCargado Cargado, LoanOperation Operacion, EntradaDeReconstruccion Entrada)>();
            var ajustesDeCausacion = new List<(CreditoCargado Cargado, IReadOnlyList<DiferenciaDeLibro> Diferencias)>();

            var controles = new Dictionary<int, LoanControl>();
            foreach (var c in aCorrer)
            {
                var credito = await db.Loans.FirstAsync(l => l.Id == c.LoanId, token);
                var control = await db.LoanControls.FirstAsync(x => x.LoanId == c.LoanId, token);
                controles[c.LoanId] = control;
                var corte = aperturas[c.LoanId].ValueDate;
                var marca = control.LastAccruedDate;
                // Hasta lo causado: si el ciclo diario ya corrió, la entrada trae el interés del período al corte de la activación.
                var cargado = await cargador.CargarAsync(c.LoanId, null, marca > corte ? marca : corte, token);
                if (cargado is not { Listo: true })
                {
                    c.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, ErroresDeCiclosPagados.CodigoCredito,
                        $"El crédito {credito.Number} no se pudo leer: {cargado?.Error?.Message}");
                    return;
                }

                var decision = new DecisionDeCiclosPagados
                {
                    Cycles = c.Filas.Select(f => new CicloPagado(string.Create(CultureInfo.InvariantCulture, $"{f.Anio:0000}{f.Mes:00}"), f.Valor, f.Nota)).ToList(),
                };
                var payload = decision.Serializar();
                var numero = await numerador.NumeroDeOperacionAsync(LoanOperationKind.PrepaidCyclesAtCutoff, PrefijoDeOperacion, token);
                var operacion = registro.RegistrarOperacion(control, ahora, sello => new LoanOperation
                {
                    LoanId = c.LoanId,
                    Kind = LoanOperationKind.PrepaidCyclesAtCutoff,
                    Number = numero,
                    Sequence = sello.Sequence,
                    ValueDate = corte,
                    AccountingDate = corte,
                    RegisteredAt = sello.RegisteredAt,
                    Amount = c.Filas.Sum(f => f.Valor ?? 0m),
                    ActorKind = actor.Kind,
                    ActorUserId = actor.UserId,
                    OriginUserCentralId = actor.CentralUserId,
                    IdempotencyKey = string.Create(CultureInfo.InvariantCulture, $"PrepaidCycles:{credito.PublicId:N}"),
                    Reason = Recortar($"Ciclos pagados en el sistema anterior ({string.Join(", ", decision.Cycles.Select(x => x.Cycle))})"),
                    Payload = payload,
                    InputsSha256 = TramoDeDesembolso.Sha256(payload),
                    RulesVersion = cargado.Vigentes.RulesVersion,
                });

                // El interés del período completo que sumó la activación (fuera del plan), por cuota y fecha: se reversa en la misma cuota y fecha. Se lee
                // de las filas, no de la entrada al corte: el ajuste está fechado el día de la activación, después del corte.
                var ajustes = (await db.LoanTransactions.AsNoTracking()
                        .Where(t => t.LoanId == c.LoanId && t.Kind == LoanTransactionKind.CutoverInterestAdjustment && t.ReversesTransactionId == null
                                    && t.InstallmentNumber != null)
                        .Select(t => new { t.ValueDate, Cuota = t.InstallmentNumber!.Value, t.Amount }).ToListAsync(token))
                    .GroupBy(t => (t.ValueDate, t.Cuota))
                    .Select(g => new AjusteDelCorte(g.Key.ValueDate, g.Key.Cuota, g.Sum(t => t.Amount), ahora)).Where(a => a.Monto > 0m).ToList();
                var entrada = CargadorDeReconstruccion.ConOperacion(cargado.Entrada!, operacion, decision.Contenido()) with
                {
                    AjustesDelCorte = [.. cargado.Entrada!.AjustesDelCorte, .. ajustes.Select(a => a with { Monto = -a.Monto })],
                };
                // Las reversas del interés del período van en el libro real como si ya estuvieran: así no salen otra vez como diferencia.
                var reversasDelLibro = ajustes.Select(a =>
                    new MovimientoDeLibro(a.Fecha, LoanTransactionKind.CutoverInterestAdjustment, LoanConcept.CurrentInterest, a.Cuota, -a.Monto)).ToList();
                EfectoEnElLibro efecto;
                try
                {
                    var libro = marca >= corte ? (await cargador.LibroAsync([c.LoanId], marca, token))[c.LoanId] : [];
                    efecto = EfectoEnElLibro.Calcular(cargado.Entrada!, entrada, CargadorDeReconstruccion.IdEnLaEntrada(operacion), corte, marca, libro,
                        reversasDelLibro);
                }
                catch (ReglaDeCarteraException ex)
                {
                    c.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, ex.Problema.Codigo, ex.Problema.Mensaje);
                    return;
                }
                var diferencias = efecto.Diferencias.Where(d => d.Diferencia != 0m).ToList();
                if (efecto.Propias.Count > 0 || diferencias.Any(d => !EsAjusteDeCausacion(d)))
                {
                    c.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, ErroresDeCiclosPagados.CodigoLibro,
                        $"Correr el plan del crédito {credito.Number} cambiaría hechos ya registrados (no sólo la causación): no se escribe nada.");
                    return;
                }
                reversas.AddRange(ajustes.Select(a => (cargado, a)));
                if (diferencias.Count > 0) ajustesDeCausacion.Add((cargado, diferencias));
                corridos.Add((c, cargado, operacion, entrada));
                registradas.Add((operacion, credito.Number, c.Filas.Count, ajustes.Sum(a => a.Monto)));
            }

            // La reversa del interés del período completo: una corrida ya terminada y su InteresDelCorte negativo, como la de la activación.
            if (reversas.Count > 0 || ajustesDeCausacion.Count > 0)
            {
                var dias = reversas.Select(r => r.Ajuste.Fecha).Concat(ajustesDeCausacion.SelectMany(a => a.Diferencias.Select(d => d.Dia))).ToList();
                var afectados = reversas.Select(r => r.Cargado.Credito.Id).Concat(ajustesDeCausacion.Select(a => a.Cargado.Credito.Id)).Distinct().Count();
                var corrida = new LendingProcessRun
                {
                    Kind = LendingProcessKind.CutoverRecalculation, ProcessDate = reloj.HoyLocal, Status = LendingProcessRunStatus.Completed,
                    RequestedByKind = actor.Kind, RequestedByUserId = actor.UserId, RequestedByCentralUserId = actor.CentralUserId, RequestedByName = actor.Clave,
                    ExecutionOrigin = "Ciclos pagados al corte (plantilla)",
                    Reason = "Reversa del interés del período al corte y de lo causado con el plan anterior de créditos con el ciclo ya pagado en el sistema anterior",
                    InformationCutoffAt = ahora, RequestedAt = ahora, StartedAt = ahora, FinishedAt = ahora, AffectedFrom = dias.Min(), AffectedTo = dias.Max(),
                    TotalLoans = afectados, ProcessedLoans = afectados, BatchCount = 1,
                };
                db.LendingProcessRuns.Add(corrida);
                await db.SaveChangesAsync(token);
                var datos = await partes.DatosAsync(reversas.Select(r => r.Cargado).Concat(ajustesDeCausacion.Select(a => a.Cargado))
                    .DistinctBy(x => x.Credito.Id), token);
                // Una tanda por día y por hecho: la llave única de las partes (corrida, tanda, sucursal, hecho) no lleva la fecha (2026-12-02: con dos
                // días causados después del corte, la tanda 1 de cada día chocaba).
                var tandas = 0;

                // Lo causado con el plan anterior después del corte: filas de ajuste de causación con su AjusteDeCausacionPorFechaValor, por día.
                foreach (var porDia in ajustesDeCausacion.SelectMany(a => a.Diferencias.Select(d => (a.Cargado, Diferencia: d))).GroupBy(x => x.Diferencia.Dia))
                {
                    var dia = porDia.Key;
                    var contable = await fechaContable.CalcularAsync(dia, token);
                    if (contable.IsFailure)
                    {
                        corridos[0].Credito.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, contable.Error.Code, contable.Error.Message);
                        return;
                    }
                    var origen = new OrigenDePartes(AccountingFactPartSource.CutoverRecalculation, corrida, null, new Dictionary<DateOnly, int> { [dia] = ++tandas },
                        usuario) { FechaDeRegistro = dia };
                    var afv = await partes.MasivasAsync(origen, porDia.GroupBy(x => x.Cargado.Credito.Id).Select(g => new LineaDeCausacion(datos[g.Key], dia,
                            g.Select(x => new MovimientoDeLibro(dia, LoanTransactionKind.AccrualAdjustment, x.Diferencia.Concepto, x.Diferencia.Cuota,
                                x.Diferencia.Diferencia)).ToList())).ToList(),
                        AjusteDeCausacionPorFechaValorV1.Type, ct: token);
                    if (afv.IsFailure)
                    {
                        corridos[0].Credito.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, afv.Error.Code, afv.Error.Message);
                        return;
                    }
                    foreach (var (cargadoDelDia, x) in porDia)
                        registro.RegistrarTransacciones(RegistroDeCartera.Diferencias(cargadoDelDia.Credito.Id, [x], null, corrida.Id, contable.Value, ahora,
                            afv.Value.Mensaje(cargadoDelDia.Credito.Id, dia, x.Concepto)));
                }

                foreach (var porFecha in reversas.GroupBy(r => r.Ajuste.Fecha))
                {
                    var fecha = porFecha.Key;
                    var contable = await fechaContable.CalcularAsync(fecha, token);
                    if (contable.IsFailure)
                    {
                        corridos[0].Credito.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, contable.Error.Code, contable.Error.Message);
                        return;
                    }
                    var origen = new OrigenDePartes(AccountingFactPartSource.CutoverRecalculation, corrida, null, new Dictionary<DateOnly, int> { [fecha] = ++tandas },
                        usuario) { FechaDeRegistro = fecha };
                    var idc = await partes.MasivasAsync(origen, porFecha.Select(r => new LineaDeCausacion(datos[r.Cargado.Credito.Id], fecha,
                        [new MovimientoDeLibro(fecha, LoanTransactionKind.CutoverInterestAdjustment, LoanConcept.CurrentInterest, r.Ajuste.Cuota, -r.Ajuste.Monto)]))
                        .ToList(), InteresDelCorteV1.Type, ct: token);
                    if (idc.IsFailure)
                    {
                        corridos[0].Credito.Filas[0].Fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.NumeroDeCredito, idc.Error.Code, idc.Error.Message);
                        return;
                    }
                    foreach (var r in porFecha)
                        registro.RegistrarReversoDelAjusteDelCorte(r.Cargado.Credito.Id, r.Ajuste.Cuota, r.Ajuste.Monto, fecha, corrida.Id, contable.Value, ahora,
                            idc.Value.Mensaje(r.Cargado.Credito.Id, fecha, LoanConcept.CurrentInterest));
                }
                corrida.BatchCount = tandas;
            }

            // La versión del plan corrido, vigente desde el corte.
            foreach (var (c, cargado, operacion, entrada) in corridos)
            {
                var corte = operacion.ValueDate;
                if (MotorDeCartera.Reconstruir(entrada, corte).Plan is { } plan)
                    registro.RegistrarPlanRegenerado(c.LoanId, versiones.GetValueOrDefault(c.LoanId) + 1, cargado.Vigentes, operacion, plan, entrada.Festivos, ahora,
                        null, corte);
            }

            // Si el ciclo diario ya corrió: una versión nueva de la posición de cada día causado después del corte (la que cambió).
            var causados = corridos.Where(x => controles[x.Credito.LoanId].LastAccruedDate > x.Operacion.ValueDate).ToList();
            if (causados.Count > 0)
            {
                var desde = causados.Min(x => x.Operacion.ValueDate).AddDays(1);
                var hasta = causados.Max(x => controles[x.Credito.LoanId].LastAccruedDate);
                var ultimas = await PosicionesDeCartera.UltimasAsync(db, causados.Select(x => x.Credito.LoanId).ToList(), desde, hasta, token);
                foreach (var (c, cargado, operacion, entrada) in causados)
                {
                    var control = controles[c.LoanId];
                    for (var dia = operacion.ValueDate.AddDays(1); dia <= control.LastAccruedDate; dia = dia.AddDays(1))
                    {
                        var u = ultimas.GetValueOrDefault((c.LoanId, dia));
                        if (u.Version == 0) continue;
                        registro.PosicionVersionada(control, MotorDeCartera.Reconstruir(entrada, dia), cargado.Credito, cargado.Vigentes, u.Version, u.Huella,
                            ahora);
                    }
                }
            }
        }

        async Task DespuesDeGuardarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            foreach (var (operacion, numero, ciclos, reversado) in registradas)
                await auditoria.EmitirOperacionRegistradaAsync(operacion.PublicId, operacion.Number, nameof(LoanOperationKind.PrepaidCyclesAtCutoff), new
                {
                    loan = numero, valueDate = operacion.ValueDate, cycles = ciclos, cutoverInterestReversed = reversado,
                }, token);
        }
    }

    private static (int Anio, int Mes)? Ciclo(FilaDeImportacion fila)
    {
        var texto = fila.Texto(PlantillaDeCiclosPagadosAlCorte.Columnas.Ciclo, 6)?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        if (texto.Length == 6 && int.TryParse(texto[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var anio)
            && int.TryParse(texto[4..], NumberStyles.None, CultureInfo.InvariantCulture, out var mes) && mes is >= 1 and <= 12 && anio >= 2000)
            return (anio, mes);
        fila.Error(PlantillaDeCiclosPagadosAlCorte.Columnas.Ciclo, ImportErrors.CellFormat, "El ciclo se escribe AAAAMM (por ejemplo 202612).");
        return null;
    }

    /// <summary>Lo que se corrige como ajuste de causación: ni hechos, ni saldo a favor, ni reparto de pagos, ni corrección monetaria.</summary>
    private static bool EsAjusteDeCausacion(DiferenciaDeLibro d) =>
        !d.DeHechos && !d.DePago && !d.DeCorreccionMonetaria && d.Concepto != LoanConcept.CreditBalance;

    private static string Recortar(string texto) => texto.Length > 200 ? texto[..200] : texto;
}
