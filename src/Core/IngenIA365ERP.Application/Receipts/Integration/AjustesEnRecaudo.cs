using System.Globalization;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.BankItems;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.CreditBalances;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Application.Receipts.Voidings;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Integration;

/// <summary>
/// <b>Las notas de ajuste de cartera en Recaudo</b> (2026-12-04, pedido del dueño; feature 035): la implementación de <see cref="IAjustesEnRecaudo"/>. La nota no
/// mueve dinero: lo que abona a créditos, cuentas, facturas y conceptos entra por un <b>recibo sin caja</b> del canal <see cref="ReceiptChannel.Adjustment"/> que
/// arma <see cref="AplicacionNoInteractiva"/>, con el medio del sistema de la clase <see cref="PaymentMeansClass.Adjustment"/> (rol <c>PuenteDeAjustes</c>), y lo
/// que crea o usa de saldos a favor y anticipos queda en <c>RCD_PayerCreditBalances</c> con su hecho <c>SaldoAFavorAjustado</c> contra el mismo puente. El
/// comprobante de la nota (fuera de Recaudo) salda el puente persona por persona.
/// <list type="bullet">
/// <item><b>Cerrojos</b>: la nota llama <see cref="TomarCerrojosAsync"/> antes que los de Contabilidad y Cartera (el orden global de la 015), y la aplicación corre
/// con <c>CerrojosTomados</c>.</item>
/// <item><b>Todo o nada</b>: una parte rechazada, un excedente o un saldo a favor que nacería son fallas; la nota no se aplica (su transacción lo deshace).</item>
/// <item><b>La anulación</b> del recibo es la de la 015 sin aprobación, con el espejo exacto (<see cref="DineroDeLaAnulacion.SinDinero"/>); desde la caja no se anula
/// (<see cref="SeAnulaConLaNota"/>).</item>
/// </list>
/// Valida y audita sus escrituras. No conoce la nota: sólo el puerto. (nuevo)
/// </summary>
public sealed class AjustesEnRecaudo(
    IApplicationDbContext db,
    ICerrojoDeRecaudo cerrojo,
    IContabilidadParaRecaudo contabilidad,
    AplicacionNoInteractiva aplicacion,
    AplicacionDeAnulacion anulaciones,
    EmisionDeRecaudo emision,
    IActorActual actorActual,
    AuditoriaDeRecaudo auditoria,
    IDateTimeService reloj) : IAjustesEnRecaudo
{
    public const string EventoReciboAplicado = "Receipts.Adjustment.ReceiptApplied";
    public const string EventoReciboAnulado = "Receipts.Adjustment.ReceiptVoided";
    public const string EventoSaldoMovido = "Receipts.Adjustment.CreditBalanceMoved";
    public const string EventoSaldosRevertidos = "Receipts.Adjustment.CreditBalancesReverted";

    public const string CodigoSinConfigurar = "Receipts.Adjustment.NotReady";
    public const string CodigoNoAplicado = "Receipts.Adjustment.NotApplied";
    public const string CodigoSaldoInsuficiente = "Receipts.Adjustment.InsufficientBalance";
    public const string CodigoConceptoNoEsAnticipo = "Receipts.Adjustment.ConceptNotAdvance";
    public const string CodigoSaldoYaUsado = "Receipts.Adjustment.CreditBalanceAlreadyUsed";
    public const string CodigoSeAnulaConLaNota = "Receipts.Adjustment.VoidWithTheNote";

    /// <summary>
    /// La clave de cada porción del recibo de la nota: <c>REC:{clave del recibo}:{orden}</c>. Los contratos de Cartera y Captaciones reconocen a Recaudo por esa
    /// gramática (<c>GramaticaDeClaves</c>, clase <c>Receipts</c>): hasta el 2026-12-05 la porción iba sin el prefijo y los contratos rechazaban todo abono de
    /// una nota a un crédito o a una cuenta, en la revisión y al aprobar (lo destapó la e2e T041).
    /// </summary>
    public static string ClaveDeLaParte(string claveDelRecibo, int orden) =>
        string.Create(CultureInfo.InvariantCulture, $"{ClavesDeRecaudo.Codigo}:{claveDelRecibo}:{orden}");

    /// <summary>La clase de la entidad en la auditoría.</summary>
    public const string ClaseDelRecibo = "Receipt";

    /// <summary>La clase de la entidad en la auditoría de los saldos.</summary>
    public const string ClaseDelSaldo = "PayerCreditBalance";

    /// <summary>El recibo de una nota de ajuste no se anula desde la caja: se anula anulando la nota.</summary>
    public static Error SeAnulaConLaNota(string recibo) => new ErrorConDatos(CodigoSeAnulaConLaNota,
        $"El recibo {recibo} lo emitió una nota de ajuste de cartera: se anula anulando la nota (Cartera → Notas de ajuste), no desde la caja.",
        new { receipt = recibo });

    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    public async Task<string?> SinConfigurarAsync(CancellationToken ct)
    {
        if (!await db.ReceiptDocumentTypes.AsNoTracking()
                .AnyAsync(t => t.Kind == ReceiptDocumentKind.AdjustmentReceipt && t.Status == ReceiptsCatalogStatus.Active, ct))
            return "Recaudo no tiene un tipo de documento activo de la clase «Nota de ajuste de cartera»: créelo en Recaudo → Configuración → Tipos de documento.";
        if (await MedioAsync(ct) is null)
            return "Recaudo no tiene activo el medio de pago del sistema «Ajuste de cartera» (clase Ajuste de cartera): actívelo en Medios de pago.";
        return null;
    }

    public async Task<SaldosEnRecaudo> SaldosAsync(Guid persona, CancellationToken ct)
    {
        var id = await db.People.AsNoTracking().Where(p => p.PublicId == persona).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (id is null) return new SaldosEnRecaudo(0m, [], []);
        var saldo = await Genericos(id.Value).AsNoTracking().SumAsync(s => (decimal?)s.Balance, ct) ?? 0m;
        var anticipos = (await AnticiposDeConcepto.DisponiblesAsync(db, id.Value, ct))
            .Select(a => new AnticipoEnRecaudo(a.MiscConceptPublicId, a.ConceptCode, a.ConceptName, a.Balance)).ToList();
        var facturas = (await CuentasPorCobrarDeRecaudo.PendientesAsync(db, contabilidad, persona, ct))
            .OrderBy(f => f.Date).ThenBy(f => f.InvoiceNumber, StringComparer.Ordinal)
            .Select(f => new FacturaPendienteEnRecaudo(f.InvoiceNumber, f.AccountingDocumentPublicId, f.Date, f.Pending)).ToList();
        return new SaldosEnRecaudo(saldo, anticipos, facturas);
    }

    public async Task<IReadOnlyDictionary<Guid, ConceptoEnRecaudo>> ConceptosAsync(IReadOnlyCollection<Guid> conceptos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        if (conceptos.Count == 0) return new Dictionary<Guid, ConceptoEnRecaudo>();
        var ids = conceptos.Distinct().ToList();
        return await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().Where(c => ids.Contains(c.PublicId) && !c.IsDeleted)
            .Select(c => new ConceptoEnRecaudo(c.PublicId, c.Id, c.Code, c.Name, c.IsAdvance, c.Status == ReceiptsCatalogStatus.Active,
                c.Direction == MiscConceptDirection.Income))
            .ToDictionaryAsync(c => c.PublicId, ct);
    }

    public async Task<IReadOnlyDictionary<string, ConceptoEnRecaudo>> ConceptosPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        var buscados = codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        if (buscados.Count == 0) return new Dictionary<string, ConceptoEnRecaudo>(StringComparer.OrdinalIgnoreCase);
        var filas = await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().Where(c => buscados.Contains(c.Code) && !c.IsDeleted)
            .Select(c => new ConceptoEnRecaudo(c.PublicId, c.Id, c.Code, c.Name, c.IsAdvance, c.Status == ReceiptsCatalogStatus.Active,
                c.Direction == MiscConceptDirection.Income))
            .ToListAsync(ct);
        return filas.GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyDictionary<string, string>> DimensionesDelPuenteAsync(Guid oficina, CancellationToken ct)
    {
        var id = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.PublicId == oficina).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct)
                 ?? throw new ArgumentException("La oficina de la nota no existe.", nameof(oficina));
        // Las mismas que EmisionDeRecaudo pone en el recibo sin caja y en el saldo a favor ajustado (sin caja: las de la oficina), con el nombre que la
        // contabilización lee del mensaje (la propiedad con la inicial en mayúscula).
        var d = await emision.DimensionesDeOficinaAsync(id, ct);
        var salida = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(d.BranchCode)) salida[nameof(d.BranchCode)] = d.BranchCode.Trim();
        if (!string.IsNullOrWhiteSpace(d.CollectorClass)) salida[nameof(d.CollectorClass)] = d.CollectorClass.Trim();
        if (!string.IsNullOrWhiteSpace(d.Channel)) salida[nameof(d.Channel)] = d.Channel.Trim();
        return salida;
    }

    public async Task TomarCerrojosAsync(IReadOnlyList<Guid> personas, IReadOnlyList<Guid> recibos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(personas);
        ArgumentNullException.ThrowIfNull(recibos);
        var pagadores = personas.Count == 0
            ? []
            : await db.People.AsNoTracking().Where(p => personas.Contains(p.PublicId)).Select(p => p.Id).ToListAsync(ct);
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearPagadoresAsync(pagadores.Distinct().Order().ToList(), ct);
        if (recibos.Count == 0) return;
        var ids = await db.IssuedReceipts.AsNoTracking().Where(r => recibos.Contains(r.PublicId)).Select(r => r.Id).ToListAsync(ct);
        if (ids.Count > 0) await cerrojo.BloquearAsync(NivelDeRecaudo.Origenes, TablasDeRecaudo.Recibos, ids.Order().ToList(), ct: ct);
    }

    public async Task<Result<ReciboDeAjuste>> AplicarReciboAsync(SolicitudDeReciboDeAjuste solicitud, CancellationToken ct)
    {
        ValidarRecibo(solicitud);
        if (await SinConfigurarAsync(ct) is { } motivo) return Result.Failure<ReciboDeAjuste>(new Error(CodigoSinConfigurar, motivo));

        // Repetida (la nota es idempotente por su clave): el recibo que ya se emitió.
        var clave = AplicacionNoInteractiva.ClaveDelRecibo(solicitud.Key);
        if (await db.IssuedReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.OperationKey == clave, ct) is { } previo)
            return Result.Success(new ReciboDeAjuste(previo.PublicId, previo.Number));

        var oficina = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.PublicId == solicitud.BranchPublicId).Select(b => (int?)b.Id)
            .FirstOrDefaultAsync(ct);
        if (oficina is null) return Result.Failure<ReciboDeAjuste>(ErroresDeRecaudo.NoEncontrado("La oficina de la nota"));
        var medio = (await MedioAsync(ct))!.Value;
        var partes = solicitud.Parts.Select((p, i) => new ParteNoInteractiva(p.Target, p.ProductPublicId, solicitud.PersonPublicId, p.Amount,
            MiscConceptPublicId: p.MiscConceptPublicId, CrossDocument: p.CrossDocument?.Trim(),
            // La nota dice la modalidad siempre: sin ella, la del canal (que no existe para Adjustment) no aplica.
            LoanModality: p.Target == ApplicationTarget.Loan ? p.LoanModality ?? ModalidadDePago.FreeAmount : null,
            AccountModality: p.Target == ApplicationTarget.Account ? p.AccountModality ?? ModalidadDeConsignacion.Free : null,
            Key: ClaveDeLaParte(solicitud.Key, i + 1))).ToList();
        var linea = new LineaNoInteractiva(solicitud.Key, ReceiptChannel.Adjustment, solicitud.PersonPublicId, solicitud.ValueDate, solicitud.Parts.Sum(p => p.Amount),
            oficina.Value, partes, ClaseDeMedioDeRecaudo.Adjustment, PaymentMeansClass.Adjustment, MeansReference: Recortar(solicitud.NoteNumber, 80),
            AllowLateValueDate: false, CerrojosTomados: true, PaymentMeansId: medio);
        var r = await aplicacion.AplicarAsync(linea, ct);
        if (r.Outcome == ProcessingLineOutcome.Rejected || r.Receipt is null)
            return Result.Failure<ReciboDeAjuste>(new ErrorConDatos(string.IsNullOrWhiteSpace(r.Code) ? CodigoNoAplicado : r.Code,
                $"Recaudo no pudo emitir el recibo de la nota: {r.Message ?? "sin respuesta"}.", new { code = r.Code, data = r.Data }));
        // Todo o nada: lo que no se aplica entero quedaría a favor de la persona; en una nota no entra dinero que pueda sobrar.
        if (r.Surplus > 0m || r.CreditBalance is not null || r.RejectedParts.Count > 0)
            return Result.Failure<ReciboDeAjuste>(new ErrorConDatos(CodigoNoAplicado,
                string.Create(Co, $"El recibo de la nota no aplicó todo lo pedido (quedaron {r.Surplus:C0} sin aplicar): revise la nota otra vez."),
                new { surplus = r.Surplus, rejected = r.RejectedParts.Count }));

        await auditoria.AgregarAsync(EventoReciboAplicado, ClaseDelRecibo, r.Receipt.PublicId, null, new
        {
            receipt = r.Receipt.Number, note = solicitud.NoteNumber, valueDate = solicitud.ValueDate, amount = linea.Amount,
            parts = solicitud.Parts.Select(p => new { target = p.Target.ToString(), product = p.ProductPublicId, amount = p.Amount, concept = p.MiscConceptPublicId, cross = p.CrossDocument }),
            by = (await actorActual.ObtenerAsync(ct)).Name,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(new ReciboDeAjuste(r.Receipt.PublicId, r.Receipt.Number));
    }

    public async Task<Result<SaldoDeAjuste>> MoverSaldoAsync(SolicitudDeSaldoDeAjuste solicitud, CancellationToken ct)
    {
        ValidarSaldo(solicitud);
        var actor = await actorActual.ObtenerAsync(ct);
        var ahora = reloj.UtcNow;
        var persona = await db.People.AsNoTracking().Where(p => p.PublicId == solicitud.PersonPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (persona is null) return Result.Failure<SaldoDeAjuste>(ErroresDeRecaudo.NoEncontrado("La persona"));
        var oficina = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.PublicId == solicitud.BranchPublicId).Select(b => (int?)b.Id)
            .FirstOrDefaultAsync(ct);
        if (oficina is null) return Result.Failure<SaldoDeAjuste>(ErroresDeRecaudo.NoEncontrado("La oficina de la nota"));
        var concepto = solicitud.MiscConceptPublicId is { } c
            ? await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().FirstOrDefaultAsync(x => x.PublicId == c && !x.IsDeleted, ct)
            : null;
        if (solicitud.MiscConceptPublicId is not null && concepto is null) return Result.Failure<SaldoDeAjuste>(ErroresDeRecaudo.NoEncontrado("El concepto del anticipo"));
        if (concepto is { IsAdvance: false })
            return Result.Failure<SaldoDeAjuste>(new Error(CodigoConceptoNoEsAnticipo,
                $"El concepto {concepto.Code} no es de anticipo: un anticipo sólo se crea o se usa en un concepto marcado «anticipo»."));

        if (solicitud.Crear)
        {
            var saldo = SaldosAFavor.Reconocer(db, persona.Value,
                concepto is null ? PayerCreditBalanceOrigin.Adjustment : PayerCreditBalanceOrigin.AdjustmentAdvance, solicitud.NotePublicId, solicitud.NoteNumber,
                oficina.Value, solicitud.Amount, solicitud.ValueDate, actor.UserId, ahora);
            saldo.MiscConceptId = concepto?.Id;
            await db.SaveChangesAsync(ct);
            var reconocido = SaldosAFavor.Reconocido(db, saldo, actor.UserId, ahora);
            reconocido.Note = $"Creado por la nota de ajuste {solicitud.NoteNumber}.";
            await emision.SaldoAFavorAjustadoAsync(saldo, reconocido.PublicId, "Created", solicitud.Amount, concepto?.Code, solicitud.NotePublicId,
                solicitud.NoteNumber, solicitud.ValueDate, ct);
            await auditoria.AgregarAsync(EventoSaldoMovido, ClaseDelSaldo, saldo.PublicId, null, new
            {
                form = "Created", note = solicitud.NoteNumber, amount = solicitud.Amount, concept = concepto?.Code, by = actor.Clave,
            }, ct);
            await db.SaveChangesAsync(ct);
            return Result.Success(new SaldoDeAjuste(saldo.PublicId, reconocido.PublicId));
        }

        // Usar: de lo más antiguo a lo más nuevo, bajo el cerrojo del pagador.
        var saldos = await (concepto is null
                ? Genericos(persona.Value)
                : db.PayerCreditBalances.Where(s => s.PersonId == persona.Value && s.MiscConceptId == concepto.Id && s.Status == PayerCreditBalanceState.Open && s.Balance > 0m))
            .OrderBy(s => s.OpenedOn).ThenBy(s => s.Id).ToListAsync(ct);
        var disponible = saldos.Sum(s => s.Balance);
        if (disponible < solicitud.Amount)
            return Result.Failure<SaldoDeAjuste>(new ErrorConDatos(CodigoSaldoInsuficiente,
                concepto is null
                    ? string.Create(Co, $"La persona tiene {disponible:C0} de saldo a favor y la nota quiere usar {solicitud.Amount:C0}.")
                    : string.Create(Co, $"El anticipo de {concepto.Name} tiene {disponible:C0} disponibles y la nota quiere usar {solicitud.Amount:C0}."),
                new { available = disponible, requested = solicitud.Amount, concept = concepto?.Code }));
        var pendiente = solicitud.Amount;
        SaldoDeAjuste? primero = null;
        foreach (var saldo in saldos)
        {
            if (pendiente <= 0m) break;
            var baja = Math.Min(saldo.Balance, pendiente);
            var m = SaldosAFavor.Bajar(db, saldo, PayerCreditBalanceMovementKind.AppliedByAdjustment, baja, solicitud.NotePublicId, solicitud.NoteNumber, actor.UserId,
                ahora, $"Usado por la nota de ajuste {solicitud.NoteNumber}.");
            await emision.SaldoAFavorAjustadoAsync(saldo, m.PublicId, "Used", baja, concepto?.Code, solicitud.NotePublicId, solicitud.NoteNumber, solicitud.ValueDate,
                ct);
            primero ??= new SaldoDeAjuste(saldo.PublicId, m.PublicId);
            pendiente -= baja;
        }
        await auditoria.AgregarAsync(EventoSaldoMovido, ClaseDelSaldo, primero!.CreditBalancePublicId, null, new
        {
            form = "Used", note = solicitud.NoteNumber, amount = solicitud.Amount, concept = concepto?.Code, by = actor.Clave,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(primero);
    }

    public async Task<Result> AnularReciboAsync(Guid recibo, string motivo, CancellationToken ct)
    {
        if (recibo == Guid.Empty) throw new ArgumentException("Diga qué recibo se anula.", nameof(recibo));
        if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("La anulación lleva su motivo.", nameof(motivo));
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } usuario) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El usuario"));
        var leido = await db.IssuedReceipts.FirstOrDefaultAsync(r => r.PublicId == recibo, ct);
        if (leido is null) return Result.Failure(ErroresDeRecaudo.NoEncontrado("El recibo de la nota"));
        if (leido.Channel != ReceiptChannel.Adjustment)
            return Result.Failure(new Error(CodigoNoAplicado, $"El recibo {leido.Number} no es de una nota de ajuste de cartera."));

        // Repetida (la anulación de la nota se reintenta): ya está anulado.
        if (await db.ReceiptVoidings.AsNoTracking().AnyAsync(v => v.ReceiptId == leido.Id && v.Status == ReceiptVoidingState.Applied, ct)) return Result.Success();
        if (leido.Status != ReceiptState.Valid) return Result.Failure(ErroresDeRecaudo.AnulacionYaHecha(leido.Number));

        var documento = new ReceiptVoiding
        {
            ReceiptId = leido.Id, Reason = Recortar($"Anulación de la nota de ajuste: {motivo.Trim()}", 500), RequestedByUserId = usuario, RequestedAt = reloj.UtcNow,
            InSameSession = false, VerificationCode = CloseCollectionPointDayCommandHandler.CodigoDeVerificacion(),
        };
        db.ReceiptVoidings.Add(documento);
        var aplicada = await anulaciones.AplicarAsync(documento, leido, null, usuario, "Anulación de la nota de ajuste de cartera", DineroDeLaAnulacion.SinDinero, ct);
        if (aplicada.IsFailure) return aplicada;
        await auditoria.AgregarAsync(EventoReciboAnulado, ClaseDelRecibo, leido.PublicId, new { status = nameof(ReceiptState.Valid) },
            new { status = nameof(ReceiptState.Voided), receipt = leido.Number, voiding = documento.Number, reason = documento.Reason, by = actor.Clave }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> RevertirSaldosAsync(Guid nota, string numeroDeNota, DateOnly fecha, string motivo, CancellationToken ct)
    {
        if (nota == Guid.Empty) throw new ArgumentException("Diga qué nota se revierte.", nameof(nota));
        if (string.IsNullOrWhiteSpace(numeroDeNota)) throw new ArgumentException("La reversión lleva el número de la nota.", nameof(numeroDeNota));
        if (string.IsNullOrWhiteSpace(motivo)) throw new ArgumentException("La reversión lleva su motivo.", nameof(motivo));
        var actor = await actorActual.ObtenerAsync(ct);
        var ahora = reloj.UtcNow;

        // Repetida: si ya hay movimientos de la reversión de esta nota, no se hace dos veces.
        if (await db.PayerCreditBalanceMovements.AsNoTracking().AnyAsync(m => m.DocumentPublicId == nota
                && (m.Kind == PayerCreditBalanceMovementKind.ReopenedByAdjustmentVoid || m.Kind == PayerCreditBalanceMovementKind.VoidedWithAdjustment), ct))
            return Result.Success();

        // Primero vuelve lo que la nota usó (así un saldo que la misma nota creó y usó queda entero antes de cerrarlo).
        var usos = await db.PayerCreditBalanceMovements.AsNoTracking()
            .Where(m => m.DocumentPublicId == nota && m.Kind == PayerCreditBalanceMovementKind.AppliedByAdjustment).OrderBy(m => m.Id).ToListAsync(ct);
        var deUsos = usos.Select(m => m.PayerCreditBalanceId).Distinct().ToList();
        var usados = await db.PayerCreditBalances.Where(s => deUsos.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var conceptos = await CodigosDeConceptoAsync(usados.Values.Concat(
            await db.PayerCreditBalances.AsNoTracking().Where(s => s.OriginDocumentPublicId == nota).ToListAsync(ct)), ct);
        foreach (var uso in usos)
        {
            var saldo = usados[uso.PayerCreditBalanceId];
            saldo.Balance += uso.Amount;
            saldo.Status = PayerCreditBalanceState.Open;
            var m = new PayerCreditBalanceMovement
            {
                PayerCreditBalanceId = saldo.Id, Kind = PayerCreditBalanceMovementKind.ReopenedByAdjustmentVoid, Amount = uso.Amount, DocumentPublicId = nota,
                DocumentNumber = numeroDeNota, RecordedByUserId = actor.UserId, RecordedAt = ahora, Note = Recortar($"Se anuló la nota {numeroDeNota}: {motivo.Trim()}", 500),
            };
            db.PayerCreditBalanceMovements.Add(m);
            await emision.SaldoAFavorAjustadoAsync(saldo, m.PublicId, "UseVoided", uso.Amount, Concepto(conceptos, saldo), nota, numeroDeNota, fecha, ct);
        }

        // Después se cierra lo que la nota creó: tiene que estar entero (si otro lo usó o se devolvió, primero se deshace eso).
        var creados = await db.PayerCreditBalances
            .Where(s => s.OriginDocumentPublicId == nota
                        && (s.Origin == PayerCreditBalanceOrigin.Adjustment || s.Origin == PayerCreditBalanceOrigin.AdjustmentAdvance))
            .OrderBy(s => s.Id).ToListAsync(ct);
        foreach (var saldo in creados)
        {
            if (saldo.Balance != saldo.Amount || saldo.Status != PayerCreditBalanceState.Open)
                return Result.Failure(new ErrorConDatos(CodigoSaldoYaUsado,
                    string.Create(Co, $"La nota {numeroDeNota} creó un saldo de {saldo.Amount:C0} del que ya se usaron o devolvieron {saldo.Amount - saldo.Balance:C0}: deshaga primero lo que lo usó."),
                    new { creditBalance = saldo.PublicId, amount = saldo.Amount, balance = saldo.Balance }));
            var m = SaldosAFavor.Bajar(db, saldo, PayerCreditBalanceMovementKind.VoidedWithAdjustment, saldo.Balance, nota, numeroDeNota, actor.UserId, ahora,
                Recortar($"Se anuló la nota {numeroDeNota}: {motivo.Trim()}", 500));
            await emision.SaldoAFavorAjustadoAsync(saldo, m.PublicId, "CreateVoided", m.Amount, Concepto(conceptos, saldo), nota, numeroDeNota, fecha, ct);
        }

        if (usos.Count == 0 && creados.Count == 0) return Result.Success();
        await auditoria.AgregarAsync(EventoSaldosRevertidos, ClaseDelSaldo, nota, null, new
        {
            note = numeroDeNota, reopened = usos.Sum(u => u.Amount), closed = creados.Sum(s => s.Amount), date = fecha, reason = motivo.Trim(), by = actor.Clave,
        }, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>Los saldos a favor genéricos abiertos de la persona con algo disponible (los mismos que usa la caja: sin anticipos de concepto).</summary>
    private IQueryable<PayerCreditBalance> Genericos(int persona) =>
        db.PayerCreditBalances.Where(s => s.PersonId == persona && s.Status == PayerCreditBalanceState.Open && s.Balance > 0m && s.MiscConceptId == null
                                          && s.Origin != PayerCreditBalanceOrigin.ConceptAdvance && s.Origin != PayerCreditBalanceOrigin.MigratedAdvance
                                          && s.Origin != PayerCreditBalanceOrigin.AdjustmentAdvance);

    private async Task<Dictionary<int, string>> CodigosDeConceptoAsync(IEnumerable<PayerCreditBalance> saldos, CancellationToken ct)
    {
        var ids = saldos.Where(s => s.MiscConceptId is not null).Select(s => s.MiscConceptId!.Value).Distinct().ToList();
        return ids.Count == 0
            ? []
            : await db.MiscConcepts.AsNoTracking().IgnoreQueryFilters().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, ct);
    }

    private static string? Concepto(Dictionary<int, string> codigos, PayerCreditBalance saldo) =>
        saldo.MiscConceptId is { } id && codigos.TryGetValue(id, out var codigo) ? codigo : null;

    /// <summary>El medio del sistema de la clase <see cref="PaymentMeansClass.Adjustment"/> (lo deja la semilla), o nulo.</summary>
    private async Task<int?> MedioAsync(CancellationToken ct) =>
        await db.PaymentMeans.AsNoTracking().Where(m => m.Class == PaymentMeansClass.Adjustment && m.IsActive).OrderBy(m => m.Id).Select(m => (int?)m.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>La forma del recibo que pide la nota (lo demás lo revisa la aplicación bajo el cerrojo).</summary>
    public static void ValidarRecibo(SolicitudDeReciboDeAjuste solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (string.IsNullOrWhiteSpace(solicitud.Key)) throw new ArgumentException("El recibo de la nota lleva su clave.", nameof(solicitud));
        if (solicitud.PersonPublicId == Guid.Empty) throw new ArgumentException("El recibo de la nota lleva la persona.", nameof(solicitud));
        if (solicitud.BranchPublicId == Guid.Empty) throw new ArgumentException("El recibo de la nota lleva la oficina.", nameof(solicitud));
        if (solicitud.NotePublicId == Guid.Empty || string.IsNullOrWhiteSpace(solicitud.NoteNumber))
            throw new ArgumentException("El recibo de la nota lleva la nota y su número.", nameof(solicitud));
        if (solicitud.Parts.Count == 0) throw new ArgumentException("El recibo de la nota lleva al menos una parte.", nameof(solicitud));
        if (solicitud.Parts.Any(p => p.Amount <= 0m)) throw new ArgumentException("Cada parte lleva un valor mayor que cero.", nameof(solicitud));
        if (solicitud.Parts.Any(p => p.Target is ApplicationTarget.Loan or ApplicationTarget.Account && p.ProductPublicId is null))
            throw new ArgumentException("Cada parte de crédito o de cuenta lleva su producto.", nameof(solicitud));
        if (solicitud.Parts.Any(p => p.Target == ApplicationTarget.CommercialReceivable && string.IsNullOrWhiteSpace(p.CrossDocument)))
            throw new ArgumentException("Cada parte de factura lleva su número.", nameof(solicitud));
        if (solicitud.Parts.Any(p => p.Target == ApplicationTarget.MiscConcept && p.MiscConceptPublicId is null))
            throw new ArgumentException("Cada parte de concepto vario lleva su concepto.", nameof(solicitud));
    }

    private static void ValidarSaldo(SolicitudDeSaldoDeAjuste solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (solicitud.PersonPublicId == Guid.Empty) throw new ArgumentException("El saldo de la nota lleva la persona.", nameof(solicitud));
        if (solicitud.BranchPublicId == Guid.Empty) throw new ArgumentException("El saldo de la nota lleva la oficina.", nameof(solicitud));
        if (solicitud.NotePublicId == Guid.Empty || string.IsNullOrWhiteSpace(solicitud.NoteNumber))
            throw new ArgumentException("El saldo de la nota lleva la nota y su número.", nameof(solicitud));
        if (solicitud.Amount <= 0m) throw new ArgumentException("El saldo de la nota lleva un valor mayor que cero.", nameof(solicitud));
    }

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo];
}
