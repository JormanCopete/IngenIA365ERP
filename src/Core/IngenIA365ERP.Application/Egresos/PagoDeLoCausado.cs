using System.Globalization;
using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Core.PersonBankAccounts;
using IngenIA365ERP.Application.Treasury.Batches;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Orders;
using IngenIA365ERP.Application.Treasury.PaymentFiles;
using IngenIA365ERP.Application.Treasury.Payables;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Receipts.Parameters;
using IngenIA365ERP.Domain.Treasury.Lotes;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Egresos;

// Feature 034 (2026-12-04, pedido del dueño): «pagar lo causado» en una sola ventana. El egreso directo causa y paga; esto paga lo que YA está causado —una cuenta
// por pagar contable o la factura de un proveedor— sin recorrer el flujo entero (programar, armar lote, enviar a aprobar, aprobar, marcar enviado). La revisión
// previa dice todo lo que falta sin grabar nada; el registro corre los mismos comandos de siempre en UNA transacción. Con «ya pagado» (PSE, débito o el portal,
// cuando la plata ya salió) la orden no pide cuenta destino registrada y el lote queda enviado: sólo falta adjuntar la constancia y confirmar el pago, en la
// misma pantalla (el soporte cuelga del lote, que tiene que existir antes de subirlo).

/// <summary>Cómo se paga lo causado: ya pagado (PSE, débito o portal, la plata ya salió), por el portal, por archivo del banco o con cheque. (nuevo)</summary>
public enum PayAccruedMode
{
    AlreadyPaid = 1,
    BankPortal = 2,
    File = 3,
    Check = 4,
}

/// <summary>
/// Una cuenta por pagar que se paga: su origen (<c>AccountingPayable</c> o <c>SupplierInvoice</c>), el documento cruce y el valor; la de un proveedor ya es una
/// orden y se paga entera (<c>PaymentOrderPublicId</c>). (nuevo)
/// </summary>
public sealed record LineaDeLoCausadoInput(string Source, string Document, Guid? PaymentOrderPublicId, decimal Amount);

/// <summary>Lo que se digita al pagar lo causado. Los nombres del portal sólo se piden por el portal; con «ya pagado», si faltan, se anota a quien registra. (nuevo)</summary>
public sealed record PagoDeLoCausadoInput(
    Guid BeneficiaryPersonPublicId,
    DateOnly Date,
    string? Concept,
    Guid BankAccountPublicId,
    PayAccruedMode Mode,
    IReadOnlyList<LineaDeLoCausadoInput> Items,
    string? UploadedAtBankBy = null,
    string? AuthorizedAtBankBy = null);

/// <summary>La revisión previa: el total, la cuenta destino (si aplica), qué pasará y los problemas. (nuevo)</summary>
public sealed record RevisionDePagoDeLoCausadoDto(
    decimal Total,
    string? Destination,
    bool WillApprove,
    bool WillSend,
    IReadOnlyList<string> Steps,
    IReadOnlyList<ProblemaDelEgresoDto> Problems)
{
    public bool CanRegister => Problems.All(p => !p.Blocking);
}

/// <summary>Una orden del pago: la que se creó (o la del proveedor que ya existía), su documento y su valor. (nuevo)</summary>
public sealed record OrdenDelPagoDeLoCausadoDto(Guid PublicId, string Number, string Document, decimal Amount);

/// <summary>
/// Lo que quedó: las órdenes, el lote y su etapa, qué sigue y, si no llegó hasta el envío, por qué. <c>AwaitsProof</c>: el lote quedó enviado y sólo falta
/// adjuntar la constancia y confirmar el pago. (nuevo)
/// </summary>
public sealed record PagoDeLoCausadoDto(
    IReadOnlyList<OrdenDelPagoDeLoCausadoDto> Orders,
    Guid BatchPublicId,
    string BatchNumber,
    PaymentBatchState BatchStatus,
    string Stage,
    string NextStep,
    string? Pending,
    bool AwaitsProof);

/// <summary>Lo que la pantalla necesita para empezar: «una persona hace todo» y los permisos que faltan (los obligatorios y los de terminar de una vez). (nuevo)</summary>
public sealed record ConfiguracionDePagoDeLoCausadoDto(bool OnePersonDoesAll, IReadOnlyList<string> MissingPermissions, IReadOnlyList<string> MissingToFinish);

/// <summary>Lo común de pagar lo causado: permisos, la revisión y el reparto de cada modo en forma de orden y de lote. (nuevo)</summary>
public sealed class ReglasDelPagoDeLoCausado(
    IApplicationDbContext db,
    ParametrosDeTesoreria parametros,
    ICurrentUserPermissions permisos,
    ICuentasBancariasDePersona cuentasDePersona,
    IAlcanceDeTesoreria alcance,
    ISender sender,
    IDateTimeService reloj)
{
    public const string PermisoRegistrarResultados = "Treasury.Results.Register";
    public const int MaximoDeLineas = 50;

    /// <summary>Sin éstos no se registra nada.</summary>
    public static readonly IReadOnlyList<(string Codigo, string Para)> Obligatorios =
    [
        (ReglasDelEgresoDirecto.PermisoPagar, "pagar cuentas por pagar"), (ReglasDelEgresoDirecto.PermisoPrepararLotes, "preparar lotes de pago"),
    ];

    /// <summary>Sin éstos se registra, pero el pago queda a mitad (por aprobar, por enviar o por confirmar) y lo termina otra persona.</summary>
    public static readonly IReadOnlyList<(string Codigo, string Para)> ParaTerminar =
    [
        (ReglasDelEgresoDirecto.PermisoAprobarLotes, "aprobar lotes de pago"), (ReglasDelEgresoDirecto.PermisoMarcarEnviado, "marcar lotes enviados"),
        (PermisoRegistrarResultados, "confirmar pagos"),
    ];

    private static readonly CultureInfo Es = FormatoDelProducto.Cultura;

    public async Task<IReadOnlySet<string>> PermisosAsync(CancellationToken ct) =>
        permisos.EsMaestroGlobal
            ? new HashSet<string>(Obligatorios.Concat(ParaTerminar).Select(o => o.Codigo).Append(ReglasDelEgresoDirecto.PermisoResolverDestino))
            : new HashSet<string>(await permisos.ListAsync(ct), StringComparer.Ordinal);

    /// <summary>La forma de la orden de cada modo.</summary>
    public static PaymentForm FormaDeOrden(PayAccruedMode modo) => modo switch
    {
        PayAccruedMode.AlreadyPaid => PaymentForm.AlreadyPaid,
        PayAccruedMode.Check => PaymentForm.Check,
        _ => PaymentForm.Transfer,
    };

    /// <summary>La forma del lote de cada modo: lo ya pagado va por el portal, que es el lote que se marca enviado sin archivo.</summary>
    public static PaymentBatchForm FormaDeLote(PayAccruedMode modo) => modo switch
    {
        PayAccruedMode.File => PaymentBatchForm.File,
        PayAccruedMode.Check => PaymentBatchForm.Checks,
        _ => PaymentBatchForm.BankPortal,
    };

    /// <summary>
    /// Una orden de proveedor que ya existe y no cabe como está: se pasa a la forma del modo (cheque o ya pagado) si le falta la cuenta destino; si ya la
    /// tiene, cabe por el portal o el archivo tal cual.
    /// </summary>
    public static bool HayQueCambiarLaForma(PaymentForm formaActual, PaymentOrderState estado, PayAccruedMode modo) =>
        modo is PayAccruedMode.Check or PayAccruedMode.AlreadyPaid && formaActual != FormaDeOrden(modo) && estado != PaymentOrderState.Ready;

    public static decimal Total(PagoDeLoCausadoInput p) => p.Items.Sum(i => i.Amount);

    /// <summary>El concepto escrito o, si no hay, «Pago de» y los documentos.</summary>
    public static string Concepto(PagoDeLoCausadoInput p)
    {
        if (!string.IsNullOrWhiteSpace(p.Concept)) return p.Concept.Trim();
        var texto = $"Pago de {string.Join(", ", p.Items.Select(i => i.Document.Trim()))}";
        return texto.Length <= 120 ? texto : texto[..117] + "...";
    }

    /// <summary>La revisión previa, sin grabar: permisos, beneficiario, cada cuenta por pagar contra lo pendiente, la cuenta de origen y lo que pide el modo.</summary>
    public async Task<RevisionDePagoDeLoCausadoDto> RevisarAsync(PagoDeLoCausadoInput p, CancellationToken ct)
    {
        var problemas = new List<ProblemaDelEgresoDto>();
        var hoy = reloj.HoyLocal;
        var mios = await PermisosAsync(ct);
        foreach (var (codigo, para) in Obligatorios.Where(o => !mios.Contains(o.Codigo)))
            problemas.Add(new("permissions", null, "Treasury.PayAccrued.PermissionMissing", $"Le falta el permiso de {para} ({codigo})."));
        if (p.Date > hoy) problemas.Add(new("date", null, "Treasury.PayAccrued.FutureDate", $"La fecha no puede ser posterior a hoy ({hoy:dd/MM/yyyy})."));
        if (!string.IsNullOrWhiteSpace(p.Concept) && p.Concept.Trim().Length > 120)
            problemas.Add(new("concept", null, "Treasury.PayAccrued.ConceptTooLong", "El concepto admite hasta 120 caracteres."));

        var persona = await db.People.AsNoTracking().Where(x => x.PublicId == p.BeneficiaryPersonPublicId).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (persona is null) problemas.Add(new("beneficiary", null, "Treasury.PayAccrued.BeneficiaryRequired", "Elija el beneficiario."));

        // Cada línea contra lo que de verdad está pendiente del beneficiario (la misma consulta de Cuentas por pagar).
        if (p.Items.Count == 0) problemas.Add(new("items", null, "Treasury.PayAccrued.ItemRequired", "Marque al menos una cuenta por pagar."));
        if (p.Items.Count > MaximoDeLineas) problemas.Add(new("items", null, "Treasury.PayAccrued.TooManyItems", $"Hasta {MaximoDeLineas} cuentas por pagar por pago."));
        var hayContables = false;
        if (persona is not null && p.Items.Count > 0)
        {
            var lista = await sender.Send(new ListPayablesQuery(p.BeneficiaryPersonPublicId), ct);
            var pendientes = lista.IsSuccess ? lista.Value : [];
            var ordenesIds = p.Items.Where(i => i.PaymentOrderPublicId is not null).Select(i => i.PaymentOrderPublicId!.Value).ToList();
            var ordenes = await db.PaymentOrders.AsNoTracking().Where(o => ordenesIds.Contains(o.PublicId))
                .Select(o => new { o.PublicId, o.Form, o.Status, o.NetAmount, o.BeneficiaryPersonId }).ToListAsync(ct);
            var vistas = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < p.Items.Count; i++)
            {
                var item = p.Items[i];
                var linea = i + 1;
                var documento = (item.Document ?? string.Empty).Trim();
                if (!vistas.Add($"{item.Source}#{documento}#{item.PaymentOrderPublicId}"))
                {
                    problemas.Add(new("items", linea, "Treasury.PayAccrued.Duplicated", $"«{documento}» está dos veces."));
                    continue;
                }
                if (item.Amount <= 0m) problemas.Add(new("items", linea, "Treasury.PayAccrued.AmountRequired", "El valor debe ser mayor que cero."));
                if (item.Source == CuentasPorPagarDeTesoreria.ClaseContable)
                {
                    hayContables = true;
                    var cuenta = pendientes.FirstOrDefault(x => x.Source == CuentasPorPagarDeTesoreria.ClaseContable && x.Document == documento);
                    if (cuenta is null)
                        problemas.Add(new("items", linea, "Treasury.Payable.NotFound",
                            $"«{documento}» no es una cuenta por pagar pendiente de este beneficiario (o ya se pagó)."));
                    else if (item.Amount > cuenta.Pending - cuenta.InOrders)
                        problemas.Add(new("items", linea, "Treasury.Payable.OverPending",
                            $"«{documento}»: se pueden pagar hasta {Pesos(Math.Max(0m, cuenta.Pending - cuenta.InOrders))} (pendiente {Pesos(cuenta.Pending)}, ya en órdenes {Pesos(cuenta.InOrders)})."));
                }
                else if (item.Source == CuentasPorPagarDeTesoreria.ClaseProveedor && item.PaymentOrderPublicId is { } id)
                {
                    var orden = ordenes.FirstOrDefault(o => o.PublicId == id);
                    if (orden is null || orden.BeneficiaryPersonId != persona || orden.Status is not (PaymentOrderState.Received or PaymentOrderState.Pending or PaymentOrderState.Ready))
                        problemas.Add(new("items", linea, "Treasury.PayAccrued.OrderNotPayable",
                            $"La factura «{documento}» ya no se puede pagar aquí: está en un lote o ya se pagó. Revísela en la bandeja."));
                    else if (item.Amount != orden.NetAmount)
                        problemas.Add(new("items", linea, "Treasury.PayAccrued.SupplierPartial",
                            $"La factura «{documento}» se paga entera ({Pesos(orden.NetAmount)}); para pagar una parte, hágalo desde la bandeja."));
                    else if (!ArmadoDeLote.FormaCabe(orden.Form, FormaDeLote(p.Mode)) && !HayQueCambiarLaForma(orden.Form, orden.Status, p.Mode))
                        problemas.Add(new("items", linea, "Treasury.PayAccrued.FormDoesNotFit",
                            $"La factura «{documento}» se paga por {NombresDeTesoreria.Forma(orden.Form).ToLowerInvariant()}: elija una forma de pago que la admita."));
                    else if (HayQueCambiarLaForma(orden.Form, orden.Status, p.Mode) && !mios.Contains(ReglasDelEgresoDirecto.PermisoResolverDestino))
                        problemas.Add(new("items", linea, "Treasury.PayAccrued.PermissionMissing",
                            $"La factura «{documento}» no tiene cuenta destino; para pagarla así le falta el permiso de resolver el destino ({ReglasDelEgresoDirecto.PermisoResolverDestino})."));
                    else if (p.Mode is PayAccruedMode.BankPortal or PayAccruedMode.File && orden.Status != PaymentOrderState.Ready)
                        problemas.Add(new("items", linea, ErroresDeTesoreria.CodigoSinCuentaDestino,
                            $"La factura «{documento}» no tiene una cuenta destino lista. Si ya la pagó por PSE o débito, elija «Ya pagado»; si no, complete la cuenta en la bandeja."));
                }
                else
                    problemas.Add(new("items", linea, "Treasury.PayAccrued.SourceUnknown", $"«{documento}» no es una cuenta por pagar que Tesorería pague aquí."));
            }
        }

        // La cuenta destino del beneficiario, sólo si el pago va a una cuenta suya (portal o archivo) y hay cuentas contables que crearán órdenes nuevas.
        string? destino = null;
        if (persona is not null && hayContables && p.Mode is PayAccruedMode.BankPortal or PayAccruedMode.File)
        {
            var (banco, numero, _, _) = await CuentasPorPagarDeTesoreria.CuentaDestinoAsync(db, persona.Value, ct);
            var sugerencia = " Si el pago ya se hizo por PSE o débito, elija «Ya pagado»: no pide la cuenta.";
            if (string.IsNullOrWhiteSpace(numero))
                problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoSinCuentaDestino, NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoSinCuentaDestino) + sugerencia));
            else if (string.IsNullOrWhiteSpace(banco))
                problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoBancoSinCodigo, NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoBancoSinCodigo)));
            else
            {
                var v = await cuentasDePersona.VerificarAsync(p.BeneficiaryPersonPublicId, banco, numero, ct);
                var nombreDelBanco = await db.Banks.AsNoTracking().Where(b => b.TransferCode == banco).Select(b => b.Name).FirstOrDefaultAsync(ct);
                destino = $"{nombreDelBanco ?? banco} · {Treasury.BankAccounts.CuentasBancariasPropias.Enmascarar(numero)}";
                if (!v.Registered)
                    problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoDestinoNoRegistrado,
                        NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoDestinoNoRegistrado) + sugerencia));
                else if (v.Waiting || (v.PayableFrom is { } desde && desde > p.Date))
                    problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoDestinoEnEspera,
                        v.PayableFrom is { } d2 ? $"La cuenta destino se puede pagar desde el {d2:dd/MM/yyyy} (días de espera de Cuentas destino)."
                            : NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoDestinoEnEspera)));
            }
        }

        // Cuenta de origen: propia, activa y al alcance de la persona.
        var cuentaPropia = await db.OwnBankAccounts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == p.BankAccountPublicId, ct);
        var mio = await alcance.ObtenerAsync(ct);
        if (cuentaPropia is null || !cuentaPropia.Activa(p.Date) || !mio.IncluyeCuenta(cuentaPropia.Id))
            problemas.Add(new("bankAccount", null, "Treasury.PayAccrued.BankAccountInvalid",
                p.Mode == PayAccruedMode.AlreadyPaid ? "Elija la cuenta del banco de la que salió el pago (activa y a su cargo)." : "Elija una cuenta del banco de origen activa y a su cargo."));
        if (p.Mode == PayAccruedMode.BankPortal && (string.IsNullOrWhiteSpace(p.UploadedAtBankBy) || string.IsNullOrWhiteSpace(p.AuthorizedAtBankBy)))
            problemas.Add(new("portal", null, "Treasury.PayAccrued.PortalNamesRequired", "Indique quién digita y quién autoriza el pago en el portal del banco."));

        var unaPersona = await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, p.Date, ct);
        var aprueba = unaPersona && mios.Contains(ReglasDelEgresoDirecto.PermisoAprobarLotes);
        var envia = aprueba && p.Mode is PayAccruedMode.AlreadyPaid or PayAccruedMode.BankPortal && mios.Contains(ReglasDelEgresoDirecto.PermisoMarcarEnviado);
        if (p.Mode == PayAccruedMode.AlreadyPaid && !envia)
            problemas.Add(new("permissions", null, "Treasury.PayAccrued.WillNotFinish",
                unaPersona
                    ? "Se registra, pero el lote queda por aprobar o por marcar enviado: le falta el permiso de aprobar lotes o de marcarlos enviados."
                    : "Se registra, pero el lote queda por aprobar: esta empresa no tiene «una persona hace todo» y lo aprueba otra persona.", Blocking: false));

        var pasos = new List<string>
        {
            p.Items.Count == 1 ? "Crear la orden de pago de la cuenta por pagar." : $"Crear las órdenes de pago de las {p.Items.Count} cuentas por pagar.",
            $"Armar un lote ({NombresDeTesoreria.FormaDeLote(FormaDeLote(p.Mode)).ToLowerInvariant()}) y enviarlo a aprobación.",
            aprueba ? "Aprobar el lote (una persona hace todo)." : "El lote queda por aprobar: lo aprueba quien tiene ese permiso.",
        };
        if (envia) pasos.Add(p.Mode == PayAccruedMode.AlreadyPaid ? "Dejar el lote enviado (el pago ya se hizo)." : "Marcar el pago como hecho en el portal del banco.");
        pasos.Add(p.Mode switch
        {
            PayAccruedMode.AlreadyPaid => "Enseguida, en esta misma pantalla: adjuntar la constancia (el PDF del PSE o del banco) y confirmar el pago.",
            PayAccruedMode.BankPortal => "Después: confirmar el pago con su constancia, aquí mismo o en Resultados del giro.",
            PayAccruedMode.File => "Después: generar el archivo, cargarlo en el banco y marcarlo enviado.",
            _ => "Después: emitir el cheque y entregarlo.",
        });
        return new RevisionDePagoDeLoCausadoDto(Total(p), destino, aprueba, envia, pasos, problemas);
    }

    public static string Pesos(decimal valor) => valor.ToString("N2", Es);
}

/// <summary><c>GET /api/treasury/pay-accrued/setup</c>: lo que la pantalla necesita para empezar. (nuevo)</summary>
public sealed record GetPayAccruedSetupQuery : IRequest<Result<ConfiguracionDePagoDeLoCausadoDto>>;

public sealed class GetPayAccruedSetupQueryHandler(ReglasDelPagoDeLoCausado reglas, ParametrosDeTesoreria parametros, IDateTimeService reloj)
    : IRequestHandler<GetPayAccruedSetupQuery, Result<ConfiguracionDePagoDeLoCausadoDto>>
{
    public async Task<Result<ConfiguracionDePagoDeLoCausadoDto>> Handle(GetPayAccruedSetupQuery request, CancellationToken ct)
    {
        var mios = await reglas.PermisosAsync(ct);
        return Result.Success(new ConfiguracionDePagoDeLoCausadoDto(
            await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, reloj.HoyLocal, ct),
            ReglasDelPagoDeLoCausado.Obligatorios.Where(o => !mios.Contains(o.Codigo)).Select(o => $"{o.Para} ({o.Codigo})").ToList(),
            ReglasDelPagoDeLoCausado.ParaTerminar.Where(o => !mios.Contains(o.Codigo)).Select(o => $"{o.Para} ({o.Codigo})").ToList()));
    }
}

/// <summary><c>POST /api/treasury/pay-accrued/review</c>: la revisión previa, sin grabar nada. (nuevo)</summary>
public sealed record ReviewPayAccruedQuery(PagoDeLoCausadoInput Pago) : IRequest<Result<RevisionDePagoDeLoCausadoDto>>;

public sealed class ReviewPayAccruedQueryHandler(ReglasDelPagoDeLoCausado reglas) : IRequestHandler<ReviewPayAccruedQuery, Result<RevisionDePagoDeLoCausadoDto>>
{
    public async Task<Result<RevisionDePagoDeLoCausadoDto>> Handle(ReviewPayAccruedQuery request, CancellationToken ct) =>
        Result.Success(await reglas.RevisarAsync(request.Pago, ct));
}

/// <summary>
/// <c>POST /api/treasury/pay-accrued</c> (con <c>Idempotency-Key</c>): paga lo causado de una vez. Primero la revisión; con un problema que bloquea responde
/// <c>Treasury.PayAccrued.Invalid</c> con <c>data.problems</c> y no graba nada. Después, en una transacción: la orden de cada cuenta por pagar contable (con la
/// forma del modo), la factura del proveedor pasada a la forma del modo si le falta la cuenta, el lote y su envío a aprobación; si la persona puede, lo aprueba
/// y —ya pagado o por el portal— lo deja enviado. Cualquier rechazo de los pasos obligatorios revierte todo. (nuevo)
/// </summary>
public sealed record RegisterPayAccruedCommand(PagoDeLoCausadoInput Pago) : IRequest<Result<PagoDeLoCausadoDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterPayAccruedCommandValidator : AbstractValidator<RegisterPayAccruedCommand>
{
    public RegisterPayAccruedCommandValidator()
    {
        RuleFor(x => x.Pago).NotNull();
        RuleFor(x => x.Pago.Items).Must(l => l is not null && l.Count <= ReglasDelPagoDeLoCausado.MaximoDeLineas)
            .WithMessage($"Hasta {ReglasDelPagoDeLoCausado.MaximoDeLineas} cuentas por pagar por pago.").When(x => x.Pago is not null);
        RuleFor(x => x.Pago.Mode).IsInEnum().When(x => x.Pago is not null);
        RuleFor(x => x.Pago.UploadedAtBankBy).MaximumLength(120).When(x => x.Pago is not null);
        RuleFor(x => x.Pago.AuthorizedAtBankBy).MaximumLength(120).When(x => x.Pago is not null);
    }
}

public sealed class RegisterPayAccruedCommandHandler(
    IApplicationDbContext db,
    ReglasDelPagoDeLoCausado reglas,
    ISender sender,
    ICerrojoDeTesoreria cerrojo,
    IActorActual actorActual) : IRequestHandler<RegisterPayAccruedCommand, Result<PagoDeLoCausadoDto>>
{
    public const string CodigoInvalido = "Treasury.PayAccrued.Invalid";
    public const string CodigoOrdenNoLista = "Treasury.PayAccrued.OrderNotReady";

    public async Task<Result<PagoDeLoCausadoDto>> Handle(RegisterPayAccruedCommand request, CancellationToken ct)
    {
        var p = request.Pago;
        var revision = await reglas.RevisarAsync(p, ct);
        if (!revision.CanRegister)
        {
            var bloqueantes = revision.Problems.Where(x => x.Blocking).ToList();
            return Fallo(new ErrorConDatos(CodigoInvalido,
                bloqueantes.Count == 1 ? bloqueantes[0].Message : $"No se registró nada: hay {bloqueantes.Count} cosas por corregir.", new { problems = bloqueantes }));
        }
        var actor = await actorActual.ObtenerAsync(ct);

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var concepto = ReglasDelPagoDeLoCausado.Concepto(p);
            var formaDeOrden = ReglasDelPagoDeLoCausado.FormaDeOrden(p.Mode);
            var formaDeLote = ReglasDelPagoDeLoCausado.FormaDeLote(p.Mode);

            // 0. Los cerrojos de lo que ya existe, en su orden y antes de numerar nada (como el egreso directo): setup, la cuenta de origen (exclusiva, porque
            //    marcar enviado la pide así) y las órdenes de proveedor que ya existen. Lo que se crea aquí se anota como propio.
            await cerrojo.TomarSetupAsync(ct: ct);
            var cuentaId = await db.OwnBankAccounts.AsNoTracking().Where(c => c.PublicId == p.BankAccountPublicId).Select(c => c.Id).SingleAsync(ct);
            await cerrojo.BloquearAsync(NivelDeTesoreria.CuentaDeOrigen, [cuentaId], exclusivo: true, ct);
            var existentes = p.Items.Where(i => i.PaymentOrderPublicId is not null).Select(i => i.PaymentOrderPublicId!.Value).ToList();
            if (existentes.Count > 0)
            {
                var ids = await db.PaymentOrders.AsNoTracking().Where(o => existentes.Contains(o.PublicId)).Select(o => (long)o.Id).ToListAsync(ct);
                await cerrojo.BloquearAsync(NivelDeTesoreria.Ordenes, ids.Order().ToList(), ct: ct);
            }

            // 1. Las órdenes.
            var ordenes = new List<OrdenDelPagoDeLoCausadoDto>(p.Items.Count);
            foreach (var item in p.Items)
            {
                Guid ordenId;
                string numero;
                if (item.PaymentOrderPublicId is { } existente)
                {
                    var actual = await db.PaymentOrders.AsNoTracking().Where(o => o.PublicId == existente).Select(o => new { o.Form, o.Status, o.Number }).SingleAsync(ct);
                    if (ReglasDelPagoDeLoCausado.HayQueCambiarLaForma(actual.Form, actual.Status, p.Mode))
                    {
                        var cambio = await sender.Send(new PayPaymentOrderByCheckCommand(existente,
                            p.Mode == PayAccruedMode.AlreadyPaid ? "Pagar lo causado: el pago ya se hizo por PSE o débito" : "Pagar lo causado: pagada con cheque", formaDeOrden)
                            { OperationKey = Guid.NewGuid() }, ct);
                        if (cambio.IsFailure) return Fallo(cambio.Error);
                    }
                    ordenId = existente;
                    numero = actual.Number;
                }
                else
                {
                    var creada = await sender.Send(new ConvertAccountingPayableCommand(p.BeneficiaryPersonPublicId, item.Document.Trim(), item.Amount, p.Date, concepto, formaDeOrden)
                        { OperationKey = Guid.NewGuid() }, ct);
                    if (creada.IsFailure) return Fallo(creada.Error);
                    ordenId = creada.Value.PaymentOrderPublicId!.Value;
                    numero = creada.Value.OrderNumber!;
                    var interna = await db.PaymentOrders.AsNoTracking().Where(o => o.PublicId == ordenId).Select(o => o.Id).SingleAsync(ct);
                    cerrojo.AnotarFilasPropias(NivelDeTesoreria.Ordenes, [interna]);
                }

                var vista = await sender.Send(new GetPaymentOrderQuery(ordenId), ct);
                if (vista.IsSuccess && vista.Value.Status != PaymentOrderState.Ready)
                    vista = await sender.Send(new RevalidatePaymentOrderCommand(ordenId) { OperationKey = Guid.NewGuid() }, ct);
                if (vista.IsFailure) return Fallo(vista.Error);
                if (vista.Value.Status != PaymentOrderState.Ready)
                    return Fallo(new ErrorConDatos(CodigoOrdenNoLista,
                        $"No se registró nada: la orden de «{item.Document.Trim()}» no quedaría lista para pagar. {string.Join(" ", vista.Value.PendingReasons.Select(NombresDeTesoreria.Motivo))}",
                        new { reasons = vista.Value.PendingReasons, document = item.Document }));
                ordenes.Add(new OrdenDelPagoDeLoCausadoDto(ordenId, numero, item.Document.Trim(), item.Amount));
            }

            // 2. El lote, enviado a aprobación.
            var lote = await sender.Send(new CreatePaymentBatchCommand(p.BankAccountPublicId, formaDeLote, p.Date, ordenes.Select(o => o.PublicId).ToList(),
                Note: $"Pagar lo causado: {concepto}") { OperationKey = Guid.NewGuid() }, ct);
            if (lote.IsFailure) return Fallo(lote.Error);
            var estado = lote.Value;
            var loteInterno = await db.PaymentBatches.AsNoTracking().Where(b => b.PublicId == estado.PublicId).Select(b => b.Id).SingleAsync(ct);
            cerrojo.AnotarFilasPropias(NivelDeTesoreria.Lote, [loteInterno]);
            if (estado.Status == PaymentBatchState.Draft)
            {
                var enviado = await sender.Send(new SubmitPaymentBatchCommand(estado.PublicId) { OperationKey = Guid.NewGuid() }, ct);
                if (enviado.IsFailure) return Fallo(enviado.Error);
                estado = enviado.Value;
            }

            // 3. Aprobar y dejar enviado, si la persona puede; si no, queda a mitad y lo dice (no es un error).
            string? pendiente = null;
            if (revision.WillApprove && estado.Status == PaymentBatchState.PendingApproval)
            {
                var (aprobado, motivo) = await IntentarAsync(() => sender.Send(new ApprovePaymentBatchCommand(estado.PublicId) { OperationKey = Guid.NewGuid() }, ct), ct);
                if (aprobado is not null) estado = aprobado;
                pendiente = motivo;
            }
            else if (estado.Status == PaymentBatchState.PendingApproval)
                pendiente = "El lote queda por aprobar: lo aprueba otra persona con el permiso de aprobar lotes.";
            if (estado.Status == PaymentBatchState.PendingApproval && pendiente is null)
                pendiente = "Faltan aprobaciones de otro nivel para el lote.";
            if (revision.WillSend && estado.Status == PaymentBatchState.Approved)
            {
                // Con «ya pagado» los nombres del portal son, si no se escribieron, los de quien registra: el pago ya lo hizo esa persona por PSE o débito.
                var digito = string.IsNullOrWhiteSpace(p.UploadedAtBankBy) ? actor.Clave : p.UploadedAtBankBy.Trim();
                var autorizo = string.IsNullOrWhiteSpace(p.AuthorizedAtBankBy) ? actor.Clave : p.AuthorizedAtBankBy.Trim();
                var (enviado, motivo) = await IntentarAsync(() => sender.Send(new MarkPaymentBatchSentByPortalCommand(estado.PublicId, digito, autorizo)
                    { OperationKey = Guid.NewGuid() }, ct), ct);
                if (enviado is not null) estado = enviado;
                pendiente ??= motivo;
            }

            return Result.Success(new PagoDeLoCausadoDto(ordenes, estado.PublicId, estado.Number, estado.Status, NombresDeTesoreria.EtapaDeLote(estado.Status),
                QueSigue(estado, p.Mode), pendiente, estado.Status == PaymentBatchState.Sent && p.Mode is PayAccruedMode.AlreadyPaid or PayAccruedMode.BankPortal));
        }, ct);
    }

    /// <summary>Un paso opcional (aprobar o marcar enviado) en un punto de guardado: si lo rechaza, se revierte sólo ese paso y el motivo se devuelve.</summary>
    private async Task<(PaymentBatchDto? Lote, string? Motivo)> IntentarAsync(Func<Task<Result<PaymentBatchDto>>> paso, CancellationToken ct)
    {
        var guardado = await TransaccionExplicita.PuntoDeGuardadoAsync(db, ct);
        var r = await paso();
        if (r.IsSuccess) return (r.Value, null);
        await TransaccionExplicita.VolverAAsync(db, guardado, ct);
        return (null, r.Error.Message);
    }

    private static string QueSigue(PaymentBatchDto lote, PayAccruedMode modo) => (lote.Status, modo) switch
    {
        (PaymentBatchState.PendingApproval, _) => $"Aprobar el lote {lote.Number} en Lotes de pago.",
        (PaymentBatchState.Approved, PayAccruedMode.File) => $"Generar el archivo del lote {lote.Number}, cargarlo en el banco y marcarlo enviado.",
        (PaymentBatchState.Approved, PayAccruedMode.Check) => "Emitir el cheque y entregarlo.",
        (PaymentBatchState.Approved, _) => $"Marcar el lote {lote.Number} enviado en Lotes de pago.",
        (PaymentBatchState.Sent, PayAccruedMode.AlreadyPaid) => "Adjunte la constancia del pago y confírmelo aquí mismo.",
        (PaymentBatchState.Sent, _) => "Cuando el banco confirme, registre el pago con su constancia.",
        _ => "Siga el pago en la bandeja.",
    };

    private static Result<PagoDeLoCausadoDto> Fallo(Error error) => Result.Failure<PagoDeLoCausadoDto>(error);
}
