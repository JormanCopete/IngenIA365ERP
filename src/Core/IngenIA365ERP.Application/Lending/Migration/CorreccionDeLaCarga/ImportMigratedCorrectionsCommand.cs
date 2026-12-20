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
using IngenIA365ERP.Application.Lending.AccrualProcesses;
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

namespace IngenIA365ERP.Application.Lending.Migration.CorreccionDeLaCarga;

// 2026-12-02 (pedido del dueño, COOFLOPAL): la carga de Cartera tomó el vencimiento de la obligación y no la fecha de primer descuento del plano, y cargó
// con la tasa de la línea las obligaciones de una línea sin interés (POLCEEXC). Con Cartera activada la carga no se repite: esta plantilla corrige cada
// crédito de la carga —primer vencimiento, tasa en cero e interés corriente cargado— y reversa lo que ya se causó de más. (nuevo)

/// <summary>La plantilla <c>lending.migrated-load-corrections</c>: una hoja «Datos», una fila por crédito. (nuevo)</summary>
public static class PlantillaDeCorreccionDeLaCarga
{
    public const string Clave = "lending.migrated-load-corrections";

    public static class Columnas
    {
        public const string Documento = "documento";
        public const string NumeroDeCredito = "numeroDeCredito";
        public const string PrimerVencimiento = "primerVencimiento";
        public const string SinInteresCorriente = "sinInteresCorriente";
        public const string QuitarInteresCargado = "quitarInteresCargado";
        public const string Observaciones = "observaciones";
    }

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, "Corrección de créditos de la carga", ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(Columnas.Documento, TipoDeValor.Texto, Obligatoria: true, Largo: 20, Reglas: "el documento del deudor del crédito", Ejemplo: "1098765432"),
            new(Columnas.NumeroDeCredito, TipoDeValor.Texto, Obligatoria: true, Largo: 30,
                Reglas: "llave; un crédito migrado y activo, con el número que tiene en Cartera, sin operaciones después de la carga", Ejemplo: "20-127798"),
            new(Columnas.PrimerVencimiento, TipoDeValor.Fecha,
                Reglas: "vacío = no cambia; si no, el vencimiento de la primera cuota del plan cargado, aunque se haya cargado vencida (posterior al corte); las siguientes, un mes después cada una",
                Ejemplo: "2027-01-06"),
            new(Columnas.SinInteresCorriente, TipoDeValor.SiNo,
                Reglas: "sí = la tasa corriente queda en cero desde el corte y se reversa el interés corriente causado desde entonces (la mora no cambia)",
                Ejemplo: "no"),
            new(Columnas.QuitarInteresCargado, TipoDeValor.SiNo,
                Reglas: "sí = sale el interés corriente (también en suspenso) que traía el saldo inicial, sin comprobante: la contadora ajusta la apertura",
                Ejemplo: "no"),
            new(Columnas.Observaciones, TipoDeValor.Texto, Largo: 200, Reglas: "nota libre", Ejemplo: ""),
        ]),
    ]);
}

/// <summary>
/// La decisión que guarda la operación <c>MigratedLoadCorrection</c> en su <c>Payload</c> y que la reconstrucción lee
/// (<see cref="ContenidoDeCorreccionDeLaCarga"/>). (nuevo)
/// </summary>
public sealed record DecisionDeCorreccionDeLaCarga
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DateOnly? FirstDueDate { get; init; }

    public bool ZeroRate { get; init; }

    public bool RemoveLoadedInterest { get; init; }

    public string? Note { get; init; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    public ContenidoDeCorreccionDeLaCarga Contenido() => new(FirstDueDate, RemoveLoadedInterest);

    public static DecisionDeCorreccionDeLaCarga? Leer(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Trim() == "{}") return null;
        try
        {
            return JsonSerializer.Deserialize<DecisionDeCorreccionDeLaCarga>(payload, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary><c>POST /api/lending/migration/load-corrections/import?mode=review|apply</c>, con <c>Lending.Migration.Load</c>. (nuevo)</summary>
public sealed record ImportMigratedCorrectionsCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportMigratedCorrectionsCommandValidator : AbstractValidator<ImportMigratedCorrectionsCommand>
{
    public ImportMigratedCorrectionsCommandValidator()
    {
        RuleFor(x => x.File).NotNull();
        RuleFor(x => x.Reason).MaximumLength(ValidadorConMotivo<ImportMigratedCorrectionsCommand>.LargoMaximo);
    }
}

/// <summary>Los errores de la plantilla de corrección de la carga. (nuevo)</summary>
public static class ErroresDeCorreccionDeLaCarga
{
    public const string CodigoCartera = "Lending.MigratedCorrection.LendingNotActivated";
    public const string CodigoCredito = "Lending.MigratedCorrection.LoanNotEligible";
    public const string CodigoDeudor = "Lending.MigratedCorrection.DebtorMismatch";
    public const string CodigoNada = "Lending.MigratedCorrection.NothingToCorrect";
    public const string CodigoFecha = "Lending.MigratedCorrection.FirstDueDateInvalid";
    public const string CodigoLibro = "Lending.MigratedCorrection.LedgerChanged";

    public static Error CarteraSinActivar() =>
        new(CodigoCartera, "Cartera no está activada: los créditos de la carga se corrigen en la carga de migración, no en esta plantilla.");
}

/// <summary>
/// La corrección de créditos de la carga sobre el ejecutor común (<see cref="EjecutorDeImportacion"/>: revisión previa, todo o nada, errores por fila y
/// columna). Reglas, por crédito:
/// <list type="bullet">
/// <item>migrado, activo, en pesos, con el documento de su deudor y <b>sin ninguna operación después del saldo inicial</b> (un pago anulado y su reverso
/// no cuentan); al menos una corrección;</item>
/// <item>el primer vencimiento nuevo es posterior al corte (no se crea mora hacia atrás); con varias cuotas pendientes, el crédito es mensual;</item>
/// <item>aplicar escribe por <see cref="RegistroDeCartera"/> la operación <c>MigratedLoadCorrection</c> fechada al corte; con «sin interés corriente», la
/// versión de condiciones <c>CutoverCorrection</c> con la tasa en cero (rige desde el corte en toda la reconstrucción) y la reversa del interés del
/// período al corte (<c>InteresDelCorte</c> negativo, como los ciclos pagados); con «quitar el interés cargado», las filas <c>OpeningBalance</c> negativas
/// de la operación, <b>sin hecho contable</b> (el saldo inicial tampoco lo tuvo: lo ajusta la contadora, como la anulación de la carga);</item>
/// <item>lo causado de más después del corte se corrige con filas de ajuste de causación y su <c>AjusteDeCausacionPorFechaValor</c>; cualquier otra
/// diferencia con el libro (hechos, saldo a favor, pagos) no se escribe;</item>
/// <item>la versión del plan corregido vigente desde el corte y las posiciones de los días causados.</item>
/// </list>
/// </summary>
public sealed class ImportMigratedCorrectionsCommandHandler(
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
    IDateTimeService reloj) : IRequestHandler<ImportMigratedCorrectionsCommand, Result<ImportResultDto>>
{
    public const string PrefijoDeOperacion = "CCG-";

    private const string ColCredito = PlantillaDeCorreccionDeLaCarga.Columnas.NumeroDeCredito;

    private sealed record FilaLeida(FilaDeImportacion Fila, int LoanId, DecisionDeCorreccionDeLaCarga Decision);

    public async Task<Result<ImportResultDto>> Handle(ImportMigratedCorrectionsCommand request, CancellationToken ct)
    {
        var activada = await db.LendingSetups.AsNoTracking().AnyAsync(s => s.Id == LendingSetup.IdDeLaFilaUnica && s.ActivationDate != null, ct);
        if (!activada) return Result.Failure<ImportResultDto>(ErroresDeCorreccionDeLaCarga.CarteraSinActivar());
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is null) return Result.Failure<ImportResultDto>(ErroresDeGobierno.SinUsuario());
        var registradas = new List<(LoanOperation Operacion, string Numero, DecisionDeCorreccionDeLaCarga Decision, decimal Interes)>();

        return await ejecutor.EjecutarAsync(PlantillaDeCorreccionDeLaCarga.Definicion, request, ProcesarAsync, ct, DespuesDeGuardarAsync);

        async Task ProcesarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            var numeros = ctx.Datos.Filas.Select(f => f.Texto(ColCredito, 30)?.Trim()).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            var creditos = await db.Loans.AsNoTracking().Where(l => numeros.Contains(l.Number) && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Number, StringComparer.Ordinal, token);
            var deudores = creditos.Values.Select(c => c.DebtorPersonId).Distinct().ToList();
            var documentos = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => deudores.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.TaxId, token);

            var leidas = new List<FilaLeida>();
            foreach (var fila in ctx.Datos.Filas)
            {
                var documento = fila.Texto(PlantillaDeCorreccionDeLaCarga.Columnas.Documento, 20)?.Trim();
                var numero = fila.Texto(ColCredito, 30)?.Trim();
                var vence = fila.Fecha(PlantillaDeCorreccionDeLaCarga.Columnas.PrimerVencimiento);
                var sinInteres = fila.SiNo(PlantillaDeCorreccionDeLaCarga.Columnas.SinInteresCorriente);
                var quitar = fila.SiNo(PlantillaDeCorreccionDeLaCarga.Columnas.QuitarInteresCargado);
                var nota = fila.Texto(PlantillaDeCorreccionDeLaCarga.Columnas.Observaciones, 200)?.Trim();
                if (numero is null || documento is null || fila.TieneErrores) continue;
                if (vence is null && !sinInteres && !quitar)
                {
                    fila.Error(ColCredito, ErroresDeCorreccionDeLaCarga.CodigoNada,
                        $"La fila del crédito {numero} no corrige nada: escriba el primer vencimiento o marque «sin interés corriente» o «quitar el interés cargado».");
                    continue;
                }
                if (!creditos.TryGetValue(numero, out var credito) || credito.Origin != LoanOrigin.Migration
                    || credito.Status is not (LoanStatus.Active or LoanStatus.PaidOff))
                {
                    fila.Error(ColCredito, ErroresDeCorreccionDeLaCarga.CodigoCredito, $"El crédito {numero} no existe o no es un crédito migrado, vigente o cancelado.");
                    continue;
                }
                if (!string.Equals(documentos.GetValueOrDefault(credito.DebtorPersonId), documento, StringComparison.Ordinal))
                {
                    fila.Error(PlantillaDeCorreccionDeLaCarga.Columnas.Documento, ErroresDeCorreccionDeLaCarga.CodigoDeudor,
                        $"El documento {documento} no es el del deudor del crédito {numero}.");
                    continue;
                }
                if (!ctx.Datos.LlaveUnica(fila, numero, ColCredito) || fila.TieneErrores) continue;
                var decision = new DecisionDeCorreccionDeLaCarga
                {
                    FirstDueDate = vence, ZeroRate = sinInteres, RemoveLoadedInterest = quitar, Note = string.IsNullOrWhiteSpace(nota) ? null : nota,
                };
                if (await ProblemaAsync(credito.Id, numero, decision, token) is { } p)
                {
                    fila.Error(p.Columna, p.Codigo, p.Mensaje);
                    continue;
                }
                leidas.Add(new FilaLeida(fila, credito.Id, decision));
                ctx.Registrar(fila, numero, AccionDeImportacion.Update);
            }

            if (ctx.Modo != ModoDeImportacion.Apply || ctx.HayErrores || leidas.Count == 0) return;

            await cerrojo.TomarSetupAsync(exclusivo: false, token);
            await cerrojo.BloquearCreditosAsync(leidas.Select(c => c.LoanId).OrderBy(i => i).ToList(), ModoDeEspera.Esperar, token);
            await RegistrarAsync(leidas, token);
        }

        // La validación de un crédito (también en la revisión): nula si se puede corregir.
        async Task<(string Columna, string Codigo, string Mensaje)?> ProblemaAsync(int loanId, string numero, DecisionDeCorreccionDeLaCarga d,
            CancellationToken token)
        {
            var operaciones = await db.LoanOperations.AsNoTracking()
                .Where(o => o.LoanId == loanId && o.ReversedByOperationId == null && o.ReversesOperationId == null)
                .Select(o => new { o.Kind, o.ValueDate }).ToListAsync(token);
            // 2026-12-02: los pagos sí se admiten (su reparto se corrige con PagoRedistribuidoPorValorNacional); cualquier otra operación no.
            if (operaciones.Count(o => o.Kind == LoanOperationKind.OpeningBalance) != 1
                || operaciones.Any(o => o.Kind is not (LoanOperationKind.OpeningBalance or LoanOperationKind.Payment or LoanOperationKind.MigratedLoadCorrection)))
                return (ColCredito, ErroresDeCorreccionDeLaCarga.CodigoCredito,
                    $"El crédito {numero} ya tiene operaciones después de la carga distintas de pagos y correcciones de la carga (novedades, condonaciones, ciclos pagados al corte): se corrige por novedad o condonación.");
            var corte = operaciones.Single(o => o.Kind == LoanOperationKind.OpeningBalance).ValueDate;
            var cargado = await cargador.CargarAsync(loanId, null, corte, token);
            if (cargado is not { Listo: true })
                return (ColCredito, ErroresDeCorreccionDeLaCarga.CodigoCredito, $"El crédito {numero} no se pudo leer: {cargado?.Error?.Message}");
            EstadoDelCredito estado;
            try
            {
                estado = MotorDeCartera.Reconstruir(cargado.Entrada!, corte);
            }
            catch (ReglaDeCarteraException ex)
            {
                return (ColCredito, ex.Problema.Codigo, ex.Problema.Mensaje);
            }
            if (estado.Plan is not { } plan || estado.EnUvr)
                return (ColCredito, ErroresDeCorreccionDeLaCarga.CodigoCredito, $"El crédito {numero} no tiene un plan en pesos: no se corrige por esta plantilla.");
            if (d.FirstDueDate is { } fecha)
            {
                try
                {
                    InterpreteDeCorreccionDeLaCarga.Correr(plan, fecha, cargado.Entrada!.Condiciones, AmortizationSystem.LevelPayment, null);
                }
                catch (ReglaDeCarteraException ex)
                {
                    return (PlantillaDeCorreccionDeLaCarga.Columnas.PrimerVencimiento, ErroresDeCorreccionDeLaCarga.CodigoFecha,
                        $"Crédito {numero}: {ex.Problema.Mensaje}");
                }
            }
            return null;
        }

        async Task RegistrarAsync(IReadOnlyList<FilaLeida> filas, CancellationToken token)
        {
            var ahora = reloj.UtcNow;
            var usuario = actor.CentralUserId is { } central ? new UserRefV1 { CentralUserId = central, Name = actor.Clave } : null;
            var ids = filas.Select(c => c.LoanId).ToList();
            var aperturas = (await db.LoanOperations.Where(o => ids.Contains(o.LoanId) && o.Kind == LoanOperationKind.OpeningBalance).ToListAsync(token))
                .ToDictionary(o => o.LoanId);
            var planes = await db.RepaymentScheduleVersions.AsNoTracking().Where(v => ids.Contains(v.LoanId))
                .GroupBy(v => v.LoanId).Select(g => new { LoanId = g.Key, Ultima = g.Max(v => v.VersionNumber) }).ToDictionaryAsync(x => x.LoanId, x => x.Ultima, token);
            var condicionesVigentes = (await db.LoanTermsVersions.AsNoTracking().Where(t => ids.Contains(t.LoanId)).ToListAsync(token))
                .GroupBy(t => t.LoanId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.VersionNumber).Last());
            var reversas = new List<(CreditoCargado Cargado, AjusteDelCorte Ajuste)>();
            var corregidos = new List<(FilaLeida Fila, CreditoCargado Cargado, LoanOperation Operacion, EntradaDeReconstruccion Entrada,
                LoanTermsVersion? Condiciones)>();
            var ajustesDeCausacion = new List<(CreditoCargado Cargado, IReadOnlyList<DiferenciaDeLibro> Diferencias)>();
            var repartos = new List<(CreditoCargado Cargado, IReadOnlyList<DiferenciaDeLibro> Diferencias)>();
            var cancelados = new List<(Loan Credito, DateOnly Fecha)>();
            var propias = new List<(int LoanId, LoanOperation Operacion, MovimientoDeLibro Fila)>();
            var controles = new Dictionary<int, LoanControl>();

            foreach (var c in filas)
            {
                var credito = await db.Loans.FirstAsync(l => l.Id == c.LoanId, token);
                var control = await db.LoanControls.FirstAsync(x => x.LoanId == c.LoanId, token);
                controles[c.LoanId] = control;
                var apertura = aperturas[c.LoanId];
                var corte = apertura.ValueDate;
                var marca = control.LastAccruedDate;
                var cargado = await cargador.CargarAsync(c.LoanId, null, marca > corte ? marca : corte, token);
                if (cargado is not { Listo: true })
                {
                    c.Fila.Error(ColCredito, ErroresDeCorreccionDeLaCarga.CodigoCredito, $"El crédito {credito.Number} no se pudo leer: {cargado?.Error?.Message}");
                    return;
                }

                // La tasa en cero: una versión de condiciones CutoverCorrection vigente desde el corte (la reconstrucción la toma desde el origen).
                LoanTermsVersion? nuevas = null;
                var vigentes = condicionesVigentes[c.LoanId];
                // Sólo si la tasa no está ya en cero (una corrección anterior): volver a corregir completa lo que faltó sin otra versión de condiciones.
                if (c.Decision.ZeroRate && ((vigentes.AnnualRate ?? 0m) != 0m || (vigentes.MonthlyRate ?? 0m) != 0m))
                {
                    nuevas = RecalculoDelCorte.CondicionesCorregidas(vigentes, vigentes.VersionNumber + 1, apertura.Id, corte, ahora, 0m);
                }

                var payload = c.Decision.Serializar();
                var numero = await numerador.NumeroDeOperacionAsync(LoanOperationKind.MigratedLoadCorrection, PrefijoDeOperacion, token);
                var operacion = registro.RegistrarOperacion(control, ahora, sello => new LoanOperation
                {
                    LoanId = c.LoanId,
                    Kind = LoanOperationKind.MigratedLoadCorrection,
                    Number = numero,
                    Sequence = sello.Sequence,
                    ValueDate = corte,
                    AccountingDate = corte,
                    RegisteredAt = sello.RegisteredAt,
                    Amount = 0m,
                    ActorKind = actor.Kind,
                    ActorUserId = actor.UserId,
                    OriginUserCentralId = actor.CentralUserId,
                    IdempotencyKey = string.Create(CultureInfo.InvariantCulture, $"MigratedCorrection:{credito.PublicId:N}:{numero}"),
                    Reason = Recortar("Corrección de la carga: " + string.Join("; ", Que(c.Decision))
                                      + (request.Reason is { Length: > 0 } motivo ? $" ({motivo})" : string.Empty)),
                    Payload = payload,
                    InputsSha256 = TramoDeDesembolso.Sha256(payload),
                    RulesVersion = cargado.Vigentes.RulesVersion,
                });

                // El interés del período completo que sumó la activación (fuera del plan): con la tasa en cero se reversa en la misma cuota y fecha.
                var ajustes = !c.Decision.ZeroRate
                    ? []
                    : (await db.LoanTransactions.AsNoTracking()
                            .Where(t => t.LoanId == c.LoanId && t.Kind == LoanTransactionKind.CutoverInterestAdjustment && t.ReversesTransactionId == null
                                        && t.InstallmentNumber != null)
                            .Select(t => new { t.ValueDate, Cuota = t.InstallmentNumber!.Value, t.Amount }).ToListAsync(token))
                        .GroupBy(t => (t.ValueDate, t.Cuota))
                        .Select(g => new AjusteDelCorte(g.Key.ValueDate, g.Key.Cuota, g.Sum(t => t.Amount), ahora)).Where(a => a.Monto > 0m).ToList();
                var conOperacion = CargadorDeReconstruccion.ConOperacion(cargado.Entrada!, operacion, c.Decision.Contenido());
                var entrada = conOperacion with
                {
                    Condiciones = nuevas is null ? conOperacion.Condiciones : CargadorDeReconstruccion.ConLaCorreccionDelCorte(conOperacion.Condiciones, [nuevas]),
                    AjustesDelCorte = [.. conOperacion.AjustesDelCorte, .. ajustes.Select(a => a with { Monto = -a.Monto })],
                };
                var reversasDelLibro = ajustes.Select(a =>
                    new MovimientoDeLibro(a.Fecha, LoanTransactionKind.CutoverInterestAdjustment, LoanConcept.CurrentInterest, a.Cuota, -a.Monto)).ToList();
                EfectoEnElLibro efecto;
                IReadOnlyList<MovimientoDeLibro> libro;
                try
                {
                    libro = marca >= corte ? (await cargador.LibroAsync([c.LoanId], marca, token))[c.LoanId] : [];
                    efecto = EfectoEnElLibro.Calcular(cargado.Entrada!, entrada, CargadorDeReconstruccion.IdEnLaEntrada(operacion), corte, marca, libro,
                        reversasDelLibro);
                }
                catch (ReglaDeCarteraException ex)
                {
                    c.Fila.Error(ColCredito, ex.Problema.Codigo, ex.Problema.Mensaje);
                    return;
                }
                // 2026-12-02: el reparto de los pagos se compara aparte (como el recálculo del corte y la corrección de un valor nacional): el interés que un
                // pago cubrió y ya no se debe es una diferencia de su reparto (PagoRedistribuidoPorValorNacional), no un hecho distinto.
                var diferencias = marca < corte
                    ? []
                    : new LibroTeorico(efecto.Despues.Libro.Movimientos.Where(m => m.Dia >= corte && m.Dia <= marca))
                        .DiferenciasSeparandoLaCorreccionMonetaria(libro.Where(m => m.Dia >= corte && m.Dia <= marca)
                            .Concat(efecto.Propias.Where(m => m.Dia <= marca))
                            .Concat(reversasDelLibro.Where(m => m.Dia >= corte && m.Dia <= marca)).ToList(), marca, separarPagos: true)
                        .Where(d => d.Diferencia != 0m).ToList();
                if (efecto.Propias.Any(m => m.Clase != LoanTransactionKind.OpeningBalance) || diferencias.Any(d => !EsAjusteDeCausacion(d) && !EsReparto(d)))
                {
                    c.Fila.Error(ColCredito, ErroresDeCorreccionDeLaCarga.CodigoLibro,
                        $"Corregir el crédito {credito.Number} cambiaría hechos ya registrados (no sólo la causación y el reparto de sus pagos): no se escribe nada. "
                        + string.Join("; ", efecto.Propias.Where(m => m.Clase != LoanTransactionKind.OpeningBalance).Select(m => $"{m.Clase} {m.Concepto} {m.Monto}")
                            .Concat(diferencias.Where(d => !EsAjusteDeCausacion(d) && !EsReparto(d)).Select(d => $"{d.Concepto} cuota {d.Cuota} {d.Dia:yyyy-MM-dd} {d.Diferencia} (hechos {d.DeHechos}, pago {d.DePago})"))));
                    return;
                }
                propias.AddRange(efecto.Propias.Select(m => (c.LoanId, operacion, m)));
                reversas.AddRange(ajustes.Select(a => (cargado, a)));
                var deCausacion = diferencias.Where(EsAjusteDeCausacion).ToList();
                var deReparto = diferencias.Where(EsReparto).ToList();
                // Lo recibido no cambia: si sin el interés quitado el pago cubre menos de lo que se debía, lo que sobra de él queda a favor del deudor
                // (en el mismo PagoRedistribuidoPorValorNacional, como la corrección de un valor nacional), el día del pago.
                var sobra = LibroTeorico.DescuadreDelReparto(deReparto);
                if (sobra > 0m)
                    deReparto.Add(new DiferenciaDeLibro(deReparto.Max(x => x.Dia), LoanConcept.CreditBalance, null, 0m, sobra) { DePago = true, DeHechos = true });
                if (deCausacion.Count > 0) ajustesDeCausacion.Add((cargado, deCausacion));
                if (deReparto.Count > 0) repartos.Add((cargado, deReparto));
                // 2026-12-02: si sin el interés quitado los pagos cubren todo lo que se debe, el crédito queda cancelado el día de su último pago.
                if (credito.Status == LoanStatus.Active && deReparto.Count > 0 && Deuda(efecto.Despues) == 0m)
                    cancelados.Add((credito, await db.LoanOperations.AsNoTracking()
                        .Where(o => o.LoanId == c.LoanId && o.Kind == LoanOperationKind.Payment && o.ReversedByOperationId == null)
                        .MaxAsync(o => o.ValueDate, token)));
                corregidos.Add((c, cargado, operacion, entrada, nuevas));
                registradas.Add((operacion, credito.Number, c.Decision,
                    ajustes.Sum(a => a.Monto) - diferencias.Where(d => d.Concepto == LoanConcept.CurrentInterest).Sum(d => d.Diferencia)
                    - efecto.Propias.Sum(m => m.Monto)));
            }

            // Las condiciones con la tasa en cero (después de la operación: cuelgan de la carga, como la corrección de la tasa del corte).
            foreach (var (_, _, _, _, nuevas) in corregidos)
                if (nuevas is not null) registro.RegistrarVersionDeCondiciones(nuevas);

            // El interés cargado que sale: filas OpeningBalance negativas de la operación, sin hecho contable.
            foreach (var (loanId, operacion, fila) in propias)
                registro.RegistrarTransacciones([RegistroDeCartera.FilaDeCorreccionDeLaCarga(loanId, fila, operacion, operacion.AccountingDate, ahora)]);

            if (reversas.Count > 0 || ajustesDeCausacion.Count > 0 || repartos.Count > 0)
            {
                var dias = reversas.Select(r => r.Ajuste.Fecha).Concat(ajustesDeCausacion.Concat(repartos).SelectMany(a => a.Diferencias.Select(d => d.Dia))).ToList();
                var afectados = reversas.Select(r => r.Cargado.Credito.Id).Concat(ajustesDeCausacion.Concat(repartos).Select(a => a.Cargado.Credito.Id))
                    .Distinct().Count();
                var corrida = new LendingProcessRun
                {
                    Kind = LendingProcessKind.CutoverRecalculation, ProcessDate = reloj.HoyLocal, Status = LendingProcessRunStatus.Completed,
                    RequestedByKind = actor.Kind, RequestedByUserId = actor.UserId, RequestedByCentralUserId = actor.CentralUserId, RequestedByName = actor.Clave,
                    ExecutionOrigin = "Corrección de créditos de la carga (plantilla)",
                    Reason = "Reversa del interés del período al corte y de lo causado de más en créditos de la carga corregidos",
                    InformationCutoffAt = ahora, RequestedAt = ahora, StartedAt = ahora, FinishedAt = ahora, AffectedFrom = dias.Min(), AffectedTo = dias.Max(),
                    TotalLoans = afectados, ProcessedLoans = afectados, BatchCount = 1,
                };
                db.LendingProcessRuns.Add(corrida);
                await db.SaveChangesAsync(token);
                var datos = await partes.DatosAsync(reversas.Select(r => r.Cargado).Concat(ajustesDeCausacion.Concat(repartos).Select(a => a.Cargado))
                    .DistinctBy(x => x.Credito.Id), token);
                // Una tanda por día y por hecho: la llave única de las partes (corrida, tanda, sucursal, hecho) no lleva la fecha.
                var tandas = 0;
                foreach (var porDia in ajustesDeCausacion.SelectMany(a => a.Diferencias.Select(d => (a.Cargado, Diferencia: d))).GroupBy(x => x.Diferencia.Dia))
                {
                    var dia = porDia.Key;
                    var contable = await fechaContable.CalcularAsync(dia, token);
                    if (contable.IsFailure)
                    {
                        corregidos[0].Fila.Fila.Error(ColCredito, contable.Error.Code, contable.Error.Message);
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
                        corregidos[0].Fila.Fila.Error(ColCredito, afv.Error.Code, afv.Error.Message);
                        return;
                    }
                    foreach (var (cargadoDelDia, x) in porDia)
                        registro.RegistrarTransacciones(RegistroDeCartera.Diferencias(cargadoDelDia.Credito.Id, [x], null, corrida.Id, contable.Value, ahora,
                            afv.Value.Mensaje(cargadoDelDia.Credito.Id, dia, x.Concepto)));
                }

                // El reparto de los pagos que cambió (el interés quitado pasa a capital o a saldo a favor): PagoRedistribuidoPorValorNacional, por día valor,
                // como el recálculo del corte.
                foreach (var porDia in repartos.SelectMany(a => a.Diferencias.Select(d => (a.Cargado, Diferencia: d))).GroupBy(x => x.Diferencia.Dia))
                {
                    var dia = porDia.Key;
                    var contable = await fechaContable.CalcularAsync(dia, token);
                    if (contable.IsFailure)
                    {
                        corregidos[0].Fila.Fila.Error(ColCredito, contable.Error.Code, contable.Error.Message);
                        return;
                    }
                    var origen = new OrigenDePartes(AccountingFactPartSource.CutoverRecalculation, corrida, null, new Dictionary<DateOnly, int> { [dia] = ++tandas },
                        usuario) { FechaDeRegistro = dia };
                    var prn = await partes.MasivasAsync(origen, porDia.GroupBy(x => x.Cargado.Credito.Id).Select(g => new LineaDeCausacion(datos[g.Key], dia,
                            g.Select(x => new MovimientoDeLibro(dia, LoanTransactionKind.PaymentReallocation, x.Diferencia.Concepto, x.Diferencia.Cuota,
                                x.Diferencia.Diferencia)).ToList())).ToList(),
                        PagoRedistribuidoPorValorNacionalV1.Type, ct: token);
                    if (prn.IsFailure)
                    {
                        corregidos[0].Fila.Fila.Error(ColCredito, prn.Error.Code, prn.Error.Message);
                        return;
                    }
                    registro.RegistrarTransacciones(porDia.Select(x => RegistroDeCartera.DiferenciaDeReparto(x.Cargado.Credito.Id, x.Diferencia, corrida.Id,
                        contable.Value, ahora, prn.Value.Mensaje(x.Cargado.Credito.Id, dia, x.Diferencia.Concepto))).ToList());
                }

                foreach (var porFecha in reversas.GroupBy(r => r.Ajuste.Fecha))
                {
                    var fecha = porFecha.Key;
                    var contable = await fechaContable.CalcularAsync(fecha, token);
                    if (contable.IsFailure)
                    {
                        corregidos[0].Fila.Fila.Error(ColCredito, contable.Error.Code, contable.Error.Message);
                        return;
                    }
                    var origen = new OrigenDePartes(AccountingFactPartSource.CutoverRecalculation, corrida, null, new Dictionary<DateOnly, int> { [fecha] = ++tandas },
                        usuario) { FechaDeRegistro = fecha };
                    var idc = await partes.MasivasAsync(origen, porFecha.Select(r => new LineaDeCausacion(datos[r.Cargado.Credito.Id], fecha,
                        [new MovimientoDeLibro(fecha, LoanTransactionKind.CutoverInterestAdjustment, LoanConcept.CurrentInterest, r.Ajuste.Cuota, -r.Ajuste.Monto)]))
                        .ToList(), InteresDelCorteV1.Type, ct: token);
                    if (idc.IsFailure)
                    {
                        corregidos[0].Fila.Fila.Error(ColCredito, idc.Error.Code, idc.Error.Message);
                        return;
                    }
                    foreach (var r in porFecha)
                        registro.RegistrarReversoDelAjusteDelCorte(r.Cargado.Credito.Id, r.Ajuste.Cuota, r.Ajuste.Monto, fecha, corrida.Id, contable.Value, ahora,
                            idc.Value.Mensaje(r.Cargado.Credito.Id, fecha, LoanConcept.CurrentInterest));
                }
                corrida.BatchCount = tandas;
            }

            // La versión del plan corregido, vigente desde el corte, con las condiciones que rigen (la tasa en cero si cambió).
            foreach (var (c, cargado, operacion, entrada, nuevas) in corregidos)
            {
                var corte = operacion.ValueDate;
                if (MotorDeCartera.Reconstruir(entrada, corte).Plan is { } plan)
                    registro.RegistrarPlanRegenerado(c.LoanId, planes.GetValueOrDefault(c.LoanId) + 1, nuevas ?? cargado.Vigentes, operacion, plan,
                        entrada.Festivos, ahora, null, corte);
            }

            // El crédito que sin el interés quitado quedó pagado del todo pasa a cancelado.
            foreach (var (credito, fecha) in cancelados)
                RegistroDeCartera.CambiarEstado(credito, LoanStatus.PaidOff, fecha, "Cancelado al corregir la carga: sin el interés que no se debía cobrar, sus pagos cubren todo.");

            // Si el ciclo diario ya corrió: una versión nueva de la posición de cada día causado después del corte.
            var causados = corregidos.Where(x => controles[x.Fila.LoanId].LastAccruedDate > x.Operacion.ValueDate).ToList();
            if (causados.Count > 0)
            {
                var desde = causados.Min(x => x.Operacion.ValueDate).AddDays(1);
                var hasta = causados.Max(x => controles[x.Fila.LoanId].LastAccruedDate);
                var ultimas = await PosicionesDeCartera.UltimasAsync(db, causados.Select(x => x.Fila.LoanId).ToList(), desde, hasta, token);
                foreach (var (c, cargado, operacion, entrada, nuevas) in causados)
                {
                    var control = controles[c.LoanId];
                    for (var dia = operacion.ValueDate.AddDays(1); dia <= control.LastAccruedDate; dia = dia.AddDays(1))
                    {
                        var u = ultimas.GetValueOrDefault((c.LoanId, dia));
                        if (u.Version == 0) continue;
                        registro.PosicionVersionada(control, MotorDeCartera.Reconstruir(entrada, dia), cargado.Credito, nuevas ?? cargado.Vigentes, u.Version,
                            u.Huella, ahora);
                    }
                }
            }
        }

        async Task DespuesDeGuardarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            foreach (var (operacion, numero, d, interes) in registradas)
                await auditoria.EmitirOperacionRegistradaAsync(operacion.PublicId, operacion.Number, nameof(LoanOperationKind.MigratedLoadCorrection), new
                {
                    loan = numero, valueDate = operacion.ValueDate, firstDueDate = d.FirstDueDate, zeroRate = d.ZeroRate,
                    removeLoadedInterest = d.RemoveLoadedInterest, currentInterestRemoved = interes, note = d.Note,
                }, token);
        }
    }

    private static IEnumerable<string> Que(DecisionDeCorreccionDeLaCarga d)
    {
        if (d.FirstDueDate is { } f) yield return string.Create(CultureInfo.InvariantCulture, $"primer vencimiento {f:yyyy-MM-dd}");
        if (d.ZeroRate) yield return "sin interés corriente";
        if (d.RemoveLoadedInterest) yield return "sin el interés cargado";
    }

    /// <summary>2026-12-02: el reparto de un pago que cambió (sin corrección monetaria): va en <c>PagoRedistribuidoPorValorNacional</c>.</summary>
    private static bool EsReparto(DiferenciaDeLibro d) => d.DePago && !d.DeCorreccionMonetaria;

    /// <summary>Lo que el deudor debe en el estado: todo saldo positivo salvo el anticipo y el saldo a favor.</summary>
    private static decimal Deuda(EstadoDelCredito estado) =>
        estado.Saldos.Where(s => s.Concepto is not (LoanConcept.Advance or LoanConcept.CreditBalance)).Sum(s => Math.Max(0m, s.Valor));

    /// <summary>Lo que se corrige como ajuste de causación: ni hechos, ni saldo a favor, ni reparto de pagos, ni corrección monetaria.</summary>
    private static bool EsAjusteDeCausacion(DiferenciaDeLibro d) =>
        !d.DeHechos && !d.DePago && !d.DeCorreccionMonetaria && d.Concepto != LoanConcept.CreditBalance;

    private static string Recortar(string texto) => texto.Length > 200 ? texto[..200] : texto;
}
