using System.Globalization;
using System.Text.Json;
using FluentValidation;
using IngenIA365ERP.Application.Common.Audit;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Lending.Accrual;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Lending.Engine;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Application.Lending.Payments;
using IngenIA365ERP.Domain.Entities.Lending.Configuration;
using IngenIA365ERP.Domain.Entities.Lending.Loans;
using IngenIA365ERP.Domain.Entities.Lending.Operations;
using IngenIA365ERP.Domain.Entities.Lending.Transactions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using IngenIA365ERP.Domain.Lending.Schedules;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Migration.AnticiposAlCorte;

// 2026-11-29 (pedido del dueño): las cuotas que el deudor pagó por adelantado en el sistema anterior y que la carga de
// migración no trajo. La carga ya está activada y no admite cambios; esta plantilla deja el anticipo en el crédito igual que si la carga lo hubiera
// traído: una operación AdvanceAtCutoff por crédito con +Advance por cuota, sin hechos contables (Contabilidad ya tiene ese pasivo en la apertura).
// El día que vence cada cuota, el paso de anticipos del ciclo diario la cubre: no queda vencida, la caja no la cobra y nómina no la descuenta. (nuevo)

/// <summary>La plantilla <c>lending.advances-at-cutoff</c>: una hoja «Datos», una fila por cuota pagada por adelantado. (nuevo)</summary>
public static class PlantillaDeAnticiposAlCorte
{
    public const string Clave = "lending.advances-at-cutoff";

    public static class Columnas
    {
        public const string Documento = "documento";
        public const string NumeroDeCredito = "numeroDeCredito";
        public const string Ciclo = "ciclo";
        public const string Cuota = "cuota";
        public const string Valor = "valor";
        public const string Observaciones = "observaciones";
    }

    public static DefinicionDePlantilla Definicion { get; } = new(Clave, "Anticipos de cuotas al corte", ModuloDeAuditoria.Lending,
    [
        new HojaDePlantilla("Datos",
        [
            new(Columnas.Documento, TipoDeValor.Texto, Obligatoria: true, Largo: 20, Reglas: "el documento del deudor del crédito", Ejemplo: "1098765432"),
            new(Columnas.NumeroDeCredito, TipoDeValor.Texto, Obligatoria: true, Largo: 30,
                Reglas: "llave con la cuota; un crédito migrado y activo, con el número que tiene en Cartera", Ejemplo: "CR-000123"),
            new(Columnas.Ciclo, TipoDeValor.Texto, Largo: 6,
                Reglas: "AAAAMM: la cuota del plan que vence en ese mes; obligatorio si no viene la cuota", Ejemplo: "202612"),
            new(Columnas.Cuota, TipoDeValor.Entero, Reglas: "el número de la cuota del plan; manda sobre el ciclo", Ejemplo: ""),
            new(Columnas.Valor, TipoDeValor.Monto, Obligatoria: true,
                Reglas: "lo pagado por la cuota, mayor que cero; lo que pase de la cuota queda como anticipo de las siguientes", Ejemplo: "250000"),
            new(Columnas.Observaciones, TipoDeValor.Texto, Largo: 200, Reglas: "nota libre", Ejemplo: ""),
        ]),
    ]);
}

/// <summary>
/// La decisión que guarda la operación <c>AdvanceAtCutoff</c> en su <c>Payload</c> y que la reconstrucción lee
/// (<see cref="ContenidoDeAnticipoAlCorte"/>): las cuotas con su valor y el ciclo del sistema anterior de cada una. (nuevo)
/// </summary>
public sealed record DecisionDeAnticipoAlCorte
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public IReadOnlyList<CuotaAnticipada> Installments { get; init; } = [];

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    public ContenidoDeAnticipoAlCorte Contenido() => new(Installments.Select(c => new AnticipoDeCuota(c.Number, c.Amount)).ToList());

    public static DecisionDeAnticipoAlCorte? Leer(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Trim() == "{}") return null;
        try
        {
            var d = JsonSerializer.Deserialize<DecisionDeAnticipoAlCorte>(payload, Json);
            return d is null || d.Installments.Count == 0 || d.Installments.Any(c => c.Amount <= 0m) ? null : d;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Una cuota anticipada en la decisión: número, valor, ciclo del sistema anterior y nota. (nuevo)</summary>
public sealed record CuotaAnticipada(int Number, decimal Amount, string? Cycle, string? Note);

/// <summary><c>POST /api/lending/migration/advances-at-cutoff/import?mode=review|apply</c>, con <c>Lending.Migration.Load</c>. (nuevo)</summary>
public sealed record ImportAdvancesAtCutoffCommand(ModoDeImportacion? Mode, ArchivoDeImportacion File, string Reason = "")
    : IRequest<Result<ImportResultDto>>, IComandoDeImportacion, IOperacionIdempotente
{
    public Guid OperationKey { get; init; }
}

public sealed class ImportAdvancesAtCutoffCommandValidator : AbstractValidator<ImportAdvancesAtCutoffCommand>
{
    public ImportAdvancesAtCutoffCommandValidator()
    {
        RuleFor(x => x.File).NotNull();
        RuleFor(x => x.Reason).MaximumLength(ValidadorConMotivo<ImportAdvancesAtCutoffCommand>.LargoMaximo);
    }
}

/// <summary>Los errores de la plantilla de anticipos al corte. (nuevo)</summary>
public static class ErroresDeAnticiposAlCorte
{
    public const string CodigoCartera = "Lending.AdvanceAtCutoff.LendingNotActivated";
    public const string CodigoCredito = "Lending.AdvanceAtCutoff.LoanNotEligible";
    public const string CodigoDeudor = "Lending.AdvanceAtCutoff.DebtorMismatch";
    public const string CodigoCuota = "Lending.AdvanceAtCutoff.InstallmentNotFound";
    public const string CodigoVencida = "Lending.AdvanceAtCutoff.InstallmentDue";
    public const string CodigoYaCargada = "Lending.AdvanceAtCutoff.AlreadyLoaded";
    public const string CodigoLibro = "Lending.AdvanceAtCutoff.LedgerChanged";

    public static Error CarteraSinActivar() =>
        new(CodigoCartera, "Cartera no está activada: el anticipo de las cuotas va en la carga de migración, no en esta plantilla.");
}

/// <summary>
/// La carga de los anticipos de cuotas al corte sobre el ejecutor común (<see cref="EjecutorDeImportacion"/>: revisión previa, todo o nada,
/// errores por fila y columna). Reglas:
/// <list type="bullet">
/// <item>Cartera activada; cada crédito migrado (<c>Origin = Migration</c>), activo, en pesos, con el documento de su deudor;</item>
/// <item>la cuota sale de <c>cuota</c> o, si no viene, de la única cuota del plan que vence en el mes <c>ciclo</c>; tiene que vencer <b>después de
/// hoy</b> y de la última causación (un anticipo que llega el día del vencimiento ya no la cubre) y no tener ya anticipo propio;</item>
/// <item>aplicar escribe, por crédito, una operación <c>AdvanceAtCutoff</c> con fecha valor hoy por <see cref="RegistroDeCartera"/> y sus filas
/// <c>OpeningBalance</c>/<c>Advance</c> por cuota, sin hechos contables; la puesta al día que falte se escribe con ella, como en un cargo.</item>
/// </list>
/// </summary>
public sealed class ImportAdvancesAtCutoffCommandHandler(
    IApplicationDbContext db,
    EjecutorDeImportacion ejecutor,
    CargadorDeReconstruccion cargador,
    PuestaAlDiaDeCredito puestaAlDia,
    RegistroDeCartera registro,
    NumeradorDeCartera numerador,
    ICerrojoDeCartera cerrojo,
    LendingAuditEmitter auditoria,
    IActorActual actorActual,
    IDateTimeService reloj) : IRequestHandler<ImportAdvancesAtCutoffCommand, Result<ImportResultDto>>
{
    public const string PrefijoDeOperacion = "ANC-";

    private sealed record FilaLeida(FilaDeImportacion Fila, int LoanId, int Cuota, decimal Valor, string? Ciclo, string? Nota);

    public async Task<Result<ImportResultDto>> Handle(ImportAdvancesAtCutoffCommand request, CancellationToken ct)
    {
        var activada = await db.LendingSetups.AsNoTracking().AnyAsync(s => s.Id == LendingSetup.IdDeLaFilaUnica && s.ActivationDate != null, ct);
        if (!activada) return Result.Failure<ImportResultDto>(ErroresDeAnticiposAlCorte.CarteraSinActivar());
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is null) return Result.Failure<ImportResultDto>(ErroresDeGobierno.SinUsuario());
        var hoy = reloj.HoyLocal;
        var registradas = new List<(LoanOperation Operacion, Loan Credito, IReadOnlyList<CuotaAnticipada> Cuotas)>();

        return await ejecutor.EjecutarAsync(PlantillaDeAnticiposAlCorte.Definicion, request, ProcesarAsync, ct, DespuesDeGuardarAsync);

        async Task ProcesarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            var numeros = ctx.Datos.Filas.Select(f => f.Texto(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, 30)?.Trim())
                .OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            var creditos = await db.Loans.AsNoTracking().Where(l => numeros.Contains(l.Number) && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Number, StringComparer.Ordinal, token);
            var deudores = creditos.Values.Select(c => c.DebtorPersonId).Distinct().ToList();
            var documentos = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => deudores.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.TaxId, token);
            var estados = new Dictionary<int, EstadoDelCredito?>();

            var leidas = new List<FilaLeida>();
            foreach (var fila in ctx.Datos.Filas)
            {
                var documento = fila.Texto(PlantillaDeAnticiposAlCorte.Columnas.Documento, 20)?.Trim();
                var numero = fila.Texto(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, 30)?.Trim();
                var ciclo = Ciclo(fila);
                var cuota = fila.Entero(PlantillaDeAnticiposAlCorte.Columnas.Cuota);
                var valor = fila.Monto(PlantillaDeAnticiposAlCorte.Columnas.Valor);
                var nota = fila.Texto(PlantillaDeAnticiposAlCorte.Columnas.Observaciones, 200)?.Trim();
                if (valor is <= 0m) fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Valor, ImportErrors.CellFormat, "El valor tiene que ser mayor que cero.");
                if (cuota is null && ciclo is null && !fila.TieneErrores)
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, ImportErrors.CellRequired, "Escriba el ciclo (AAAAMM) o el número de la cuota.");
                if (numero is null || documento is null || valor is null || fila.TieneErrores) continue;

                if (!creditos.TryGetValue(numero, out var credito) || credito.Origin != LoanOrigin.Migration || credito.Status != LoanStatus.Active)
                {
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, ErroresDeAnticiposAlCorte.CodigoCredito,
                        $"El crédito {numero} no existe o no es un crédito migrado y activo.");
                    continue;
                }
                if (!string.Equals(documentos.GetValueOrDefault(credito.DebtorPersonId), documento, StringComparison.Ordinal))
                {
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Documento, ErroresDeAnticiposAlCorte.CodigoDeudor,
                        $"El documento {documento} no es el del deudor del crédito {numero}.");
                    continue;
                }

                if (!estados.TryGetValue(credito.Id, out var estado))
                {
                    estado = await EstadoAsync(credito.Id, hoy, token);
                    estados[credito.Id] = estado;
                }
                if (estado?.Plan is not { } plan || estado.EnUvr)
                {
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, ErroresDeAnticiposAlCorte.CodigoCredito,
                        $"El crédito {numero} no se pudo leer o está en UVR: su anticipo no va por esta plantilla.");
                    continue;
                }

                CuotaDelPlan? delPlan;
                if (cuota is { } n)
                {
                    delPlan = plan.Cuotas.FirstOrDefault(q => q.Numero == n);
                    if (delPlan is null)
                    {
                        fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Cuota, ErroresDeAnticiposAlCorte.CodigoCuota, $"El crédito {numero} no tiene la cuota {n}.");
                        continue;
                    }
                }
                else
                {
                    var (anio, mes) = ciclo!.Value;
                    var delMes = plan.Cuotas.Where(q => q.Vencimiento.Year == anio && q.Vencimiento.Month == mes).ToList();
                    if (delMes.Count != 1)
                    {
                        fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, ErroresDeAnticiposAlCorte.CodigoCuota, delMes.Count == 0
                            ? $"El crédito {numero} no tiene una cuota que venza en {anio:0000}-{mes:00}."
                            : $"El crédito {numero} tiene {delMes.Count} cuotas que vencen en {anio:0000}-{mes:00}: escriba el número de la cuota.");
                        continue;
                    }
                    delPlan = delMes[0];
                }

                var marca = await db.LoanControls.AsNoTracking().Where(c => c.LoanId == credito.Id).Select(c => c.LastAccruedDate).FirstAsync(token);
                var limite = marca > hoy ? marca : hoy;
                if (delPlan.Vencimiento <= limite)
                {
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, ErroresDeAnticiposAlCorte.CodigoVencida, string.Create(CultureInfo.InvariantCulture,
                        $"La cuota {delPlan.Numero} del crédito {numero} vence el {delPlan.Vencimiento:yyyy-MM-dd}: un anticipo sólo cubre cuotas que vencen después de hoy ({limite:yyyy-MM-dd}). Aplíquela en la caja."));
                    continue;
                }
                if (estado.Saldo(LoanConcept.Advance, delPlan.Numero) > 0m)
                {
                    fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, ErroresDeAnticiposAlCorte.CodigoYaCargada,
                        $"La cuota {delPlan.Numero} del crédito {numero} ya tiene anticipo.");
                    continue;
                }

                var llave = string.Create(CultureInfo.InvariantCulture, $"{numero}|{delPlan.Numero}");
                if (!ctx.Datos.LlaveUnica(fila, llave, PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito) || fila.TieneErrores) continue;
                leidas.Add(new FilaLeida(fila, credito.Id, delPlan.Numero, valor.Value,
                    ciclo is { } c ? string.Create(CultureInfo.InvariantCulture, $"{c.Anio:0000}{c.Mes:00}") : null, nota));
                ctx.Registrar(fila, llave, AccionDeImportacion.Create);
            }

            if (ctx.Modo != ModoDeImportacion.Apply || ctx.HayErrores || leidas.Count == 0) return;

            await cerrojo.TomarSetupAsync(exclusivo: false, token);
            var porCredito = leidas.GroupBy(l => l.LoanId).OrderBy(g => g.Key).ToList();
            await cerrojo.BloquearCreditosAsync(porCredito.Select(g => g.Key).ToList(), ModoDeEspera.Esperar, token);
            foreach (var grupo in porCredito)
                await RegistrarAsync(ctx, grupo.Key, grupo.OrderBy(l => l.Cuota).ToList(), token);
        }

        async Task RegistrarAsync(ContextoDeImportacion ctx, int loanId, IReadOnlyList<FilaLeida> filas, CancellationToken token)
        {
            var credito = await db.Loans.FirstAsync(l => l.Id == loanId, token);
            var control = await db.LoanControls.FirstAsync(c => c.LoanId == loanId, token);
            var marca = control.LastAccruedDate;
            var v = hoy;
            var cargado = await cargador.CargarAsync(loanId, null, marca > v ? marca : v, token);
            if (cargado is not { Listo: true })
            {
                filas[0].Fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, ErroresDeAnticiposAlCorte.CodigoCredito,
                    $"El crédito {credito.Number} no se pudo leer: {cargado?.Error?.Message}");
                return;
            }
            await puestaAlDia.PrepararAsync([loanId], v, token);

            var cuotas = filas.Select(f => new CuotaAnticipada(f.Cuota, f.Valor, f.Ciclo, string.IsNullOrWhiteSpace(f.Nota) ? null : f.Nota)).ToList();
            var decision = new DecisionDeAnticipoAlCorte { Installments = cuotas };
            var payload = decision.Serializar();
            var total = cuotas.Sum(c => c.Amount);
            var numero = await numerador.NumeroDeOperacionAsync(LoanOperationKind.AdvanceAtCutoff, PrefijoDeOperacion, token);
            var operacion = registro.RegistrarOperacion(control, reloj.UtcNow, sello => new LoanOperation
            {
                LoanId = loanId,
                Kind = LoanOperationKind.AdvanceAtCutoff,
                Number = numero,
                Sequence = sello.Sequence,
                ValueDate = v,
                AccountingDate = v,
                RegisteredAt = sello.RegisteredAt,
                Amount = total,
                ActorKind = actor.Kind,
                ActorUserId = actor.UserId,
                OriginUserCentralId = actor.CentralUserId,
                IdempotencyKey = string.Create(CultureInfo.InvariantCulture, $"AdvanceAtCutoff:{credito.PublicId:N}:{string.Join('-', cuotas.Select(c => c.Number))}"),
                Reason = Recortar($"Anticipo de cuotas pagadas en el sistema anterior ({string.Join(", ", cuotas.Select(c => c.Number))})"),
                Payload = payload,
                InputsSha256 = TramoDeDesembolso.Sha256(payload),
                RulesVersion = cargado.Vigentes.RulesVersion,
            });

            var id = CargadorDeReconstruccion.IdEnLaEntrada(operacion);
            var libro = marca >= v ? (await cargador.LibroAsync([loanId], marca, token))[loanId] : [];
            EfectoEnElLibro efecto;
            try
            {
                efecto = EfectoEnElLibro.Calcular(cargado.Entrada!, CargadorDeReconstruccion.ConOperacion(cargado.Entrada!, operacion, decision.Contenido()), id, v,
                    marca, libro, []);
            }
            catch (ReglaDeCarteraException ex)
            {
                filas[0].Fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, ex.Problema.Codigo, ex.Problema.Mensaje);
                return;
            }
            // El anticipo no puede cambiar lo ya causado: sólo cubre cuotas que todavía no vencen (si algo cambió, no se escribe nada).
            if (efecto.Diferencias.Any(d => d.Diferencia != 0m))
            {
                filas[0].Fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, ErroresDeAnticiposAlCorte.CodigoLibro,
                    $"El anticipo del crédito {credito.Number} cambiaría días ya causados: revise que sus cuotas no hayan vencido.");
                return;
            }

            registro.RegistrarTransacciones(efecto.Propias.Select(f => new LoanTransaction
            {
                LoanId = loanId,
                Operation = operacion,
                Kind = f.Clase,
                Concept = f.Concepto,
                InstallmentNumber = f.Cuota,
                Amount = f.Monto,
                ValueDate = f.Dia,
                AccountingDate = v,
                RegisteredAt = operacion.RegisteredAt,
            }).ToList());
            await db.SaveChangesAsync(token);

            var puesta = await puestaAlDia.RegistrarAsync(operacion, token);
            if (puesta.IsFailure)
            {
                filas[0].Fila.Error(PlantillaDeAnticiposAlCorte.Columnas.NumeroDeCredito, puesta.Error.Code, puesta.Error.Message);
                return;
            }
            await db.SaveChangesAsync(token);
            var u = (await PosicionesDeCartera.UltimasAsync(db, [loanId], v, v, token)).GetValueOrDefault((loanId, v));
            registro.PosicionVersionada(control, efecto.Despues, credito, cargado.Vigentes, u.Version, u.Huella, reloj.UtcNow);
            registradas.Add((operacion, credito, cuotas));
        }

        async Task DespuesDeGuardarAsync(ContextoDeImportacion ctx, CancellationToken token)
        {
            foreach (var (operacion, credito, cuotas) in registradas)
                await auditoria.EmitirOperacionRegistradaAsync(operacion.PublicId, operacion.Number, nameof(LoanOperationKind.AdvanceAtCutoff), new
                {
                    loan = credito.Number, valueDate = operacion.ValueDate, amount = operacion.Amount,
                    installments = cuotas.Select(c => new { number = c.Number, amount = c.Amount, cycle = c.Cycle, note = c.Note }),
                }, token);
        }
    }

    private async Task<EstadoDelCredito?> EstadoAsync(int loanId, DateOnly hoy, CancellationToken ct)
    {
        var marca = await db.LoanControls.AsNoTracking().Where(c => c.LoanId == loanId).Select(c => c.LastAccruedDate).FirstAsync(ct);
        var hasta = marca > hoy ? marca : hoy;
        var cargado = await cargador.CargarAsync(loanId, null, hasta, ct);
        if (cargado is not { Listo: true }) return null;
        try
        {
            return MotorDeCartera.Reconstruir(cargado.Entrada!, hasta);
        }
        catch (ReglaDeCarteraException)
        {
            return null;
        }
    }

    private static (int Anio, int Mes)? Ciclo(FilaDeImportacion fila)
    {
        var texto = fila.Texto(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, 6)?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        if (texto.Length == 6 && int.TryParse(texto[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var anio)
            && int.TryParse(texto[4..], NumberStyles.None, CultureInfo.InvariantCulture, out var mes) && mes is >= 1 and <= 12 && anio >= 2000)
            return (anio, mes);
        fila.Error(PlantillaDeAnticiposAlCorte.Columnas.Ciclo, ImportErrors.CellFormat, "El ciclo se escribe AAAAMM (por ejemplo 202612).");
        return null;
    }

    private static string Recortar(string texto) => texto.Length > 200 ? texto[..200] : texto;
}
