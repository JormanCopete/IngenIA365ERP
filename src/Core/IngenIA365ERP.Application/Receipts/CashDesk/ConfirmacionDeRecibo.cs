using System.Globalization;
using System.Text.Json.Serialization;
using IngenIA365ERP.Application.Common.Alerts;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Accounting;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Imputacion;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

/// <summary>
/// <c>POST /api/receipts/cash-operations/{id}/confirm</c> (<c>Receipts.Receipt.Register</c>): confirma la operación —el recibo, sus aplicaciones por los
/// contratos y sus hechos— todo o nada (FR-042). Con la misma <c>Idempotency-Key</c> y el mismo cuerpo devuelve el recibo original; tras
/// <c>DistributionChanged</c> o un 428 se repite con la misma clave (y <c>X-Approval-Request</c>). (nuevo)
/// </summary>
public sealed record ConfirmCashOperationCommand(Guid OperationPublicId) : IRequest<Result<ReceiptDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }

    [JsonIgnore] public Guid? ApprovalRequestPublicId { get; init; }
}

public sealed class ConfirmCashOperationCommandHandler(ConfirmacionDeRecibo confirmacion) : IRequestHandler<ConfirmCashOperationCommand, Result<ReceiptDto>>
{
    public Task<Result<ReceiptDto>> Handle(ConfirmCashOperationCommand request, CancellationToken ct) =>
        confirmacion.ConfirmarAsync(request.OperationPublicId, request.OperationKey, request.ApprovalRequestPublicId, ct);
}

/// <summary>
/// El flujo único que confirma un recibo de caja (feature 015, T0115; R-07, R-08; FR-001, FR-042, FR-043, FR-047, FR-094, FR-170, FR-172, FR-188, FR-192),
/// el único camino del dinero que entra por la caja. Dentro de la transacción de <c>IdempotencyBehavior</c>:
/// <list type="number">
/// <item><b>validación</b>: la operación en preparación en una sesión abierta, los ítems con su elección del deudor y la aceptación del aviso, la imputación
/// que cuadra, sin excedente, la fecha valor (anterior con motivo, soporte, tope de días y aprobador presente) y la declaración de origen de fondos;</item>
/// <item><b>listas</b> (<see cref="IListasDeRecaudo"/>, que completa la fase 15);</item>
/// <item><b>validación previa contable</b> (<see cref="IContabilidadParaRecaudo.EvaluarAsync"/>; sin contabilidad iniciada pasa);</item>
/// <item><b>cerrojos</b> propios en su orden: configuración, día del punto, sesión, pagadores;</item>
/// <item><b>numeración</b> por <see cref="NumeradorDeRecaudo"/>, <b>antes de los contratos</b> porque el contrato guarda el número del recibo (decisión del
/// dueño del 2026-10-23); en la misma transacción un rechazo no consume número;</item>
/// <item><b>contratos</b>: <c>AplicarAsync</c> interactivo con todas las porciones de créditos y después <c>ConsignarAsync</c> con todas las de cuentas
/// (obligaciones antes que cuentas, FR-170), cada porción con su clave <c>REC:{recibo:N}:{aplicación:N}:{clase}</c>; un rechazo es
/// <c>Receipts.Receipt.ItemRejected</c> con <c>data.items[]</c> (o <c>DistributionChanged</c> con <c>data.simulations[]</c>) y nada queda;</item>
/// <item><b>hechos</b>: <c>ReciboEmitido</c> por porción;</item>
/// <item>el recibo toma el <c>PublicId</c> de la operación.</item>
/// </list>
/// Guarda por pasos dentro de la misma transacción (las filas hijas necesitan el <c>Id</c> de su padre; no hay navegaciones): todo o nada igual (DT §2.7).
/// (nuevo)
/// </summary>
public sealed class ConfirmacionDeRecibo(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IActorActual actorActual,
    IDateTimeService reloj,
    ICerrojoDeRecaudo cerrojo,
    NumeradorDeRecaudo numerador,
    ParametrosDeCaja parametros,
    AprobacionPresenteEnCaja aprobacion,
    IContabilidadParaRecaudo contabilidad,
    IContratoDeObligaciones obligaciones,
    IContratoDeCuentas cuentas,
    IListasDeRecaudo listas,
    EmisionDeRecaudo emision,
    IAlertas alertas,
    Compliance.RegistroDeEfectivo? registroDeEfectivo = null,
    IConsultaDeCargaSinActivar? cargaSinActivar = null,
    NombresDeProductosDeRecaudo? nombresDeProductos = null)
{
    public const string CodigoDistribucionCambiadaDeCartera = "Lending.Payment.DistributionChanged";
    public const string PermisoDeFechaAnterior = "Receipts.Receipt.Backdate";

    /// <summary>La clave con que una combinación acota la validación previa a un rol (<c>EvaluacionPreviaDeModulo.ClaveDelRol</c> de Contabilidad).</summary>
    public const string ClaveDelRol = "Role";

    /// <summary>
    /// Las combinaciones que el <c>ReciboEmitido</c> llevará a Contabilidad, una por rol (contabilidad.md §3): el rol de cada medio con las dimensiones de la caja y del
    /// medio (oficina, punto, caja, medio y su clase) y, por cada destino, el puente del módulo (módulo, naturaleza y clase de recaudador), el concepto vario o la cuenta
    /// por cobrar comercial. Recaudo no conoce cuentas: pregunta con los mismos códigos que viajan en el hecho.
    /// </summary>
    private async Task<IReadOnlyList<CombinacionDeHecho>> CombinacionesDelReciboAsync(CashSession sesion, IReadOnlyList<ItemDeCajaDto> items,
        IReadOnlyList<MedioDeCajaDto> medios, ValoresSelladosDeLaSesion sellados, DateOnly fecha, CancellationToken ct)
    {
        const string tipo = IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.ReciboEmitidoV1.Type;
        var publicos = medios.Select(m => m.PaymentMeansPublicId).Distinct().ToList();
        var ids = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => publicos.Contains(m.PublicId)).ToDictionaryAsync(m => m.PublicId, m => m.Id, ct);
        var combinaciones = new List<CombinacionDeHecho>();
        var deLaCaja = await emision.DimensionesDeCajaAsync(sesion.CashBoxId, null, ct);
        // Segunda ronda del 2026-10-27 (D-f): una transferencia o consignación pregunta con su cuenta propia (cada cuenta es otra combinación).
        foreach (var (publico, cuenta) in medios.Select(m => (m.PaymentMeansPublicId, m.OwnBankAccountPublicId)).Distinct())
        {
            if (!ids.TryGetValue(publico, out var id)) continue;
            var dim = await emision.DimensionesDeCajaAsync(sesion.CashBoxId, id, ct);
            var clase = sellados.Means.FirstOrDefault(x => x.PublicId == publico)?.Class ?? (PaymentMeansClass)(dim.MeansClass ?? 0);
            if (Setup.CuentasDeTransferencia.EntraAUnaCuenta(clase)) dim = dim with { OwnBankAccountPublicId = cuenta };
            combinaciones.Add(new CombinacionDeHecho(ClavesDeRecaudo.Codigo, tipo, Dimensiones(dim, EmisionDeRecaudo.RolDelMedio(clase)), fecha));
        }
        var conceptos = items.Where(i => i.MiscConceptPublicId is not null).Select(i => i.MiscConceptPublicId!.Value).Distinct().ToList();
        var codigos = await db.MiscConcepts.AsNoTracking().Where(c => conceptos.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, c => c.Code, ct);
        foreach (var i in items)
        {
            var combinacion = i.Target switch
            {
                ApplicationTarget.MiscConcept => Dimensiones(deLaCaja with { MiscConceptCode = i.MiscConceptPublicId is { } c ? codigos.GetValueOrDefault(c) : null },
                    IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.RolesDeRecaudo.ConceptoVario),
                ApplicationTarget.CommercialReceivable => Dimensiones(deLaCaja,
                    IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.RolesDeRecaudo.CuentasPorCobrarComerciales),
                ApplicationTarget.Loan or ApplicationTarget.Account => Dimensiones(deLaCaja with
                {
                    TargetModule = IngenIA365ERP.Application.Common.Integration.ModulosDeOrigen.Cartera,
                    // La naturaleza de una cuenta (depósito o aporte) sale del producto al emitir; sin ella la pregunta no la trae y no descarta la regla.
                    TargetNature = i.Target == ApplicationTarget.Loan ? EmisionDeRecaudo.Naturaleza(i.Target, null) : null,
                }, IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.RolesDeRecaudo.PuenteDelModulo),
                _ => null,
            };
            if (combinacion is not null && !combinaciones.Any(x => Iguales(x.Dimensions, combinacion)))
                combinaciones.Add(new CombinacionDeHecho(ClavesDeRecaudo.Codigo, tipo, combinacion, fecha));
            // Feature 032 (2026-12-03): el descuento de la opción del concepto vario va a su propio rol; también se pregunta.
            if (i.ConceptDiscount > 0m && i.MiscConceptPublicId is { } conDescuento)
            {
                var delDescuento = Dimensiones(deLaCaja with { MiscConceptCode = codigos.GetValueOrDefault(conDescuento) },
                    IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.RolesDeRecaudo.DescuentoDeConceptoVario);
                if (!combinaciones.Any(x => Iguales(x.Dimensions, delDescuento)))
                    combinaciones.Add(new CombinacionDeHecho(ClavesDeRecaudo.Codigo, tipo, delDescuento, fecha));
            }
        }
        return combinaciones.Count > 0 ? combinaciones : [new CombinacionDeHecho(ClavesDeRecaudo.Codigo, tipo, new Dictionary<string, string>(), fecha)];

        static bool Iguales(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
            a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }

    /// <summary>Las dimensiones del hecho como las pregunta la validación previa (los mismos nombres que en el contenido), con el rol que se evalúa.</summary>
    private static Dictionary<string, string> Dimensiones(IngenIA365ERP.Application.Common.Integration.Contracts.Receipts.ReceiptsFactDimensionsV1 d, string rol)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal) { [ClaveDelRol] = rol };
        void Poner(string clave, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor)) r[clave] = valor;
        }
        Poner(nameof(d.BranchCode), d.BranchCode);
        Poner(nameof(d.CollectionPointCode), d.CollectionPointCode);
        Poner(nameof(d.CashBoxCode), d.CashBoxCode);
        Poner(nameof(d.MeansCode), d.MeansCode);
        Poner(nameof(d.MeansClass), d.MeansClass?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Poner(nameof(d.MiscConceptCode), d.MiscConceptCode);
        Poner(nameof(d.TargetModule), d.TargetModule);
        Poner(nameof(d.TargetNature), d.TargetNature);
        Poner(nameof(d.CollectorClass), d.CollectorClass);
        if (d.OwnBankAccountPublicId is { } propia) r[nameof(d.OwnBankAccountPublicId)] = propia.ToString();
        return r;
    }

    public async Task<Result<ReceiptDto>> ConfirmarAsync(Guid operacionPublicId, Guid clave, Guid? aprobacionPublicId, CancellationToken ct)
    {
        var actor = await actorActual.ObtenerAsync(ct);
        if (actor.UserId is not { } cajero) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.NoEncontrado("El usuario"));
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, operacionPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<ReceiptDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        var (operacion, sesion) = v;
        switch (operacion.Status)
        {
            case CashOperationState.Confirmed when operacion.ReceiptId is { } ya:
                return Result.Success(await RecibosDeCaja.DtoAsync(db, await db.IssuedReceipts.AsNoTracking().FirstAsync(r => r.Id == ya, ct), ct, enmascarar: true));
            case CashOperationState.Blocked:
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ListaVinculante());
            case CashOperationState.Withheld:
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.OperacionRetenida());
            case not CashOperationState.Preparing:
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        }
        var operable = SesionesDeCaja.Operable(sesion);
        if (operable.IsFailure) return Result.Failure<ReceiptDto>(operable.Error);
        var hoy = reloj.HoyLocal;
        var sellados = ValoresSelladosDeLaSesion.De(sesion);
        var items = OperacionesDeCaja.Items(operacion);
        var medios = OperacionesDeCaja.Medios(operacion);
        if (items.Count == 0) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.OperacionSinItems());
        if (medios.Count == 0) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.MediosNoCuadran());
        // Feature 015, R1 (T0357): la captura de tarjetas, bonos y «otro» otra vez al confirmar.
        var captura = await CapturaDeMedios.ValidarAsync(db, sellados, medios, ct);
        if (captura.IsFailure) return Result.Failure<ReceiptDto>(captura.Error);
        // Feature 015, US15 (T0217): cada cheque se valida otra vez al confirmar (el mismo cheque no entra dos veces; el plazo, a la fecha de hoy).
        var cheques = new Dictionary<Guid, Checks.ChequesRecibidos.Validacion>();
        foreach (var m in medios.Where(m => sellados.Means.FirstOrDefault(x => x.PublicId == m.PaymentMeansPublicId)?.Class == PaymentMeansClass.Check))
        {
            var vc = await Checks.ChequesRecibidos.ValidarAsync(db, parametros, m.Check, m.Amount, operacion.PayerPersonId, hoy, enCustodia: false, ct);
            if (vc.IsFailure) return Result.Failure<ReceiptDto>(vc.Error);
            cheques[m.MeansId!.Value] = vc.Value;
        }

        // 1. Validación.
        foreach (var i in items)
        {
            if (i.LoanModality == ModalidadDePago.ExtraordinaryPrincipal && i.Choice is null) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.EleccionRequerida(i.ItemId));
            if (i.AdvanceWithoutPrincipal && !i.AdvanceNoticeAccepted) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.AvisoNoAceptado(i.ItemId));
            if (i.SimulatedSurplus is > 0m) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ExcedenteSinAsignar(i.SimulatedSurplus.Value));
        }
        // 2026-11-16 (pedido del dueño): las reglas de la caja otra vez al confirmar —la situación de un crédito o los parámetros pudieron cambiar entre los dos
        // pasos—, con el mismo rechazo por ítem que al guardar los ítems.
        var titularDeLaOperacion = await db.People.AsNoTracking().Where(p => p.Id == (operacion.BeneficiaryPersonId ?? operacion.PayerPersonId))
            .Select(p => p.PublicId).FirstAsync(ct);
        var reglas = new ReglasDeLaCaja(db, obligaciones, cuentas, contabilidad);
        var deLaRegla = await reglas.EvaluarAsync(
            await PoliticaDeCaja.LeerAsync(parametros, operacion.ValueDate, ct), titularDeLaOperacion, operacion.ValueDate,
            items.Where(i => !i.IsRounding).Select(ItemDeLaRegla.De).ToList(), ct);
        if (deLaRegla.Count > 0) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado(deLaRegla.Select(r => r.Dato).ToList()));
        // 2026-11-26 (pedido del dueño): el descuento por pago anticipado se vuelve a calcular; si cambió (otra fracción, otra cuota), se simula otra vez.
        foreach (var i in items.Where(i => i.AdvanceDiscount > 0m))
        {
            var (descuento, _) = await reglas.DescuentoAsync(i.ProductPublicId!.Value, i.InstallmentNumber!.Value, operacion.ValueDate, ct);
            if (descuento != i.AdvanceDiscount)
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado([new
                {
                    itemId = i.ItemId, code = ErroresDeRecaudo.CodigoDescuentoCambiado,
                    message = $"El descuento por pago anticipado de la cuota {i.InstallmentNumber} cambió de {i.AdvanceDiscount:N2} a {descuento:N2}: vuelva a simular.",
                }]));
        }
        // Feature 032 (2026-12-03, pedido del dueño): el descuento de la opción del concepto vario se vuelve a calcular; si cambió o la opción venció, se repite.
        foreach (var i in items.Where(i => i.ConceptDiscount > 0m))
        {
            var concepto = await db.MiscConcepts.AsNoTracking().FirstAsync(c => c.PublicId == i.MiscConceptPublicId, ct);
            var calculado = await DescuentosDeConceptos.CalcularAsync(db, concepto, i.ConceptDiscountOptionCode ?? string.Empty, i.Amount, operacion.ValueDate,
                operacion.BeneficiaryPersonId ?? operacion.PayerPersonId, ct);
            if (calculado.IsFailure || calculado.Value.Descuento != i.ConceptDiscount)
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado([new
                {
                    itemId = i.ItemId, code = DescuentosDeConceptos.CodigoCambiado,
                    message = calculado.IsFailure
                        ? $"{calculado.Error.Message} Vuelva a agregar el concepto {concepto.Code}."
                        : $"El descuento de {concepto.Code} cambió de {i.ConceptDiscount:N0} a {calculado.Value.Descuento:N0}: vuelva a agregar el concepto.",
                }]));
        }
        var imputacion = OperacionesDeCaja.Imputar(items, medios, sellados, OrdenDeImputacion.InmediatosPrimeroChequeAlFinal, OperacionesDeCaja.Imputacion(operacion));
        if (imputacion.IsFailure) return Result.Failure<ReceiptDto>(imputacion.Error);
        var porcionesPedidas = OperacionesDeCaja.Porciones(imputacion.Value);
        var vueltas = imputacion.Value.Vueltas;
        var efectivo = OperacionesDeCaja.Efectivo(medios, sellados) - vueltas;
        if (efectivo > 0m && sellados.CashBlockCap is { } tope && await SesionesDeCaja.EfectivoAsync(db, sesion, ct) + efectivo > tope)
            return Result.Failure<ReceiptDto>(ErroresDeRecaudo.TopeDeBloqueo(tope));

        var insumos = new
        {
            operacion.PayerPersonId, operacion.BeneficiaryPersonId, operacion.DeliveredByPersonId, operacion.ValueDate,
            Items = items.Select(i => new { i.ItemId, i.Target, i.ProductPublicId, i.LoanModality, i.AccountModality, i.Choice, i.InstallmentNumber, i.Amount,
                i.MiscConceptPublicId, i.CrossDocument, i.AdvanceNoticeAccepted, i.ConceptDiscountOptionCode }),
            Means = medios.Select(m => new { m.MeansId, m.PaymentMeansPublicId, m.Amount, m.Reference, m.VoucherNumber }),
            Portions = porcionesPedidas,
        };
        var huella = HuellaDeRecibo.Calcular(insumos);

        Guid? aprobacionDeFecha = null;
        if (operacion.ValueDate > hoy) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.MovimientoInvalido("La fecha valor no puede ser futura."));
        if (operacion.ValueDate < hoy)
        {
            var maximo = await parametros.EnteroAsync(ParametrosDeRecaudoYTesoreria.CajaFechaValorAnteriorMaxDias, hoy, ct) ?? 0;
            if (hoy.DayNumber - operacion.ValueDate.DayNumber > maximo) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.FechaAnteriorNoAdmitida(maximo));
            if (string.IsNullOrWhiteSpace(operacion.BackdateReason) || operacion.BackdateSupportAttachmentPublicId is null)
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.FechaAnteriorConAprobacion());
            var obtenida = await aprobacion.ExigirAsync(new PedidoDeAprobacionPresente(ApprovalSubjects.ReceiptBackdate, operacion.PublicId,
                $"Recibo con fecha valor {operacion.ValueDate:dd/MM/yyyy}", items.Sum(i => i.Amount), hoy, huella, PermisoDeFechaAnterior, [cajero],
                aprobacionPublicId), ct);
            if (obtenida.IsFailure) return Result.Failure<ReceiptDto>(obtenida.Error);
            aprobacionDeFecha = obtenida.Value.ApprovalRequestPublicId;
        }

        var umbral = await parametros.DecimalAsync(ParametrosDeRecaudoYTesoreria.SarlaftUmbralDeclaracionOrigenFondos, hoy, ct);
        var exigeDeclaracion = (umbral is { } u && efectivo >= u) || items.Any(i => i.RequiresSourceOfFunds);
        if (exigeDeclaracion && operacion.SourceOfFundsDeclarationId is null) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.DeclaracionRequerida(efectivo));

        // 2. Listas.
        var personasDeLaOperacion = new[] { operacion.PayerPersonId, operacion.DeliveredByPersonId ?? 0, operacion.BeneficiaryPersonId ?? 0 }
            .Where(x => x != 0).Distinct().ToList();
        var titulares = await db.People.AsNoTracking().Where(p => items.Select(i => i.BeneficiaryPersonPublicId).Contains(p.PublicId))
            .ToDictionaryAsync(p => p.PublicId, p => p.Id, ct);
        personasDeLaOperacion = personasDeLaOperacion.Union(titulares.Values).Distinct().OrderBy(x => x).ToList();
        // 2026-11-16: el tercero de un concepto vario con tercero fijo o elegido por el cajero (la aseguradora del SOAT) es el tercero contable del concepto, no el
        // titular de lo que se paga: no hace al pagador «tercero», no pide quién efectúa ni se lleva las transacciones en efectivo del registro. Pasa por listas igual.
        var titularesDeLoQueSePaga = await TitularesDeLoQueSePagaAsync(items, titulares, ct);
        // Decisión del dueño del 2026-10-24 (T0115): quien efectúa el pago es obligatorio cuando el efectivo del recibo llega al umbral de la transacción individual
        // (Sarlaft.UmbralTransaccionIndividual, con vigencia; nunca un literal) o cuando el pagador no es el titular de lo que paga; si no, es opcional.
        if (operacion.DeliveredByPersonId is null)
        {
            var umbralIndividual = await parametros.DecimalAsync(ParametrosDeRecaudoYTesoreria.SarlaftUmbralTransaccionIndividual, hoy, ct);
            if (umbralIndividual is { } ui && efectivo >= ui) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.QuienEfectuaRequerido("CashThreshold", ui));
            if (titularesDeLoQueSePaga.Any(t => t != operacion.PayerPersonId))
                return Result.Failure<ReceiptDto>(ErroresDeRecaudo.QuienEfectuaRequerido("PayerIsNotHolder", umbralIndividual));
        }
        // Segunda ronda del 2026-10-27 (D-e; FR-230): las personas que el oficial liberó en esta operación no se consultan otra vez.
        var liberadas = await Compliance.LiberacionesDeLista.PersonasLiberadasAsync(db, operacion.Id, ct);
        var resultadoDeListas = await listas.EvaluarAsync(personasDeLaOperacion.Where(p => !liberadas.Contains(p)).ToList(), operacion.PublicId, ct);
        if (resultadoDeListas == ScreeningOutcomeR.BindingMatch) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ListaVinculante());
        // Feature 015, US14 (T0240; FR-189, FR-203): una coincidencia no vinculante con «Retiene» detiene la confirmación hasta retener el dinero en custodia (la
        // retención es su propio paso, porque un fallo aquí revierte todo); la operación que el oficial ya liberó sigue.
        if (resultadoDeListas == ScreeningOutcomeR.NonBindingMatch && operacion.ReleasedAt is null
            && await Compliance.CumplimientoDeCaja.RetieneAsync(parametros, hoy, ct))
            return Result.Failure<ReceiptDto>(ErroresDeRecaudo.RetencionRequerida());

        // Feature 015, R1 (T0363; FR-046): el recaudo pendiente de aplicar se vuelve a revisar al confirmar (el módulo pudo activarse entre los dos pasos).
        foreach (var i in items.Where(i => i.Target == ApplicationTarget.PendingApplication))
        {
            var noElegible = await new ReglasDelPendiente(obligaciones, cuentas, cargaSinActivar)
                .ElegibleAsync(i.BeneficiaryPersonPublicId, i.PendingTarget ?? ApplicationTarget.Loan, operacion.ValueDate, ct);
            if (noElegible is not null) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado([new { itemId = i.ItemId, code = noElegible.Code, message = noElegible.Message }]));
        }

        // 3. Validación previa contable, por cada medio y cada destino del recibo con las dimensiones que llevará el hecho (US8-1: la pantalla dice el medio, el
        // rol y la combinación sin regla). Hasta la corrida e2e del 2026-10-27 preguntaba sin dimensiones y cualquier regla del rol daba por buena la combinación:
        // quitar la regla de un medio no impedía confirmar con él.
        var evaluacion = await contabilidad.EvaluarAsync(await CombinacionesDelReciboAsync(sesion, items, medios, sellados, operacion.ValueDate, ct), ct);
        if (!evaluacion.Postable && evaluacion.Policy == "Bloquear")
            return Result.Failure<ReceiptDto>(ErroresDeRecaudo.NoContabilizable(evaluacion.Missing));

        // 4. Cerrojos propios en su orden.
        var (oficina, punto) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        await cerrojo.TomarSetupAsync(ct: ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.DiaDelPunto, TablasDeRecaudo.DiasDelPunto, [sesion.CollectionPointDayId], exclusivo: false, ct);
        await cerrojo.BloquearAsync(NivelDeRecaudo.Sesion, TablasDeRecaudo.Sesiones, [sesion.Id], ct: ct);
        await cerrojo.BloquearPagadoresAsync(personasDeLaOperacion, ct);

        // 2026-11-23 (pedido del dueño): lo que se cruza con el medio de un anticipo de concepto no pasa de lo disponible del titular, bajo su cerrojo.
        var titularInterno = operacion.BeneficiaryPersonId ?? operacion.PayerPersonId;
        var usosDeAnticipo = medios.Select(m => (MedioId: sellados.Means.First(x => x.PublicId == m.PaymentMeansPublicId).PaymentMeansId, Valor: m.Amount)).ToList();
        var anticipo = await CreditBalances.AnticiposDeConcepto.ValidarUsoAsync(db, titularInterno, usosDeAnticipo, ct);
        if (anticipo.IsFailure) return Result.Failure<ReceiptDto>(anticipo.Error);
        // Feature 031 (FR-006): lo que se paga con el medio «Saldo a favor» no pasa de los saldos genéricos del titular, bajo el mismo cerrojo.
        var medioDeSaldo = await CreditBalances.SaldoAFavorEnLaCaja.MedioIdAsync(db, parametros, reloj.HoyLocal, ct);
        var usoDeSaldo = await CreditBalances.SaldoAFavorEnLaCaja.ValidarUsoAsync(db, medioDeSaldo, titularInterno, usosDeAnticipo, ct);
        if (usoDeSaldo.IsFailure) return Result.Failure<ReceiptDto>(usoDeSaldo.Error);

        // Feature 015, R1 (T0397; FR-049): el saldo de cada factura comercial otra vez, bajo el cerrojo de la persona (otro recibo pudo cobrarla entre los dos pasos).
        var saldosDeFacturas = new Dictionary<Guid, CommercialReceivableDto>();
        foreach (var i in items.Where(i => i.Target == ApplicationTarget.CommercialReceivable))
        {
            var cxc = await CuentasPorCobrarDeRecaudo.ValidarAsync(db, contabilidad, i.BeneficiaryPersonPublicId, i.CrossDocument, i.Amount, ct);
            if (cxc.IsFailure) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado([new { itemId = i.ItemId, code = cxc.Error.Code, message = cxc.Error.Message }]));
            saldosDeFacturas[i.ItemId] = cxc.Value;
        }

        // 5. Numeración, antes de los contratos.
        var (tipo, prefijo) = await SesionesDeCaja.TipoYPrefijoAsync(db, ReceiptDocumentKind.CashReceipt, punto, ct);
        var numero = await numerador.AsignarAsync(tipo.Code, prefijo, ct);

        // El recibo y sus filas.
        var recibo = new Receipt
        {
            PublicId = operacion.PublicId,
            Number = numero,
            DocumentTypeId = tipo.Id,
            Channel = ReceiptChannel.CashDesk,
            BranchId = oficina,
            CollectionPointId = punto,
            CashBoxId = sesion.CashBoxId,
            CashSessionId = sesion.Id,
            CashierUserId = cajero,
            PayerPersonId = operacion.PayerPersonId,
            DeliveredByPersonId = operacion.DeliveredByPersonId,
            ValueDate = operacion.ValueDate,
            ProposedAccountingDate = operacion.ValueDate,
            RegisteredAt = reloj.UtcNow,
            TotalApplied = items.Sum(i => i.Amount),
            TotalMeans = medios.Sum(m => m.Amount),
            ChangeGiven = vueltas,
            SourceOfFundsDeclarationId = operacion.SourceOfFundsDeclarationId,
            BackdatedApprovalRequestPublicId = aprobacionDeFecha,
            BackdatedReason = operacion.ValueDate < hoy ? operacion.BackdateReason : null,
            PayerIsThirdParty = titularesDeLoQueSePaga.Any(t => t != operacion.PayerPersonId),
            InputsHash = huella,
            OperationKey = clave,
            VerificationCode = CloseCollectionPointDayCommandHandler.CodigoDeVerificacion(),
            // 2026-12-20 (pedido del dueño): las observaciones de la operación («Observaciones (F8)») se imprimen al final del recibo.
            Notes = string.IsNullOrWhiteSpace(operacion.Notes) ? null : operacion.Notes.Trim(),
        };
        db.IssuedReceipts.Add(recibo);
        await db.SaveChangesAsync(ct);

        var filasDeMedios = new Dictionary<Guid, ReceiptMeans>();
        var ordinal = 0;
        foreach (var m in medios)
        {
            var sellado = sellados.Means.First(x => x.PublicId == m.PaymentMeansPublicId);
            var terminal = m.CardTerminalPublicId is { } t
                ? await db.CardTerminals.AsNoTracking().Where(x => x.PublicId == t).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct)
                : null;
            var fila = new ReceiptMeans
            {
                ReceiptId = recibo.Id, Ordinal = ++ordinal, PaymentMeansId = sellado.PaymentMeansId, MeansClass = sellado.Class, Amount = m.Amount,
                Reference = m.Reference?.Trim(), CardTerminalId = terminal, TerminalBatch = m.TerminalBatch?.Trim(), ApprovalCode = m.ApprovalCode?.Trim(),
                VoucherNumber = string.IsNullOrWhiteSpace(m.VoucherNumber) ? null : m.VoucherNumber.Trim(),
                // Feature 022 (T033): de la tarjeta, sólo los cuatro últimos dígitos (validados en CapturaDeMedios).
                Last4 = Setup.MediosDeRecaudo.EsTarjeta(sellado.Class) && !string.IsNullOrWhiteSpace(m.Last4) ? m.Last4.Trim() : null,
                // Segunda ronda del 2026-10-27 (D-f; FR-231): la cuenta propia a la que entró la transferencia o la consignación.
                OwnBankAccountPublicId = Setup.CuentasDeTransferencia.EntraAUnaCuenta(sellado.Class) ? m.OwnBankAccountPublicId : null,
            };
            if (cheques.TryGetValue(m.MeansId!.Value, out var validado))
            {
                var cheque = Checks.ChequesRecibidos.Nuevo(m.Check!, validado, m.Amount, operacion.PayerPersonId, oficina, ReceivedCheckState.Received);
                cheque.ReceiptId = recibo.Id;
                db.ReceivedChecks.Add(cheque);
                await db.SaveChangesAsync(ct);
                fila.ReceivedCheckId = cheque.Id;
            }
            db.ReceiptMeans.Add(fila);
            filasDeMedios[m.MeansId!.Value] = fila;
        }
        var conceptos = items.Where(i => i.MiscConceptPublicId is not null).Select(i => i.MiscConceptPublicId!.Value).ToList();
        var filasDeConceptos = await db.MiscConcepts.AsNoTracking().Where(c => conceptos.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, ct);
        var idsDeConceptos = filasDeConceptos.ToDictionary(c => c.Key, c => c.Value.Id);
        // 2026-12-20 (pedido del dueño): el nombre del producto de cada renglón —la línea de crédito, la de ahorro o aportes (de Cartera por sus puertos) o el
        // concepto vario— se guarda al confirmar; sin respuesta de Cartera queda nulo y el recibo dice el texto genérico.
        var nombresDeLineas = nombresDeProductos is null ? new Dictionary<Guid, string>()
            : await nombresDeProductos.NombresAsync(items.Where(i => i.ProductPublicId is not null && i.Target is ApplicationTarget.Loan or ApplicationTarget.Account)
                .Select(i => new NombresDeProductosDeRecaudo.Producto(i.Target, i.ProductPublicId!.Value, i.BeneficiaryPersonPublicId)).ToList(), operacion.ValueDate, ct);
        var filasDeItems = new Dictionary<Guid, ReceiptApplication>();
        ordinal = 0;
        foreach (var i in items)
        {
            var fila = new ReceiptApplication
            {
                ReceiptId = recibo.Id, Ordinal = ++ordinal, Target = i.Target, ProductPublicId = i.ProductPublicId, ProductNumber = i.ProductNumber,
                BeneficiaryPersonId = titulares.GetValueOrDefault(i.BeneficiaryPersonPublicId, operacion.PayerPersonId),
                LoanModality = (int?)i.LoanModality, AccountModality = (int?)i.AccountModality, PrepaymentChoice = (int?)i.Choice,
                InstallmentNumber = i.InstallmentNumber,
                InstallmentPublicIdsJson = i.InstallmentPublicIds is { Count: > 0 } c ? OperacionesDeCaja.Json(c) : null,
                AdvanceNoticeAccepted = i.AdvanceNoticeAccepted,
                MiscConceptId = i.MiscConceptPublicId is { } mc ? idsDeConceptos.GetValueOrDefault(mc) : null,
                // 2026-12-07 (pedido del dueño): un concepto «por recibo» sin cruce digitado lleva el número de este recibo: cada pago, su cuenta por pagar.
                CrossDocumentReference = i.Target == ApplicationTarget.MiscConcept && i.MiscConceptPublicId is { } cc && filasDeConceptos.TryGetValue(cc, out var conceptoDelItem)
                    ? conceptoDelItem.CruceAlConfirmar(i.CrossDocument, numero) : i.CrossDocument,
                InvoicePublicId = i.InvoicePublicId, Amount = i.Amount,
                ProductName = i.Target == ApplicationTarget.MiscConcept && i.MiscConceptPublicId is { } nc && filasDeConceptos.TryGetValue(nc, out var conceptoConNombre)
                    ? NombresDeProductosDeRecaudo.Recortar(conceptoConNombre.Name)
                    : i.ProductPublicId is { } pp && nombresDeLineas.TryGetValue(pp, out var nombreDeLinea) ? nombreDeLinea : null,
                // 2026-11-26 (pedido del dueño): el descuento por pago anticipado que asume la cooperativa (el asociado pagó Amount menos esto).
                AdvanceDiscount = i.AdvanceDiscount > 0m ? i.AdvanceDiscount : null, AdvanceDiscountFraction = i.AdvanceDiscount > 0m ? i.AdvanceDiscountFraction : null,
                // Feature 032 (2026-12-03, pedido del dueño): el descuento de la opción del concepto vario que asume el fondo.
                ConceptDiscount = i.ConceptDiscount > 0m ? i.ConceptDiscount : null, ConceptDiscountOptionCode = i.ConceptDiscount > 0m ? i.ConceptDiscountOptionCode : null,
                ConceptDiscountFraction = i.ConceptDiscount > 0m ? i.ConceptDiscountFraction : null,
            };
            db.ReceiptApplications.Add(fila);
            filasDeItems[i.ItemId] = fila;
        }
        await db.SaveChangesAsync(ct);
        // 2026-11-23 (pedido del dueño): el anticipo de concepto que se recibió nace como saldo a favor con su concepto; el que se cruzó con su medio se baja.
        await CreditBalances.AnticiposDeConcepto.RegistrarAsync(db, recibo, titularInterno, filasDeItems.Values, filasDeMedios.Values, cajero, reloj.UtcNow, ct);
        await CreditBalances.SaldoAFavorEnLaCaja.RegistrarAsync(db, medioDeSaldo, recibo, titularInterno, filasDeMedios.Values, cajero, reloj.UtcNow, ct);
        // Feature 015, R1 (T0397): el detalle de cada cuenta por cobrar comercial, con el saldo que se consultó.
        foreach (var (itemId, cxc) in saldosDeFacturas)
        {
            var aplicacion = filasDeItems[itemId];
            db.CommercialReceivableApplications.Add(new CommercialReceivableApplication
            {
                ReceiptId = recibo.Id, ReceiptApplicationId = aplicacion.Id, PersonId = aplicacion.BeneficiaryPersonId, InvoiceNumber = cxc.InvoiceNumber,
                AccountingDocumentPublicId = cxc.AccountingDocumentPublicId, ConsultedBalance = cxc.Pending, Amount = aplicacion.Amount,
            });
        }

        var porciones = new List<(ReceiptApplicationPortion Fila, ItemDeCajaDto Item, MedioDeCajaDto Medio)>();
        foreach (var grupo in porcionesPedidas.GroupBy(p => p.ItemId))
        {
            var item = items.First(i => i.ItemId == grupo.Key);
            var porClase = new Dictionary<PaymentMeansClass, int>();
            foreach (var p in grupo)
            {
                var medio = medios.First(m => m.MeansId == p.MeansId);
                var fila = filasDeMedios[p.MeansId];
                var orden = porClase[fila.MeansClass] = porClase.GetValueOrDefault(fila.MeansClass) + 1;
                var porcion = new ReceiptApplicationPortion
                {
                    ReceiptApplicationId = filasDeItems[item.ItemId].Id, ReceiptMeansId = fila.Id, MeansClass = fila.MeansClass, Amount = p.Amount,
                    IdempotencyKey = ClavesDeRecaudo.Porcion(recibo.PublicId, filasDeItems[item.ItemId].PublicId, fila.MeansClass, orden),
                };
                db.ReceiptApplicationPortions.Add(porcion);
                porciones.Add((porcion, item, medio));
            }
        }
        await db.SaveChangesAsync(ct);

        // 6. Contratos: obligaciones antes que cuentas.
        var oficinaPublicId = await db.Branches.AsNoTracking().Where(b => b.Id == oficina).Select(b => (Guid?)b.PublicId).FirstOrDefaultAsync(ct);
        var pagadorPublicId = await db.People.AsNoTracking().Where(p => p.Id == operacion.PayerPersonId).Select(p => p.PublicId).FirstAsync(ct);
        var declaracion = operacion.SourceOfFundsDeclarationId is { } dId
            ? await db.SourceOfFundsDeclarations.AsNoTracking().Where(d => d.Id == dId).Select(d => (Guid?)d.SupportAttachmentPublicId).FirstOrDefaultAsync(ct)
            : null;
        ReferenciaDeRecibo Referencia(MedioDeCajaDto m) => new(numero, hoy, oficinaPublicId, m.Reference, nameof(ReceiptDocumentKind.CashReceipt));
        var rechazos = new List<object>();
        var simulaciones = new List<object>();

        // 2026-11-26 (pedido del dueño): en el orden de los ítems del recibo, así lo vencido de un crédito se aplica antes que su cuota anticipada.
        var deCreditos = porciones.Where(p => p.Item.Target == ApplicationTarget.Loan).OrderBy(p => filasDeItems[p.Item.ItemId].Ordinal).ToList();
        if (deCreditos.Count > 0)
        {
            // 2026-11-26 (pedido del dueño): la última porción de un ítem con descuento por pago anticipado lleva también el descuento, así Cartera recibe la
            // cuota completa en un solo pago y no se entera del descuento.
            var ultimas = deCreditos.GroupBy(p => p.Item.ItemId).Select(g => g.Last().Fila).ToHashSet();
            decimal AlModulo((ReceiptApplicationPortion Fila, ItemDeCajaDto Item, MedioDeCajaDto Medio) p) =>
                p.Fila.Amount + (p.Item.AdvanceDiscount > 0m && ultimas.Contains(p.Fila) ? p.Item.AdvanceDiscount : 0m);
            PagoAAplicar Pago((ReceiptApplicationPortion Fila, ItemDeCajaDto Item, MedioDeCajaDto Medio) p, string? simulacion) => new(p.Fila.IdempotencyKey,
                p.Item.ProductPublicId!.Value, p.Item.LoanModality!.Value, AlModulo(p), operacion.ValueDate, ClavesDeRecaudo.ClaseDelContrato(p.Fila.MeansClass),
                pagadorPublicId, Referencia(p.Medio), p.Item.Choice, p.Item.InstallmentNumber, simulacion);
            var respuestasDeCreditos = new List<RespuestaDelContratoDto<ComprobanteDeAplicacionDto>?>(deCreditos.Count);
            // 2026-11-26 (pedido del dueño): la segunda porción y las siguientes de un mismo crédito (lo vencido y después la cuota anticipada) también se
            // simulan justo antes de aplicarlas, sobre lo que ya aplicaron las anteriores: el paso de ítems las simuló encadenadas en memoria.
            var vistos = new HashSet<Guid>();
            var resimular = deCreditos.Select(p => !vistos.Add(p.Item.ProductPublicId!.Value) || !UnaPorcion(porciones, p.Item)).ToList();
            if (resimular.TrueForAll(r => !r))
            {
                var respuesta = await obligaciones.AplicarAsync(new SolicitudDeAplicacion(ClavesDeRecaudo.Recaudador, FormaDeAplicacion.Interactive,
                    deCreditos.Select(p => Pago(p, p.Item.SimulationId)).ToList(), []), ct);
                respuestasDeCreditos.AddRange(respuesta.Payments);
            }
            else
            {
                // Corrida e2e del 2026-10-26: el contrato de obligaciones (013, en producción) exige en la forma interactiva la simulación de CADA pago, y la
                // de un ítem partido entre dos medios es la del ítem entero: Recaudo mandaba la porción sin simulación y Cartera rechazaba el lote. Cada
                // porción de un ítem partido se simula por su valor justo antes de aplicarla, y se aplica sola, en orden: dentro de la misma transacción
                // la simulación de la segunda ve la primera ya aplicada, que es lo que Cartera recalcula al aplicar. Todo o nada sigue igual (la transacción
                // de IdempotencyBehavior).
                for (var k = 0; k < deCreditos.Count; k++)
                {
                    var p = deCreditos[k];
                    var simulacion = p.Item.SimulationId;
                    if (resimular[k])
                    {
                        var sim = await obligaciones.SimularAsync(new SolicitudDeSimulacion(ClavesDeRecaudo.Recaudador, p.Item.ProductPublicId!.Value,
                            p.Item.LoanModality!.Value, AlModulo(p), operacion.ValueDate, p.Item.Choice, p.Item.InstallmentNumber), ct);
                        if (sim.Result == ResultadoDelContrato.Rejected || sim.Value is null)
                        {
                            respuestasDeCreditos.Add(new RespuestaDelContratoDto<ComprobanteDeAplicacionDto>(ResultadoDelContrato.Rejected, sim.Code, sim.Message,
                                null, sim.Data));
                            continue;
                        }
                        simulacion = sim.Value.SimulationId;
                    }
                    var una = await obligaciones.AplicarAsync(new SolicitudDeAplicacion(ClavesDeRecaudo.Recaudador, FormaDeAplicacion.Interactive,
                        [Pago(p, simulacion)], []), ct);
                    respuestasDeCreditos.Add(una.Payments.Count > 0 ? una.Payments[0] : null);
                }
            }
            for (var k = 0; k < deCreditos.Count; k++)
            {
                var r = respuestasDeCreditos[k];
                if (r is null || r.Result == ResultadoDelContrato.Rejected || r.Value is null)
                {
                    Registrar(r?.Code, r?.Message, r?.Data, deCreditos[k].Item.ItemId, rechazos, simulaciones);
                    continue;
                }
                var (fila, item, _) = deCreditos[k];
                fila.ModuleOperationPublicId = r.Value.OperationPublicId;
                fila.ModuleOperationNumber = r.Value.Number;
                var aplicacion = filasDeItems[item.ItemId];
                aplicacion.ProductNumber ??= r.Value.ObligationNumber;
                aplicacion.ModuleVoucherPublicId ??= r.Value.OperationPublicId;
                aplicacion.ModuleVoucherNumber ??= r.Value.Number;
                if (r.Value.FinalityUntil is { } firmeza && (aplicacion.FinalityUntil is null || firmeza > aplicacion.FinalityUntil)) aplicacion.FinalityUntil = firmeza;
            }
        }

        var deCuentas = porciones.Where(p => p.Item.Target == ApplicationTarget.Account).ToList();
        if (deCuentas.Count > 0 && rechazos.Count == 0 && simulaciones.Count == 0)
        {
            var consignaciones = deCuentas.Select(p => new ConsignacionAAplicar(p.Fila.IdempotencyKey, p.Item.ProductPublicId!.Value,
                p.Item.AccountModality ?? ModalidadDeConsignacion.Free, p.Fila.Amount, operacion.ValueDate, ClavesDeRecaudo.ClaseDelContrato(p.Fila.MeansClass),
                pagadorPublicId, Referencia(p.Medio), p.Item.InstallmentPublicIds, declaracion, null,
                UnaPorcion(porciones, p.Item) ? p.Item.SimulationId : null)).ToList();
            var respuesta = await cuentas.ConsignarAsync(new SolicitudDeConsignacion(ClavesDeRecaudo.Recaudador, FormaDeAplicacion.Interactive, consignaciones, []), ct);
            for (var k = 0; k < deCuentas.Count; k++)
            {
                var r = k < respuesta.Deposits.Count ? respuesta.Deposits[k] : null;
                if (r is null || r.Result == ResultadoDelContrato.Rejected || r.Value is null)
                {
                    Registrar(r?.Code, r?.Message, r?.Data, deCuentas[k].Item.ItemId, rechazos, simulaciones);
                    continue;
                }
                var (fila, item, _) = deCuentas[k];
                fila.ModuleOperationPublicId = r.Value.OperationPublicId;
                fila.ModuleOperationNumber = r.Value.Number;
                var aplicacion = filasDeItems[item.ItemId];
                aplicacion.ProductNumber ??= r.Value.AccountNumber;
                aplicacion.ModuleVoucherPublicId ??= r.Value.OperationPublicId;
                aplicacion.ModuleVoucherNumber ??= r.Value.Number;
            }
        }
        if (rechazos.Count > 0) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.ItemRechazado(rechazos));
        if (simulaciones.Count > 0) return Result.Failure<ReceiptDto>(ErroresDeRecaudo.DistribucionCambiada(simulaciones));

        // 7. Hechos. Feature 015, R1 (T0363): las porciones del recaudo pendiente de aplicar no van en ReciboEmitido sino en RecaudoPendienteReconocido, en línea.
        var naturalezas = await NaturalezasAsync(items, titulares, hoy, ct);
        var aRecibo = porciones.Where(p => p.Item.Target != ApplicationTarget.PendingApplication).Select(p => p.Fila).ToList();
        if (aRecibo.Count > 0)
            await emision.ReciboEmitidoAsync(recibo, filasDeItems.Values.ToList(), filasDeMedios.Values.ToList(), aRecibo, naturalezas, sesion.PublicId, tipo.Code, ct);
        foreach (var i in items.Where(i => i.Target == ApplicationTarget.PendingApplication))
        {
            var aplicacion = filasDeItems[i.ItemId];
            var pendiente = new PendingApplication
            {
                ReceiptId = recibo.Id, ReceiptApplicationId = aplicacion.Id, PersonId = aplicacion.BeneficiaryPersonId, TargetModule = i.PendingTarget ?? ApplicationTarget.Loan,
                LoadObligationPublicId = i.LoadObligationPublicId, ProductReference = i.ProductReference, Amount = i.Amount, ValueDate = operacion.ValueDate, BranchId = oficina,
            };
            db.PendingApplications.Add(pendiente);
            await db.SaveChangesAsync(ct);
            await emision.RecaudoPendienteReconocidoAsync(recibo, pendiente,
                porciones.Where(p => p.Item.ItemId == i.ItemId).Select(p => (p.Fila, filasDeMedios[p.Medio.MeansId!.Value])).ToList(), tipo.Code, ct);
        }

        operacion.Status = CashOperationState.Confirmed;
        operacion.ReceiptId = recibo.Id;
        operacion.OperationKey = clave;
        operacion.ScreeningOutcome = resultadoDeListas;
        await db.SaveChangesAsync(ct);
        await SesionesDeCaja.ProyectarAsync(db, sesion, ct);
        await db.SaveChangesAsync(ct);

        // Feature 015, US14 (T0241): el registro de transacciones en efectivo y sus señales, en la misma transacción.
        if (registroDeEfectivo is not null)
        {
            await registroDeEfectivo.AlConfirmarAsync(recibo, efectivo, titularesDeLoQueSePaga.FirstOrDefault(t => t != operacion.PayerPersonId) is var otro && otro != 0
                ? otro
                : operacion.PayerPersonId, ct);
            await db.SaveChangesAsync(ct);
        }

        await AvisarPagadorOcasionalAsync(operacion, efectivo, umbral, recibo, ct);
        // FR-177: el recibo que ve y recibe un pagador tercero va enmascarado, como en la consulta y la impresión.
        return Result.Success(await RecibosDeCaja.DtoAsync(db, recibo, ct, enmascarar: true));
    }

    private static bool UnaPorcion(IEnumerable<(ReceiptApplicationPortion Fila, ItemDeCajaDto Item, MedioDeCajaDto Medio)> porciones, ItemDeCajaDto item) =>
        porciones.Count(p => p.Item.ItemId == item.ItemId) == 1;

    private static void Registrar(string? codigo, string? mensaje, IReadOnlyDictionary<string, object?>? datos, Guid item, List<object> rechazos,
        List<object> simulaciones)
    {
        if (codigo == CodigoDistribucionCambiadaDeCartera)
            simulaciones.Add(new { itemId = item, simulation = datos?.GetValueOrDefault("simulation") ?? datos });
        else
            rechazos.Add(new { itemId = item, code = codigo ?? "Receipts.Receipt.ContractUnavailable", message = mensaje ?? "El módulo no respondió." });
    }

    /// <summary>
    /// 2026-11-16: los titulares de lo que se paga —los beneficiarios de los ítems— sin los terceros contables de los conceptos varios con tercero fijo o elegido por
    /// el cajero (<see cref="TercerosDeConceptos.EsTerceroContable"/>).
    /// </summary>
    private async Task<IReadOnlyList<int>> TitularesDeLoQueSePagaAsync(IReadOnlyList<ItemDeCajaDto> items, IReadOnlyDictionary<Guid, int> titulares, CancellationToken ct)
    {
        var deConceptos = items.Where(i => i.Target == ApplicationTarget.MiscConcept && i.MiscConceptPublicId is not null).Select(i => i.MiscConceptPublicId!.Value)
            .Distinct().ToList();
        var modos = deConceptos.Count == 0
            ? new Dictionary<Guid, MiscConceptThirdPartyMode>()
            : await db.MiscConcepts.AsNoTracking().Where(c => deConceptos.Contains(c.PublicId)).ToDictionaryAsync(c => c.PublicId, c => c.ThirdPartyMode, ct);
        return items.Where(i => !(i.Target == ApplicationTarget.MiscConcept && i.MiscConceptPublicId is { } c && modos.TryGetValue(c, out var modo)
                                  && TercerosDeConceptos.EsTerceroContable(modo)))
            .Select(i => titulares.TryGetValue(i.BeneficiaryPersonPublicId, out var id) ? id : 0)
            .Where(id => id != 0).Distinct().ToList();
    }

    /// <summary>La naturaleza de cada cuenta de los ítems (para el puente del hecho), leída por el contrato de cuentas.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> NaturalezasAsync(IReadOnlyList<ItemDeCajaDto> items, IReadOnlyDictionary<Guid, int> titulares,
        DateOnly hoy, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, string>();
        foreach (var titular in items.Where(i => i.Target == ApplicationTarget.Account).Select(i => i.BeneficiaryPersonPublicId).Distinct())
        {
            var r = await cuentas.ConsultarAsync(new SolicitudDeConsultaDeCuentas(ClavesDeRecaudo.Recaudador, titular, hoy), ct);
            foreach (var c in r.Value?.Accounts ?? []) resultado[c.AccountPublicId] = c.Nature.ToString();
        }
        _ = titulares;
        return resultado;
    }

    /// <summary>El pagador que no es asociado y paga en efectivo sobre el umbral de la declaración: aviso al oficial (FR-177).</summary>
    private async Task AvisarPagadorOcasionalAsync(CashOperation operacion, decimal efectivo, decimal? umbral, Receipt recibo, CancellationToken ct)
    {
        if (umbral is not { } u || efectivo < u) return;
        var asociado = await db.People.AsNoTracking().Where(p => p.Id == operacion.PayerPersonId).Select(p => p.IsAssociate).FirstOrDefaultAsync(ct);
        if (asociado) return;
        await alertas.LevantarAsync(new AlertaALevantar(TiposDeAlerta.RecaudoPagadorOcasionalSobreUmbral, "Pagador ocasional sobre el umbral",
            string.Create(CultureInfo.InvariantCulture, $"El recibo {recibo.Number} lo pagó en efectivo ({efectivo:N0}) una persona que no es asociada."),
            "Receipt", recibo.PublicId, DedupKey: $"Recaudo.PagadorOcasionalSobreUmbral:{recibo.PublicId:N}", ModuloDeOrigen: "Receipts"), ct);
    }
}
