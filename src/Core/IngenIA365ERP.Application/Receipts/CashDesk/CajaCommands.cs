using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Imputacion;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

// Feature 015, US3 (T0113, T0114; R-07; FR-037 a FR-041, FR-188 a FR-190; contracts/api.md §4; interfaces.md §1): lo que una persona puede pagar, y la
// operación de caja en preparación —pagador, ítems simulados con su módulo, medios e imputación—. Sólo la confirmación (ConfirmacionDeRecibo) mueve dinero.
// Recaudo conoce a Cartera y Captaciones sólo por IContratoDeObligaciones e IContratoDeCuentas, como Recaudador("REC", Receipts). (nuevo)

/// <summary>
/// <c>GET /api/receipts/payables?person=&amp;document=&amp;includeCoDebtor=</c> (<c>Receipts.Receipt.Register</c>, lectura sensible auditada): las obligaciones
/// por <c>ListarAsync</c>, las cuentas por <c>ConsultarAsync</c> y lo exigible por <c>ListarExigiblesAsync</c>, y los conceptos varios de ingreso. Busca la
/// persona por su <c>PublicId</c>, su documento o su código (el lector). (nuevo)
/// </summary>
public sealed record GetPayablesQuery(Guid? PersonPublicId = null, string? Document = null, bool IncludeCoDebtor = false, string? ObligationNumber = null,
    string? DocumentType = null)
    : IRequest<Result<LoQuePuedePagarDto>>;

public sealed class GetPayablesQueryHandler(
    IApplicationDbContext db,
    IContratoDeObligaciones obligaciones,
    IContratoDeCuentas cuentas,
    IBusquedaDeObligaciones busqueda,
    IDateTimeService reloj,
    AuditoriaDeRecaudo auditoria,
    ParametrosDeCaja? parametros = null) : IRequestHandler<GetPayablesQuery, Result<LoQuePuedePagarDto>>
{
    public async Task<Result<LoQuePuedePagarDto>> Handle(GetPayablesQuery request, CancellationToken ct)
    {
        var documento = request.Document?.Trim();
        var porNumero = request.PersonPublicId is null && string.IsNullOrEmpty(documento) && !string.IsNullOrWhiteSpace(request.ObligationNumber)
            ? await PorNumeroAsync(request.ObligationNumber!, ct)
            : null;
        if (porNumero is { IsFailure: true }) return Result.Failure<LoQuePuedePagarDto>(porNumero.Error);
        var buscada = request.PersonPublicId ?? porNumero?.Value;
        Person? persona;
        if (buscada is { } p)
            persona = await db.People.AsNoTracking().FirstOrDefaultAsync(x => x.PublicId == p, ct);
        else if (string.IsNullOrEmpty(documento))
            persona = null;
        else
        {
            // Feature 017 (R3): el documento por el resolvedor (con tipo, exacto; sin tipo y con CC y CE del mismo número, pide el tipo); si no es un
            // documento, el código de la persona.
            var porDocumento = await ResolutorDePersonaPorDocumento.BuscarAsync(db, request.DocumentType, documento, ct);
            if (porDocumento.IsFailure) return Result.Failure<LoQuePuedePagarDto>(porDocumento.Error);
            persona = porDocumento.Value
                ?? await db.People.AsNoTracking().FirstOrDefaultAsync(x => x.LegacyCode == documento, ct);
        }
        if (persona is null) return Result.Failure<LoQuePuedePagarDto>(ErroresDeRecaudo.PersonaNoEncontrada());
        var hoy = reloj.HoyLocal;
        var avisos = new List<string>();

        var deObligaciones = await obligaciones.ListarAsync(new SolicitudDeListado(ClavesDeRecaudo.Recaudador, persona.PublicId, hoy, request.IncludeCoDebtor), ct);
        if (deObligaciones.Result == ResultadoDelContrato.Rejected) avisos.Add(deObligaciones.Message);
        var deCuentas = await cuentas.ConsultarAsync(new SolicitudDeConsultaDeCuentas(ClavesDeRecaudo.Recaudador, persona.PublicId, hoy), ct);
        if (deCuentas.Result == ResultadoDelContrato.Rejected) avisos.Add(deCuentas.Message);
        var exigibles = await cuentas.ListarExigiblesAsync(new SolicitudDeExigibles(ClavesDeRecaudo.Recaudador, [persona.PublicId], hoy), ct);
        if (exigibles.Result == ResultadoDelContrato.Rejected) avisos.Add(exigibles.Message);

        var activos = await db.MiscConcepts.AsNoTracking()
            .Where(c => c.Status == ReceiptsCatalogStatus.Active && c.Direction == MiscConceptDirection.Income && !c.IsSystem)
            .OrderBy(c => c.Code)
            .ToListAsync(ct);
        // 2026-11-16 (pedido del dueño): cómo funciona el tercero de cada concepto, con su tercero fijo y su valor sugerido.
        var fijos = await TercerosDeConceptos.FijosAsync(db, activos, ct);
        // 2026-12-01 (pedido del dueño): el modo del documento cruce y los terceros entre los que elige el cajero.
        var permitidos = await TercerosDeConceptos.PermitidosAsync(db, activos.Select(c => c.Id).ToList(), ct);
        // Feature 032 (2026-12-03, pedido del dueño): las opciones de descuento vigentes de cada concepto (el SOAT).
        var descuentos = await DescuentosDeConceptos.VigentesAsync(db, activos.Where(c => !c.IsAdvance).Select(c => c.Id).ToList(), hoy, ct);
        var conceptos = activos.Select(c => new ConceptoVarioPagableDto(c.PublicId, c.Code, c.Name, c.RequiresThirdParty, c.RequiresCrossDocument, c.RequiresInvoice,
                c.MaxAmount, c.ThirdPartyMode, fijos.GetValueOrDefault(c.Id)?.PublicId, fijos.GetValueOrDefault(c.Id)?.Nombre, c.SuggestedAmount,
                c.CollectedForThirdParty, c.IsAdvance, c.CrossDocumentMode, permitidos.GetValueOrDefault(c.Id) ?? [],
                descuentos.TryGetValue(c.Id, out var opciones) ? opciones : []))
            .ToList();
        var politica = await PoliticaDeCaja.LeerAsync(parametros, hoy, ct);

        await auditoria.LoQuePuedePagarAsync(persona.PublicId, deObligaciones.Value?.Obligations.Count ?? 0, deCuentas.Value?.Accounts.Count ?? 0, ct);
        return Result.Success(new LoQuePuedePagarDto(persona.PublicId, OperacionesDeCaja.Nombre(persona), persona.TaxId, persona.IsAssociate,
            deObligaciones.Value, deCuentas.Value, exigibles.Value, conceptos, avisos, politica.PrelacionPorClase, politica.ConMoraSoloExigible,
            politica.AnticipoMinimoUnaCuota, politica.CargarExigibleAlElegir,
            // 2026-11-23 (pedido del dueño): los anticipos de concepto que la persona tiene para cruzar con su medio.
            await CreditBalances.AnticiposDeConcepto.DisponiblesAsync(db, persona.Id, ct),
            // 2026-11-26 (pedido del dueño): con mora, lo vencido y además anticipar o abonar en el mismo recibo.
            OverdueAllowsAdvance: politica.ConMoraPermiteAnticipar,
            // Feature 031 (FR-006): los saldos a favor genéricos que la caja ofrece como medio, si hay medio configurado.
            CreditBalance: await CreditBalances.SaldoAFavorEnLaCaja.OfrecidoAsync(db, parametros, persona.Id, hoy, ct)));
    }

    /// <summary>
    /// La persona dueña del crédito o de la cuenta con ese número, por el puerto de lectura de Cartera y Captaciones (decisión del dueño del 2026-10-24): Recaudo
    /// no lee <c>LND_</c>. 2026-12-21 (feature 039): también por una parte de la referencia de la obligación, como la placa. Sin coincidencia, <c>Receipts.Payables.PersonNotFound</c>; con dos personas distintas, <c>Receipts.Payables.AmbiguousNumber</c>.
    /// </summary>
    private async Task<Result<Guid>> PorNumeroAsync(string numero, CancellationToken ct)
    {
        var encontradas = await busqueda.PorNumeroAsync(new BusquedaPorNumero(numero) { TambienPorReferencia = true }, ct);
        var personas = encontradas.Select(e => e.PersonPublicId).Distinct().ToList();
        return personas.Count switch
        {
            0 => Result.Failure<Guid>(ErroresDeRecaudo.PersonaNoEncontrada()),
            1 => Result.Success(personas[0]),
            _ => Result.Failure<Guid>(new ErrorConDatos("Receipts.Payables.AmbiguousNumber",
                $"{numero.Trim()} es de productos de personas distintas: busque por el documento.", new { number = numero.Trim() })),
        };
    }
}

/// <summary>
/// <c>GET /api/receipts/payables/obligations/{id}?date=</c> (los permisos de <c>GET /api/receipts/payables</c>) (nuevo; 2026-11-16, pedido del dueño): el detalle de
/// una obligación que el cajero mira antes de cobrar —saldos por concepto, cuotas y lo que cuesta anticipar cada una—, por <c>DetalleAsync</c> del contrato de
/// obligaciones a la fecha pedida (hoy si no viene). Un rechazo del módulo responde su código; sin Cartera activada,
/// <c>Receipts.Payables.ObligationDetailUnavailable</c> con el mensaje del módulo.
/// </summary>
public sealed record GetPayableObligationDetailQuery(Guid ObligationPublicId, DateOnly? Date = null) : IRequest<Result<DetalleDeObligacionDto>>;

public sealed class GetPayableObligationDetailQueryHandler(IContratoDeObligaciones obligaciones, IDateTimeService reloj)
    : IRequestHandler<GetPayableObligationDetailQuery, Result<DetalleDeObligacionDto>>
{
    public async Task<Result<DetalleDeObligacionDto>> Handle(GetPayableObligationDetailQuery request, CancellationToken ct)
    {
        var r = await obligaciones.DetalleAsync(new SolicitudDeDetalle(ClavesDeRecaudo.Recaudador, request.ObligationPublicId, request.Date ?? reloj.HoyLocal), ct);
        if (r is null) return Result.Failure<DetalleDeObligacionDto>(new Error(ErroresDeRecaudo.CodigoDetalleNoDisponible, "Cartera no respondió el detalle de la obligación."));
        if (r.Result == ResultadoDelContrato.Rejected)
            return Result.Failure<DetalleDeObligacionDto>(r.Data is { } datos ? new ErrorConDatos(r.Code, r.Message, datos) : new Error(r.Code, r.Message));
        return r.Value is { } detalle
            ? Result.Success(detalle)
            : Result.Failure<DetalleDeObligacionDto>(new ErrorConDatos(ErroresDeRecaudo.CodigoDetalleNoDisponible, r.Message, new { module = r.Code }));
    }
}

/// <summary>
/// <c>POST /api/receipts/cash-operations</c> (<c>Receipts.Receipt.Register</c>): nace la operación <c>Preparing</c> con su <c>PublicId</c> estable (el del
/// recibo) en la sesión del cajero, con el pagador, el titular cuando paga un tercero y quien efectúa (FR-191). (nuevo)
/// </summary>
public sealed record CreateCashOperationCommand(
    Guid SessionPublicId,
    Guid PayerPersonPublicId,
    Guid? BeneficiaryPersonPublicId = null,
    Guid? DeliveredByPersonPublicId = null,
    DateOnly? ValueDate = null,
    string? BackdateReason = null,
    Guid? BackdateSupportAttachmentPublicId = null) : IRequest<Result<CashOperationDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class CreateCashOperationCommandValidator : AbstractValidator<CreateCashOperationCommand>
{
    public CreateCashOperationCommandValidator()
    {
        RuleFor(x => x.SessionPublicId).NotEmpty();
        RuleFor(x => x.PayerPersonPublicId).NotEmpty().WithMessage("Indique quién paga.");
        RuleFor(x => x.BackdateReason).MaximumLength(500);
    }
}

public sealed class CreateCashOperationCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IDateTimeService reloj, IListasDeRecaudo? listas = null)
    : IRequestHandler<CreateCashOperationCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(CreateCashOperationCommand request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.SesionRequerida());
        var operable = SesionesDeCaja.Operable(sesion);
        if (operable.IsFailure) return Result.Failure<CashOperationDto>(operable.Error);

        async Task<int?> PersonaAsync(Guid? id) => id is { } g
            ? await db.People.AsNoTracking().Where(p => p.PublicId == g).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct)
            : null;
        var pagador = await PersonaAsync(request.PayerPersonPublicId);
        if (pagador is null) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.PersonaNoEncontrada());
        var titular = await PersonaAsync(request.BeneficiaryPersonPublicId);
        if (request.BeneficiaryPersonPublicId is not null && titular is null) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.PersonaNoEncontrada());
        var efectua = await PersonaAsync(request.DeliveredByPersonPublicId);
        if (request.DeliveredByPersonPublicId is not null && efectua is null) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.PersonaNoEncontrada());

        var operacion = new CashOperation
        {
            CashSessionId = sesion.Id,
            PayerPersonId = pagador.Value,
            BeneficiaryPersonId = titular == pagador ? null : titular,
            DeliveredByPersonId = efectua,
            ValueDate = request.ValueDate ?? reloj.HoyLocal,
            BackdateReason = request.BackdateReason?.Trim(),
            BackdateSupportAttachmentPublicId = request.BackdateSupportAttachmentPublicId,
        };
        db.CashOperations.Add(operacion);
        await db.SaveChangesAsync(ct);
        // Feature 015, US14 (T0240; FR-098, FR-203): pagador, titular y quien efectúa contra las listas desde que nace la operación. La vinculante la bloquea sin medios
        // ni confirmación (la alerta al oficial es inmediata); la no vinculante queda anotada para la confirmación.
        if (listas is not null)
        {
            var personas = new[] { pagador.Value, titular ?? 0, efectua ?? 0 }.Where(x => x != 0).Distinct().OrderBy(x => x).ToList();
            operacion.ScreeningOutcome = await listas.EvaluarAsync(personas, operacion.PublicId, ct);
            if (operacion.ScreeningOutcome == Domain.Enums.Receipts.ScreeningOutcomeR.BindingMatch) operacion.Status = CashOperationState.Blocked;
            await db.SaveChangesAsync(ct);
        }
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, operacion, ct));
    }
}

/// <summary><c>GET /api/receipts/cash-operations/{id}</c> (<c>Receipts.Receipt.Register</c>). (nuevo)</summary>
public sealed record GetCashOperationQuery(Guid PublicId) : IRequest<Result<CashOperationDto>>;

public sealed class GetCashOperationQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance) : IRequestHandler<GetCashOperationQuery, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(GetCashOperationQuery request, CancellationToken ct) =>
        await OperacionesDeCaja.VisibleAsync(db, alcance, request.PublicId, seguir: false, ct) is { } v
            ? Result.Success(await OperacionesDeCaja.DtoAsync(db, v.Operacion, ct))
            : Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
}

/// <summary>
/// <c>PUT /api/receipts/cash-operations/{id}/items</c> (<c>Receipts.Receipt.Register</c>): las aplicaciones elegidas, cada una simulada con su módulo —el crédito
/// por <c>SimularAsync</c> del contrato de obligaciones (el abono extraordinario trae sus dos alternativas), la cuenta por el de cuentas—, y los conceptos
/// varios con sus reglas. Un rechazo de un módulo responde <c>Receipts.Receipt.ItemRejected</c> con <c>data.items[]</c> y nada cambia. (nuevo)
/// </summary>
public sealed record UpdateCashOperationItemsCommand(Guid OperationPublicId, IReadOnlyList<ItemPedidoDto> Items)
    : IRequest<Result<CashOperationDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateCashOperationItemsCommandValidator : AbstractValidator<UpdateCashOperationItemsCommand>
{
    public UpdateCashOperationItemsCommandValidator()
    {
        RuleFor(x => x.OperationPublicId).NotEmpty();
        RuleFor(x => x.Items).NotNull();
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.Amount).GreaterThan(0m);
            i.RuleFor(x => x.Target).Must(t => t is ApplicationTarget.Loan or ApplicationTarget.Account or ApplicationTarget.MiscConcept
                    or ApplicationTarget.PendingApplication or ApplicationTarget.CommercialReceivable)
                .WithMessage("La caja cobra créditos, cuentas, conceptos varios y recaudo pendiente de aplicar.");
            // Feature 015, R1 (T0363): el pendiente dice a qué módulo irá.
            i.RuleFor(x => x.PendingTarget).Must(t => t is ApplicationTarget.Loan or ApplicationTarget.Account)
                .When(x => x.Target == ApplicationTarget.PendingApplication).WithMessage("Diga si el pendiente es de un crédito o de una cuenta.");
            i.RuleFor(x => x.ProductPublicId).NotEmpty().When(x => x.Target is ApplicationTarget.Loan or ApplicationTarget.Account);
            i.RuleFor(x => x.LoanModality).NotNull().When(x => x.Target == ApplicationTarget.Loan);
            i.RuleFor(x => x.AccountModality).NotNull().When(x => x.Target == ApplicationTarget.Account);
            i.RuleFor(x => x.MiscConceptPublicId).NotEmpty().When(x => x.Target == ApplicationTarget.MiscConcept);
            i.RuleFor(x => x.CrossDocument).MaximumLength(60);
        });
    }
}

/// <remarks>
/// 2026-11-16 (pedido del dueño): antes de simular, las reglas de la caja (<see cref="ReglasDeLaCaja"/>: bloqueos y modalidades de cada crédito, con mora sólo lo
/// exigible, al menos una cuota sin mora y la prelación por clase) rechazan sus ítems con el mismo <c>data.items[]</c>; un concepto vario toma su tercero según
/// cómo funciona (<see cref="TercerosDeConceptos"/>).
/// </remarks>
public sealed class UpdateCashOperationItemsCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    IContratoDeObligaciones obligaciones,
    IContratoDeCuentas cuentas,
    IConsultaDeCargaSinActivar? carga = null,
    IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaRecaudo? contabilidad = null,
    ParametrosDeCaja? parametros = null) : IRequestHandler<UpdateCashOperationItemsCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(UpdateCashOperationItemsCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        var (operacion, _) = v;
        if (operacion.Status != CashOperationState.Preparing) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        var titularPorDefecto = await db.People.AsNoTracking().Where(p => p.Id == (operacion.BeneficiaryPersonId ?? operacion.PayerPersonId))
            .Select(p => p.PublicId).FirstAsync(ct);

        // 2026-12-01 (Caja.RedondeoAlPeso): el redondeo que puso la caja no lo elige el cajero: si vuelve con los ítems, se descarta y se calcula otra vez.
        var redondeosGuardados = OperacionesDeCaja.Items(operacion).Where(i => i.IsRounding).Select(i => i.ItemId).ToHashSet();
        // Cada ítem con su identificador desde ahora: las reglas de la caja lo nombran en su rechazo.
        var pedidos = request.Items.Where(p => p.ItemId is not { } id || !redondeosGuardados.Contains(id))
            .Select(p => p with { ItemId = p.ItemId ?? Guid.NewGuid() }).ToList();
        var politica = await PoliticaDeCaja.LeerAsync(parametros, operacion.ValueDate, ct);
        var reglas = new ReglasDeLaCaja(db, obligaciones, cuentas, contabilidad);
        var porLaRegla = (await reglas.EvaluarAsync(politica, titularPorDefecto, operacion.ValueDate,
                pedidos.Select(p => new ItemDeLaRegla(p.ItemId!.Value, p.Target, p.Amount, p.ProductPublicId, p.BeneficiaryPersonPublicId ?? titularPorDefecto,
                    p.LoanModality, p.InstallmentNumber, p.CrossDocument, p.PendingTarget, p.ApplyAdvanceDiscount)).ToList(), ct))
            .ToDictionary(r => r.ItemId);

        var items = new List<ItemDeCajaDto>();
        var rechazos = new List<object>();
        // 2026-11-26 (pedido del dueño): los ítems ya simulados de cada crédito, en orden: el siguiente se simula sobre lo que ellos dejan (lo vencido y después
        // la cuota anticipada), como Cartera los aplica al confirmar.
        var previos = new Dictionary<Guid, List<PagoPrevioDeSimulacion>>();
        foreach (var pedido in pedidos)
        {
            var id = pedido.ItemId!.Value;
            var titular = pedido.BeneficiaryPersonPublicId ?? titularPorDefecto;
            if (porLaRegla.TryGetValue(id, out var regla)) { rechazos.Add(regla.Dato); continue; }
            switch (pedido.Target)
            {
                case ApplicationTarget.Loan:
                {
                    if (!previos.TryGetValue(pedido.ProductPublicId!.Value, out var antes)) previos[pedido.ProductPublicId.Value] = antes = [];
                    var r = await obligaciones.SimularAsync(new SolicitudDeSimulacion(ClavesDeRecaudo.Recaudador, pedido.ProductPublicId!.Value, pedido.LoanModality!.Value,
                        pedido.Amount, operacion.ValueDate, pedido.Choice, pedido.InstallmentNumber) { Previous = [.. antes] }, ct);
                    if (r.Result == ResultadoDelContrato.Rejected || r.Value is null) { rechazos.Add(new { itemId = id, code = r.Code, message = r.Message }); continue; }
                    antes.Add(new PagoPrevioDeSimulacion(pedido.LoanModality.Value, pedido.Amount, pedido.Choice, pedido.InstallmentNumber));
                    var s = r.Value;
                    var alternativas = s.Alternatives.Select(a => new AlternativaDeAbonoDto(a.Choice, a.AppliedAmount, a.NewPlan)).ToList();
                    var anticipadoSinCapital = pedido.LoanModality == ModalidadDePago.Advance && s.Distribution.All(d => d.Concept != ConceptoDeObligacion.Principal);
                    // 2026-11-26 (pedido del dueño): el descuento por pago anticipado que pidió el cajero (las reglas ya lo admitieron).
                    var (descuento, fraccion) = pedido.ApplyAdvanceDiscount && pedido.InstallmentNumber is { } cuotaConDescuento
                        ? await reglas.DescuentoAsync(pedido.ProductPublicId.Value, cuotaConDescuento, operacion.ValueDate, ct)
                        : (0m, 0m);
                    items.Add(new ItemDeCajaDto(id, pedido.Target, pedido.Amount, pedido.ProductPublicId, null, titular, pedido.LoanModality, null, pedido.Choice,
                        pedido.InstallmentNumber, null, pedido.AdvanceNoticeAccepted, null, null, null, s.SimulationId, s.AppliedAmount, s.Surplus,
                        anticipadoSinCapital, false, alternativas, AvisosDelContratoDeObligaciones.Textos(s.Notices))
                    {
                        Breakdown = DesgloseDelPago.DeCredito(s), AdvanceDiscount = descuento, AdvanceDiscountFraction = descuento > 0m ? fraccion : null,
                    });
                    break;
                }
                case ApplicationTarget.Account:
                {
                    var r = await cuentas.SimularAsync(new SolicitudDeSimulacionDeCuenta(ClavesDeRecaudo.Recaudador, "Deposit", pedido.ProductPublicId!.Value,
                        pedido.Amount, operacion.ValueDate, ClaseDeMedioDeRecaudo.Cash, [], null, pedido.AccountModality), ct);
                    if (r.Result == ResultadoDelContrato.Rejected || r.Value is null || !r.Value.Allowed)
                    {
                        rechazos.Add(new { itemId = id, code = r.Code, message = r.Message });
                        continue;
                    }
                    items.Add(new ItemDeCajaDto(id, pedido.Target, pedido.Amount, pedido.ProductPublicId, null, titular, null, pedido.AccountModality, null, null,
                        pedido.InstallmentPublicIds, false, null, null, null, r.Value.SimulationId, pedido.Amount, 0m, false, r.Value.RequiresSourceOfFunds, [],
                        r.Value.Notices) { Breakdown = DesgloseDelPago.DeCuenta(r.Value) });
                    break;
                }
                case ApplicationTarget.PendingApplication:
                {
                    // Feature 015, R1 (T0363; FR-046, D14): sólo para una persona de una carga aplicada sin activar; si no, el ítem se rechaza con el motivo.
                    var error = await new ReglasDelPendiente(obligaciones, cuentas, carga).ElegibleAsync(titular, pedido.PendingTarget!.Value, operacion.ValueDate, ct);
                    if (error is not null) { rechazos.Add(new { itemId = id, code = error.Code, message = error.Message }); continue; }
                    items.Add(new ItemDeCajaDto(id, pedido.Target, pedido.Amount, null, pedido.ProductReference, titular, null, null, null, null, null, false, null, null,
                        null, null, pedido.Amount, 0m, false, false, [], ["Recaudo pendiente de aplicar: se aplica el día de la activación del módulo."],
                        pedido.PendingTarget, pedido.LoadObligationPublicId, pedido.ProductReference?.Trim()));
                    break;
                }
                case ApplicationTarget.CommercialReceivable:
                {
                    // Feature 015, R1 (T0397; FR-049): la factura con saldo, por no más que el saldo; nunca como concepto vario.
                    if (contabilidad is null) { rechazos.Add(new { itemId = id, code = ErroresDeCuentasPorCobrar.CodigoNoExiste, message = "No hay consulta de Contabilidad." }); continue; }
                    var cxc = await CuentasPorCobrarDeRecaudo.ValidarAsync(db, contabilidad, titular, pedido.CrossDocument, pedido.Amount, ct);
                    if (cxc.IsFailure) { rechazos.Add(new { itemId = id, code = cxc.Error.Code, message = cxc.Error.Message }); continue; }
                    items.Add(new ItemDeCajaDto(id, pedido.Target, pedido.Amount, null, cxc.Value.InvoiceNumber, titular, null, null, null, null, null, false, null,
                        cxc.Value.InvoiceNumber, cxc.Value.AccountingDocumentPublicId, null, pedido.Amount, 0m, false, false, [],
                        [string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Saldo de la factura {cxc.Value.InvoiceNumber}: {cxc.Value.Pending:N2}.")]));
                    break;
                }
                default:
                {
                    var concepto = await db.MiscConcepts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == pedido.MiscConceptPublicId, ct);
                    // 2026-12-01 (pedido del dueño): el documento cruce del período lo pone el servidor con la fecha valor si el ítem no trae otro. 2026-12-07: «por
                    // recibo» lo deja vacío y lo completa el número del recibo al confirmarlo, así que aquí no se exige.
                    var cruce = concepto is null ? pedido.CrossDocument : concepto.CruceDelItem(pedido.CrossDocument, operacion.ValueDate);
                    var error = ReglasDeConcepto.Validar(concepto, pedido with { CrossDocument = cruce }, operacion.BeneficiaryPersonId is not null || pedido.BeneficiaryPersonPublicId is not null
                        || concepto?.ThirdPartyMode == MiscConceptThirdPartyMode.FixedThirdParty);
                    // 2026-12-01: y lo que exige la cuenta a la que va (el documento cruce que la cuenta pide y el concepto no) se pide aquí, no en la bandeja.
                    if (error is null && contabilidad is not null && string.IsNullOrWhiteSpace(cruce) && !concepto!.CruceLoCompletaElDocumento
                        && (await contabilidad.CuentasDeConceptosVariosAsync([concepto!.Code], operacion.ValueDate, ct)).GetValueOrDefault(concepto.Code) is { RequiresCrossDocument: true })
                        error = ErroresDeRecaudo.CruceRequerido(concepto.Code);
                    if (error is not null) { rechazos.Add(new { itemId = id, code = error.Code, message = error.Message }); continue; }
                    // 2026-11-16 (pedido del dueño): el tercero según cómo funciona el concepto —quien paga, el tercero fijo (se fuerza) o el que elige el cajero—.
                    var tercero = await TercerosDeConceptos.BeneficiarioAsync(db, concepto!, pedido.BeneficiaryPersonPublicId, titular, ct);
                    if (tercero.IsFailure) { rechazos.Add(new { itemId = id, code = tercero.Error.Code, message = tercero.Error.Message }); continue; }
                    // Feature 032 (2026-12-03, pedido del dueño): la opción de descuento que eligió el cajero; la persona paga el valor menos el descuento.
                    var (descuentoDelConcepto, opcionDelConcepto) = (0m, (Domain.Entities.Receipts.Configuration.MiscConceptDiscountOption?)null);
                    if (!string.IsNullOrWhiteSpace(pedido.DiscountOptionCode))
                    {
                        var calculado = await DescuentosDeConceptos.CalcularAsync(db, concepto!, pedido.DiscountOptionCode, pedido.Amount, operacion.ValueDate,
                            operacion.BeneficiaryPersonId ?? operacion.PayerPersonId, ct);
                        if (calculado.IsFailure) { rechazos.Add(new { itemId = id, code = calculado.Error.Code, message = calculado.Error.Message }); continue; }
                        (descuentoDelConcepto, opcionDelConcepto) = calculado.Value;
                    }
                    items.Add(new ItemDeCajaDto(id, pedido.Target, pedido.Amount, null, concepto!.Code, tercero.Value, null, null, null, null, null, false,
                        pedido.MiscConceptPublicId, cruce?.Trim(), pedido.InvoicePublicId, null, pedido.Amount, 0m, false, false, [],
                        opcionDelConcepto is null ? [] : [$"Descuento {opcionDelConcepto.Code} · {opcionDelConcepto.Name}: {descuentoDelConcepto:N0}; paga {pedido.Amount - descuentoDelConcepto:N0}."])
                    {
                        ConceptDiscount = descuentoDelConcepto, ConceptDiscountOptionCode = opcionDelConcepto?.Code,
                        ConceptDiscountFraction = opcionDelConcepto is { Amount: not > 0m } o ? o.Fraction : null,
                    });
                    break;
                }
            }
        }
        if (rechazos.Count > 0) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.ItemRechazado(rechazos));
        if (politica.RedondeoAlPeso) items = await RedondeoAlPeso.AgregarAsync(obligaciones, operacion.ValueDate, items, previos, ct);

        operacion.ItemsJson = OperacionesDeCaja.Json(items);
        // Los ítems cambiaron: la imputación anterior ya no vale.
        operacion.ImputationJson = "[]";
        operacion.ImputationFixed = false;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, operacion, ct));
    }
}

/// <summary>Las reglas de un concepto vario en un recibo (FR-050, FR-179). (nuevo)</summary>
internal static class ReglasDeConcepto
{
    public static Error? Validar(Domain.Entities.Receipts.Configuration.MiscConcept? concepto, ItemPedidoDto pedido, bool conTercero)
    {
        if (concepto is null || concepto.Status != ReceiptsCatalogStatus.Active || concepto.Direction != MiscConceptDirection.Income)
            return ErroresDeRecaudo.ConceptoInvalido();
        if (concepto.RequiresInvoice && pedido.InvoicePublicId is null) return ErroresDeRecaudo.FacturaRequerida(concepto.Code);
        if (concepto.RequiresCrossDocument && !concepto.CruceLoCompletaElDocumento && string.IsNullOrWhiteSpace(pedido.CrossDocument))
            return ErroresDeRecaudo.CruceRequerido(concepto.Code);
        if (concepto.RequiresThirdParty && !conTercero && pedido.BeneficiaryPersonPublicId is null) return ErroresDeRecaudo.TerceroRequerido(concepto.Code);
        if (concepto.MaxAmount is { } maximo && pedido.Amount > maximo)
            return new ErrorConDatos(ErroresDeRecaudo.CodigoConceptoInvalido, $"El concepto {concepto.Code} admite hasta {maximo:N0}.", new { max = maximo });
        return null;
    }
}

/// <summary>
/// <c>PUT /api/receipts/cash-operations/{id}/means</c> (<c>Receipts.Receipt.Register</c>): los medios —sellados en la sesión—, el bono de número único que no
/// se repite, y la imputación propuesta por <c>ImputacionDeMedios</c> con el orden de <c>Recibo.OrdenDeImputacion</c> o la fijada por el cajero (sólo se
/// valida). Con efectivo, el tope de bloqueo de la caja se respeta (<c>Receipts.Session.CashBlockCapReached</c>, FR-181). (nuevo)
/// </summary>
public sealed record UpdateCashOperationMeansCommand(Guid OperationPublicId, IReadOnlyList<MedioDeCajaDto> Means, IReadOnlyList<PorcionDeCajaDto>? FixedImputation = null)
    : IRequest<Result<CashOperationDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class UpdateCashOperationMeansCommandValidator : AbstractValidator<UpdateCashOperationMeansCommand>
{
    public UpdateCashOperationMeansCommandValidator()
    {
        RuleFor(x => x.OperationPublicId).NotEmpty();
        RuleFor(x => x.Means).NotEmpty().WithMessage("Registre al menos un medio.");
        RuleForEach(x => x.Means).ChildRules(m =>
        {
            m.RuleFor(x => x.Amount).GreaterThan(0m);
            m.RuleFor(x => x.Reference).MaximumLength(80);
            m.RuleFor(x => x.VoucherNumber).MaximumLength(40);
            m.RuleFor(x => x.ApprovalCode).MaximumLength(20);
            m.RuleFor(x => x.TerminalBatch).MaximumLength(20);
            // Feature 022 (T033, FR-04A): exactamente cuatro dígitos, como en ventas; nunca el número de la tarjeta.
            m.RuleFor(x => x.Last4).Matches(@"^\d{4}$").When(x => !string.IsNullOrEmpty(x.Last4))
                .WithMessage("Los últimos dígitos de la tarjeta son exactamente cuatro números.");
        });
    }
}

public sealed class UpdateCashOperationMeansCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<UpdateCashOperationMeansCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(UpdateCashOperationMeansCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        var (operacion, sesion) = v;
        if (operacion.Status == CashOperationState.Blocked) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.ListaVinculante());
        if (operacion.Status != CashOperationState.Preparing) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        var items = OperacionesDeCaja.Items(operacion);
        if (items.Count == 0) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionSinItems());
        var sellados = ValoresSelladosDeLaSesion.De(sesion);

        var medios = request.Means.Select(m => m with { MeansId = m.MeansId ?? Guid.NewGuid() }).ToList();
        foreach (var m in medios.Where(m => !string.IsNullOrWhiteSpace(m.VoucherNumber)))
        {
            var medioId = sellados.Means.FirstOrDefault(x => x.PublicId == m.PaymentMeansPublicId)?.PaymentMeansId;
            var bono = m.VoucherNumber!.Trim();
            if (medioId is { } id && await db.ReceiptMeans.AsNoTracking().AnyAsync(x => x.PaymentMeansId == id && x.VoucherNumber == bono, ct))
                return Result.Failure<CashOperationDto>(ErroresDeRecaudo.BonoUsado(bono));
        }
        // Feature 015, R1 (T0357; FR-024, FR-031, FR-041): tarjetas con datáfono, lote y aprobación (sin el número), bono con número único, «otro» con referencia.
        var captura = await CapturaDeMedios.ValidarAsync(db, sellados, medios, ct);
        if (captura.IsFailure) return Result.Failure<CashOperationDto>(captura.Error);
        // Segunda ronda del 2026-10-27 (D-f; FR-231): la transferencia y la consignación llevan la cuenta propia elegida entre las habilitadas en la caja (con una, se propone).
        var conCuenta = await Setup.CuentasDeTransferencia.ResolverAsync(db, sesion, sellados, medios, ct);
        if (conCuenta.IsFailure) return Result.Failure<CashOperationDto>(conCuenta.Error);
        medios = conCuenta.Value;
        // Feature 015, US15 (T0217; FR-083, FR-084, FR-086): un cheque trae sus datos y pasa sus reglas antes de imputarse (va al final, D35).
        foreach (var m in medios.Where(m => sellados.Means.FirstOrDefault(x => x.PublicId == m.PaymentMeansPublicId)?.Class == PaymentMeansClass.Check))
        {
            var cheque = await Checks.ChequesRecibidos.ValidarAsync(db, parametros, m.Check, m.Amount, operacion.PayerPersonId, reloj.HoyLocal, enCustodia: false, ct);
            if (cheque.IsFailure) return Result.Failure<CashOperationDto>(cheque.Error);
        }

        var orden = await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.ReciboOrdenDeImputacion, reloj.HoyLocal, ct) == nameof(OrdenDeImputacion.ElegidoEnCaja)
            ? OrdenDeImputacion.ElegidoEnCaja
            : OrdenDeImputacion.InmediatosPrimeroChequeAlFinal;
        var imputacion = OperacionesDeCaja.Imputar(items, medios, sellados, orden, request.FixedImputation);
        if (imputacion.IsFailure) return Result.Failure<CashOperationDto>(imputacion.Error);

        var efectivo = OperacionesDeCaja.Efectivo(medios, sellados) - imputacion.Value.Vueltas;
        if (efectivo > 0m && sellados.CashBlockCap is { } tope && await SesionesDeCaja.EfectivoAsync(db, sesion, ct) + efectivo > tope)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.TopeDeBloqueo(tope));

        operacion.MeansJson = OperacionesDeCaja.Json(medios);
        operacion.ImputationJson = OperacionesDeCaja.Json(OperacionesDeCaja.Porciones(imputacion.Value));
        operacion.ImputationFixed = request.FixedImputation is not null;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, operacion, ct));
    }
}

/// <summary>
/// <c>POST /api/receipts/cash-operations/{id}/declaration</c> (<c>Receipts.Receipt.Register</c>): la declaración de origen de fondos con su soporte (FR-094),
/// que la confirmación exige cuando el efectivo pasa de <c>Sarlaft.UmbralDeclaracionOrigenFondos</c> o un módulo la pidió. (nuevo)
/// </summary>
public sealed record DeclareSourceOfFundsCommand(Guid OperationPublicId, string Origin, decimal CashAmount, Guid SupportAttachmentPublicId)
    : IRequest<Result<CashOperationDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class DeclareSourceOfFundsCommandValidator : AbstractValidator<DeclareSourceOfFundsCommand>
{
    public DeclareSourceOfFundsCommandValidator()
    {
        RuleFor(x => x.OperationPublicId).NotEmpty();
        RuleFor(x => x.Origin).NotEmpty().MaximumLength(500);
        RuleFor(x => x.CashAmount).GreaterThan(0m);
        RuleFor(x => x.SupportAttachmentPublicId).NotEmpty().WithMessage("Adjunte el soporte de la declaración.");
    }
}

public sealed class DeclareSourceOfFundsCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, IDateTimeService reloj)
    : IRequestHandler<DeclareSourceOfFundsCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(DeclareSourceOfFundsCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        var operacion = v.Operacion;
        if (operacion.Status != CashOperationState.Preparing) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        var declaracion = new SourceOfFundsDeclaration
        {
            PersonId = operacion.DeliveredByPersonId ?? operacion.PayerPersonId,
            ReceiptOperationPublicId = operacion.PublicId,
            CashAmount = request.CashAmount,
            Origin = request.Origin.Trim(),
            SupportAttachmentPublicId = request.SupportAttachmentPublicId,
            DeclaredAt = reloj.UtcNow,
            RequiredBy = SourceOfFundsRequiredBy.ReceiptsThreshold,
        };
        db.SourceOfFundsDeclarations.Add(declaracion);
        await db.SaveChangesAsync(ct);
        operacion.SourceOfFundsDeclarationId = declaracion.Id;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, operacion, ct));
    }
}

/// <summary><c>POST /api/receipts/cash-operations/{id}/abandon</c> (<c>Receipts.Receipt.Register</c>): la operación se abandona sin dejar nada. (nuevo)</summary>
public sealed record AbandonCashOperationCommand(Guid OperationPublicId) : IRequest<Result<CashOperationDto>>, IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class AbandonCashOperationCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<AbandonCashOperationCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(AbandonCashOperationCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        if (v.Operacion.Status is not (CashOperationState.Preparing or CashOperationState.Blocked))
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        v.Operacion.Status = CashOperationState.Abandoned;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, v.Operacion, ct));
    }
}

/// <summary>
/// <c>PUT /api/receipts/cash-operations/{id}/delivered-by</c> (<c>Receipts.Receipt.Register</c>; decisión del dueño del 2026-10-24 sobre T0115): registra (o quita, con
/// nulo) quién efectúa el pago en la ventanilla de una operación en preparación; la confirmación lo exige con el efectivo en el umbral de la transacción individual
/// o cuando el pagador no es el titular (<c>Receipts.Compliance.DeliveredByRequired</c>). (nuevo)
/// </summary>
public sealed record SetCashOperationDeliveredByCommand(Guid OperationPublicId, Guid? DeliveredByPersonPublicId) : IRequest<Result<CashOperationDto>>,
    IOperacionIdempotente, IEscrituraDeRecaudo
{
    public Guid OperationKey { get; init; }
}

public sealed class SetCashOperationDeliveredByCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<SetCashOperationDeliveredByCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(SetCashOperationDeliveredByCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        if (v.Operacion.Status != CashOperationState.Preparing) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        int? persona = null;
        if (request.DeliveredByPersonPublicId is { } p)
        {
            persona = await db.People.AsNoTracking().Where(x => x.PublicId == p).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
            if (persona is null) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.PersonaNoEncontrada());
        }
        v.Operacion.DeliveredByPersonId = persona;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, v.Operacion, ct));
    }
}

/// <summary>
/// <c>PUT /api/receipts/cash-operations/{id}/notes</c> (<c>Receipts.Receipt.Register</c>; pedido del dueño del 2026-12-20): las observaciones del recibo
/// («Observaciones (F8)») de una operación en preparación, hasta <see cref="SetCashOperationNotesCommand.Largo"/> caracteres; vacías o nulas las quitan. Se copian
/// al recibo al confirmar y se imprimen al final. (nuevo)
/// </summary>
public sealed record SetCashOperationNotesCommand(Guid OperationPublicId, string? Notes) : IRequest<Result<CashOperationDto>>, IOperacionIdempotente,
    IEscrituraDeRecaudo
{
    /// <summary>El largo de <c>RCD_CashOperations.Notes</c> y <c>RCD_Receipts.Notes</c>.</summary>
    public const int Largo = 500;

    public Guid OperationKey { get; init; }
}

public sealed class SetCashOperationNotesCommandValidator : AbstractValidator<SetCashOperationNotesCommand>
{
    public SetCashOperationNotesCommandValidator()
    {
        RuleFor(x => x.OperationPublicId).NotEmpty();
        RuleFor(x => x.Notes).Must(n => n is null || n.Trim().Length <= SetCashOperationNotesCommand.Largo)
            .WithMessage($"Las observaciones admiten hasta {SetCashOperationNotesCommand.Largo} caracteres.");
    }
}

public sealed class SetCashOperationNotesCommandHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<SetCashOperationNotesCommand, Result<CashOperationDto>>
{
    public async Task<Result<CashOperationDto>> Handle(SetCashOperationNotesCommand request, CancellationToken ct)
    {
        if (await OperacionesDeCaja.VisibleAsync(db, alcance, request.OperationPublicId, seguir: true, ct) is not { } v)
            return Result.Failure<CashOperationDto>(ErroresDeRecaudo.NoEncontrado("La operación de caja"));
        if (v.Operacion.Status != CashOperationState.Preparing) return Result.Failure<CashOperationDto>(ErroresDeRecaudo.OperacionNoEnPreparacion());
        var notas = request.Notes?.Trim();
        // El validador corre en el pipeline; aquí se vuelve a mirar para quien llame al handler directo (las pruebas, otro comando).
        if (notas is { Length: > SetCashOperationNotesCommand.Largo })
            return Result.Failure<CashOperationDto>(new Error("Validation.Receipts.NotesTooLong",
                $"Las observaciones admiten hasta {SetCashOperationNotesCommand.Largo} caracteres."));
        v.Operacion.Notes = string.IsNullOrEmpty(notas) ? null : notas;
        await db.SaveChangesAsync(ct);
        return Result.Success(await OperacionesDeCaja.DtoAsync(db, v.Operacion, ct));
    }
}
