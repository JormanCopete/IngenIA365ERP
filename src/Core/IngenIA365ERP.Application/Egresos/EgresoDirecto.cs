using System.Globalization;
using FluentValidation;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.Treasury;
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
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Treasury;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Egresos;

// Feature 034 (2026-12-03, decisión D-03 del dueño): el egreso directo como UNA operación del servidor. Hasta la 034 la pantalla encadenaba siete llamadas
// (borrador, contabilizar, orden, lote, enviar a aprobar, aprobar, enviar) y un fallo a mitad dejaba la causación contabilizada sin orden o la orden sin lote.
// Ahora: (1) la revisión previa dice TODO lo que falta antes de grabar nada; (2) el registro corre los mismos comandos de siempre —con sus validaciones, su
// segregación y su auditoría— dentro de UNA transacción: o queda todo o no queda nada. La aprobación y el envío por el portal son la única excepción: si la
// persona no puede aprobar (otra persona aprueba, faltan niveles), el egreso queda «por aprobar» y lo dice; eso no es un error.
//
// Vive fuera de Treasury a propósito: arma la causación con cuentas contables y Tesorería no conoce cuentas (TesoreriaNoConoceContabilidad). Aquí sólo se
// orquestan comandos de los dos módulos por ISender.

/// <summary>Una línea de gasto o costo del egreso. (nuevo)</summary>
public sealed record LineaDeGastoDelEgreso(string AccountCode, Guid? CostCenterPublicId, decimal Amount, string? Detail = null);

/// <summary>Una retención del egreso: su cuenta, la base y el valor retenido. (nuevo)</summary>
public sealed record LineaDeRetencionDelEgreso(string AccountCode, decimal Base, decimal Amount);

/// <summary>Lo que se digita en el egreso directo. <c>Form</c> es la forma del lote: archivo plano, portal del banco o cheque. (nuevo)</summary>
public sealed record EgresoDirectoInput(
    Guid BeneficiaryPersonPublicId,
    DateOnly Date,
    string Concept,
    Guid BankAccountPublicId,
    PaymentBatchForm Form,
    string VoucherTypeCode,
    string PayableAccountCode,
    IReadOnlyList<LineaDeGastoDelEgreso> Expenses,
    IReadOnlyList<LineaDeRetencionDelEgreso>? Withholdings = null,
    string? UploadedAtBankBy = null,
    string? AuthorizedAtBankBy = null);

/// <summary>Un problema de la revisión: el campo (y la línea, desde 1, si es de una línea), el código y el mensaje; <c>Blocking</c> impide registrar. (nuevo)</summary>
public sealed record ProblemaDelEgresoDto(string Field, int? Line, string Code, string Message, bool Blocking = true);

/// <summary>El resultado de la revisión previa: los totales, la cuenta destino que se usará, qué pasará y los problemas. (nuevo)</summary>
public sealed record RevisionDelEgresoDto(
    decimal Gross,
    decimal Withheld,
    decimal Net,
    string? Destination,
    bool WillApprove,
    bool WillSend,
    IReadOnlyList<string> Steps,
    IReadOnlyList<ProblemaDelEgresoDto> Problems)
{
    public bool CanRegister => Problems.All(p => !p.Blocking);
}

/// <summary>
/// Lo que quedó del egreso: la causación, la orden y el lote, la etapa en palabras y qué sigue. <c>Pending</c> explica por qué no llegó hasta el envío
/// (otra persona aprueba, faltan niveles). (nuevo)
/// </summary>
public sealed record EgresoDirectoDto(
    string Voucher,
    Guid OrderPublicId,
    string OrderNumber,
    Guid BatchPublicId,
    string BatchNumber,
    PaymentBatchState BatchStatus,
    string Stage,
    string NextStep,
    string? Pending);

/// <summary>Un tipo de comprobante permitido para causar el egreso. (nuevo)</summary>
public sealed record TipoDeComprobanteDelEgresoDto(string Code, string Name);

/// <summary>Una cuenta contable sugerida en el egreso: cuentas por pagar o de retención (con su tarifa vigente, si tiene). (nuevo)</summary>
public sealed record CuentaSugeridaDelEgresoDto(string Code, string Name, decimal? Rate = null, string? Kind = null);

/// <summary>Lo que la pantalla necesita para empezar: tipos permitidos, cuentas por pagar, retenciones sugeridas y los permisos que faltan. (nuevo)</summary>
public sealed record ConfiguracionDelEgresoDto(
    IReadOnlyList<TipoDeComprobanteDelEgresoDto> VoucherTypes,
    IReadOnlyList<CuentaSugeridaDelEgresoDto> PayableAccounts,
    IReadOnlyList<CuentaSugeridaDelEgresoDto> WithholdingAccounts,
    bool OnePersonDoesAll,
    IReadOnlyList<string> MissingPermissions);

/// <summary>Lo común del egreso directo: los permisos de cada paso, los tipos permitidos y la revisión. (nuevo)</summary>
public sealed class ReglasDelEgresoDirecto(
    IApplicationDbContext db,
    ParametrosDeTesoreria parametros,
    ICurrentUserPermissions permisos,
    ICuentasBancariasDePersona cuentasDePersona,
    IAlcanceDeTesoreria alcance,
    ISender sender,
    IDateTimeService reloj)
{
    public const string PermisoCrear = "Accounting.Vouchers.Create";
    public const string PermisoContabilizar = "Accounting.Vouchers.Post";
    public const string PermisoPagar = "Treasury.Payables.Pay";
    public const string PermisoPrepararLotes = "Treasury.Batches.Prepare";
    public const string PermisoAprobarLotes = "Treasury.Batches.Approve";
    public const string PermisoMarcarEnviado = "Treasury.PaymentFiles.MarkSent";
    public const string PermisoResolverDestino = ResolucionDeDestinoDeOrdenes.Permiso;

    /// <summary>Los permisos sin los cuales el egreso no se registra (la aprobación y el envío son opcionales).</summary>
    public static readonly IReadOnlyList<(string Codigo, string Para)> Obligatorios =
    [
        (PermisoCrear, "digitar comprobantes contables"), (PermisoContabilizar, "contabilizar comprobantes"), (PermisoPagar, "pagar cuentas por pagar"),
        (PermisoPrepararLotes, "preparar lotes de pago"),
    ];

    private static readonly CultureInfo Es = FormatoDelProducto.Cultura;

    public async Task<IReadOnlySet<string>> PermisosAsync(CancellationToken ct) =>
        permisos.EsMaestroGlobal
            ? new HashSet<string>(Obligatorios.Select(o => o.Codigo).Append(PermisoAprobarLotes).Append(PermisoMarcarEnviado).Append(PermisoResolverDestino))
            : new HashSet<string>(await permisos.ListAsync(ct), StringComparer.Ordinal);

    /// <summary>Los códigos de <c>TES/Egreso.TiposDeComprobante</c> a la fecha (por defecto «CG»).</summary>
    public async Task<IReadOnlyList<string>> CodigosPermitidosAsync(DateOnly fecha, CancellationToken ct) =>
        (await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.EgresoTiposDeComprobante, fecha, ct))
        .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(c => c.ToUpperInvariant()).Distinct().ToList();

    /// <summary>Los tipos permitidos que existen, están activos y son de uso manual.</summary>
    public async Task<IReadOnlyList<TipoDeComprobanteDelEgresoDto>> TiposAsync(DateOnly fecha, CancellationToken ct)
    {
        var codigos = await CodigosPermitidosAsync(fecha, ct);
        var tipos = await db.VoucherTypes.AsNoTracking().Where(t => codigos.Contains(t.Code) && t.IsActive && t.Usage == VoucherUsage.Manual)
            .Select(t => new TipoDeComprobanteDelEgresoDto(t.Code, t.Name)).ToListAsync(ct);
        var orden = codigos.ToList();
        return tipos.OrderBy(t => orden.IndexOf(t.Code)).ToList();
    }

    /// <summary>Las cuentas por pagar que Tesorería reconoce (las del rol de la matriz y las de los conceptos varios de Recaudo), de movimiento y activas.</summary>
    public async Task<IReadOnlyList<CuentaSugeridaDelEgresoDto>> CuentasPorPagarAsync(CancellationToken ct)
    {
        var ids = await CuentasPorPagarContables.IdsAsync(db, ct);
        return await db.ChartOfAccounts.AsNoTracking().Where(a => ids.Contains(a.Id) && a.IsMovement && a.IsActive).OrderBy(a => a.Code)
            .Select(a => new CuentaSugeridaDelEgresoDto(a.Code, a.Name, null, null)).ToListAsync(ct);
    }

    /// <summary>Las cuentas de retención (renta, IVA, ICA) de movimiento y activas, con su tarifa vigente si la tienen.</summary>
    public async Task<IReadOnlyList<CuentaSugeridaDelEgresoDto>> RetencionesAsync(DateOnly fecha, CancellationToken ct)
    {
        var clases = new[] { TaxKind.Withholding, TaxKind.VatWithholding, TaxKind.IcaWithholding };
        var cuentas = await db.ChartOfAccounts.AsNoTracking().Where(a => clases.Contains(a.TaxKind) && a.IsMovement && a.IsActive)
            .Select(a => new { a.Code, a.Name, a.TaxKind, Tarifa = a.TaxRates.Where(t => t.ValidFrom <= fecha).OrderByDescending(t => t.ValidFrom).Select(t => (decimal?)t.Rate).FirstOrDefault() })
            .OrderBy(a => a.Code).ToListAsync(ct);
        return cuentas.Select(a => new CuentaSugeridaDelEgresoDto(a.Code, a.Name, a.Tarifa, a.TaxKind switch
        {
            TaxKind.VatWithholding => "ReteIVA",
            TaxKind.IcaWithholding => "ReteICA",
            _ => "ReteFuente",
        })).ToList();
    }

    /// <summary>Las líneas del comprobante de causación: gastos al débito, retenciones y la cuenta por pagar (el neto) al crédito, todas con el beneficiario.</summary>
    public static IReadOnlyList<LineaDeBorradorInput> Lineas(EgresoDirectoInput e)
    {
        var detalle = e.Concept.Trim();
        var neto = Neto(e);
        var lineas = new List<LineaDeBorradorInput>();
        lineas.AddRange(e.Expenses.Select(g => new LineaDeBorradorInput(g.AccountCode.Trim(), null, g.CostCenterPublicId, e.BeneficiaryPersonPublicId, null, null,
            g.Amount, 0m, string.IsNullOrWhiteSpace(g.Detail) ? detalle : g.Detail.Trim(), null)));
        lineas.AddRange((e.Withholdings ?? []).Select(r => new LineaDeBorradorInput(r.AccountCode.Trim(), null, null, e.BeneficiaryPersonPublicId, null, null,
            0m, r.Amount, detalle, r.Base)));
        lineas.Add(new LineaDeBorradorInput(e.PayableAccountCode.Trim(), null, null, e.BeneficiaryPersonPublicId, null, null, 0m, neto, detalle, null));
        return lineas;
    }

    public static decimal Bruto(EgresoDirectoInput e) => e.Expenses.Sum(g => g.Amount);

    public static decimal Retenido(EgresoDirectoInput e) => (e.Withholdings ?? []).Sum(r => r.Amount);

    public static decimal Neto(EgresoDirectoInput e) => Bruto(e) - Retenido(e);

    /// <summary>
    /// La revisión previa, sin grabar: permisos, tipo de comprobante, beneficiario y su cuenta destino, cuenta de origen, forma, la causación con las reglas de
    /// cada cuenta (la misma validación de Contabilidad) y lo que pide el portal.
    /// </summary>
    public async Task<RevisionDelEgresoDto> RevisarAsync(EgresoDirectoInput e, CancellationToken ct)
    {
        var problemas = new List<ProblemaDelEgresoDto>();
        var hoy = reloj.HoyLocal;
        var mios = await PermisosAsync(ct);
        foreach (var (codigo, para) in Obligatorios.Where(o => !mios.Contains(o.Codigo)))
            problemas.Add(new("permissions", null, "Treasury.DirectPayment.PermissionMissing", $"Le falta el permiso de {para} ({codigo})."));
        if (e.Form == PaymentBatchForm.Checks && !mios.Contains(PermisoResolverDestino))
            problemas.Add(new("permissions", null, "Treasury.DirectPayment.PermissionMissing",
                $"Para pagar con cheque le falta el permiso de resolver el destino de las órdenes ({PermisoResolverDestino})."));

        if (string.IsNullOrWhiteSpace(e.Concept)) problemas.Add(new("concept", null, "Treasury.DirectPayment.ConceptRequired", "Escriba el concepto del egreso."));
        if (e.Date > hoy) problemas.Add(new("date", null, "Treasury.DirectPayment.FutureDate", $"La fecha no puede ser posterior a hoy ({hoy:dd/MM/yyyy})."));

        var tipos = await CodigosPermitidosAsync(e.Date, ct);
        var tipo = (e.VoucherTypeCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!tipos.Contains(tipo))
            problemas.Add(new("voucherType", null, "Treasury.DirectPayment.VoucherTypeNotAllowed",
                $"El tipo de comprobante «{tipo}» no está permitido para egresos. Permitidos: {string.Join(", ", tipos)} (parámetro de Tesorería Egreso.TiposDeComprobante)."));

        // Beneficiario y su cuenta destino (para transferencia y portal).
        string? destino = null;
        var persona = await db.People.AsNoTracking().Where(p => p.PublicId == e.BeneficiaryPersonPublicId).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        if (persona is null) problemas.Add(new("beneficiary", null, "Treasury.DirectPayment.BeneficiaryRequired", "Elija el beneficiario."));
        else if (e.Form != PaymentBatchForm.Checks)
        {
            var (banco, numero, _, _) = await CuentasPorPagarDeTesoreria.CuentaDestinoAsync(db, persona.Value, ct);
            if (string.IsNullOrWhiteSpace(numero))
                problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoSinCuentaDestino, NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoSinCuentaDestino)));
            else if (string.IsNullOrWhiteSpace(banco))
                problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoBancoSinCodigo, NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoBancoSinCodigo)));
            else
            {
                var v = await cuentasDePersona.VerificarAsync(e.BeneficiaryPersonPublicId, banco, numero, ct);
                var nombreDelBanco = await db.Banks.AsNoTracking().Where(b => b.TransferCode == banco).Select(b => b.Name).FirstOrDefaultAsync(ct);
                destino = $"{nombreDelBanco ?? banco} · {CuentasBancariasPropiasMascara(numero)}";
                if (!v.Registered)
                    problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoDestinoNoRegistrado, NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoDestinoNoRegistrado)));
                else if (v.Waiting || (v.PayableFrom is { } desde && desde > e.Date))
                    problemas.Add(new("beneficiary", null, ErroresDeTesoreria.CodigoDestinoEnEspera,
                        v.PayableFrom is { } d2 ? $"La cuenta destino se puede pagar desde el {d2:dd/MM/yyyy} (días de espera de Cuentas destino)."
                            : NombresDeTesoreria.Motivo(ErroresDeTesoreria.CodigoDestinoEnEspera)));
            }
        }

        // Cuenta de origen: propia, activa y al alcance de la persona.
        var cuenta = await db.OwnBankAccounts.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == e.BankAccountPublicId, ct);
        var mio = await alcance.ObtenerAsync(ct);
        if (cuenta is null || !cuenta.Activa(e.Date) || !mio.IncluyeCuenta(cuenta.Id))
            problemas.Add(new("bankAccount", null, "Treasury.DirectPayment.BankAccountInvalid", "Elija una cuenta del banco de origen activa y a su cargo."));

        if (e.Form == PaymentBatchForm.BankPortal && (string.IsNullOrWhiteSpace(e.UploadedAtBankBy) || string.IsNullOrWhiteSpace(e.AuthorizedAtBankBy)))
            problemas.Add(new("portal", null, "Treasury.DirectPayment.PortalNamesRequired", "Indique quién digita y quién autoriza el pago en el portal del banco."));

        // Valores.
        if (e.Expenses.Count == 0) problemas.Add(new("expenses", null, "Treasury.DirectPayment.ExpenseRequired", "Agregue al menos una cuenta de gasto o costo."));
        for (var i = 0; i < e.Expenses.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(e.Expenses[i].AccountCode)) problemas.Add(new("expenses", i + 1, "Treasury.DirectPayment.AccountRequired", "Elija la cuenta."));
            if (e.Expenses[i].Amount <= 0m) problemas.Add(new("expenses", i + 1, "Treasury.DirectPayment.AmountRequired", "El valor debe ser mayor que cero."));
        }
        var retenciones = e.Withholdings ?? [];
        for (var i = 0; i < retenciones.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(retenciones[i].AccountCode)) problemas.Add(new("withholdings", i + 1, "Treasury.DirectPayment.AccountRequired", "Elija la cuenta de la retención."));
            if (retenciones[i].Amount <= 0m) problemas.Add(new("withholdings", i + 1, "Treasury.DirectPayment.AmountRequired", "El valor retenido debe ser mayor que cero (o quítela)."));
            if (retenciones[i].Amount > retenciones[i].Base && retenciones[i].Base > 0m)
                problemas.Add(new("withholdings", i + 1, "Treasury.DirectPayment.WithholdingOverBase", "La retención no puede ser mayor que su base."));
        }
        var neto = Neto(e);
        if (e.Expenses.Count > 0 && neto <= 0m) problemas.Add(new("expenses", null, "Treasury.DirectPayment.NetNotPositive", "Lo que se paga (bruto menos retenciones) debe ser mayor que cero."));

        // La cuenta por pagar tiene que ser una que Tesorería reconoce; si no, la causación queda pero no se puede pagar.
        var porPagar = await CuentasPorPagarAsync(ct);
        if (porPagar.All(c => c.Code != (e.PayableAccountCode ?? string.Empty).Trim()))
            problemas.Add(new("payableAccount", null, "Treasury.DirectPayment.PayableAccountInvalid",
                porPagar.Count == 0
                    ? "No hay cuentas por pagar configuradas para Tesorería: en la matriz contable de Tesorería, asigne una cuenta al rol «Cuentas por pagar contables»."
                    : $"La cuenta por pagar debe ser una de las de Tesorería: {string.Join(", ", porPagar.Select(c => c.Code))}."));

        // La causación con las reglas de Contabilidad (tercero, centro de costo, base, período abierto…), sólo si lo demás está completo.
        if (tipos.Contains(tipo) && e.Expenses.Count > 0 && problemas.All(p => p.Field is not ("expenses" or "withholdings" or "payableAccount" or "concept")))
        {
            var validacion = await sender.Send(new ValidateDraftQuery(tipo, e.Date, $"Egreso: {e.Concept.Trim()}", Lineas(e)), ct);
            if (validacion.IsFailure) problemas.Add(new("voucher", null, validacion.Error.Code, validacion.Error.Message));
            else
                foreach (var error in validacion.Value.Errors)
                    problemas.Add(Ubicar(e, error));
        }

        var aprueba = mios.Contains(PermisoAprobarLotes) && await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, e.Date, ct);
        var envia = aprueba && e.Form == PaymentBatchForm.BankPortal && mios.Contains(PermisoMarcarEnviado);
        var pasos = new List<string>
        {
            $"Causar el gasto en Contabilidad con un comprobante {tipo}.",
            e.Form == PaymentBatchForm.Checks ? "Crear la orden de pago, para girar con cheque." : $"Crear la orden de pago a {destino ?? "la cuenta destino del beneficiario"}.",
            $"Armar el lote de pago ({NombresDeTesoreria.FormaDeLote(e.Form).ToLowerInvariant()}) y enviarlo a aprobación.",
            aprueba ? "Aprobar el lote (una persona hace todo)." : "El lote queda por aprobar: lo aprueba quien tiene ese permiso.",
        };
        if (envia) pasos.Add("Marcar el pago como hecho en el portal del banco; después confirme el pago con su constancia.");
        else if (e.Form == PaymentBatchForm.File) pasos.Add("Después: generar el archivo, cargarlo en el banco y marcarlo enviado.");
        else if (e.Form == PaymentBatchForm.Checks) pasos.Add("Después: emitir el cheque y entregarlo.");
        return new RevisionDelEgresoDto(Bruto(e), Retenido(e), neto, destino, aprueba, envia, pasos, problemas);
    }

    /// <summary>Lleva un error de la causación al campo y la línea de la pantalla (las líneas del comprobante son gastos, retenciones y la cuenta por pagar).</summary>
    private static ProblemaDelEgresoDto Ubicar(EgresoDirectoInput e, ErrorDeLineaDto error)
    {
        var bloquea = error.Severity != "Aviso";
        var gastos = e.Expenses.Count;
        var retenciones = (e.Withholdings ?? []).Count;
        if (error.LineNumber >= 1 && error.LineNumber <= gastos)
            return new("expenses", error.LineNumber, error.Code, error.Message, bloquea);
        if (error.LineNumber > gastos && error.LineNumber <= gastos + retenciones)
            return new("withholdings", error.LineNumber - gastos, error.Code, error.Message, bloquea);
        if (error.LineNumber == gastos + retenciones + 1)
            return new("payableAccount", null, error.Code, error.Message, bloquea);
        return new("voucher", null, error.Code, error.Message, bloquea);
    }

    private static string CuentasBancariasPropiasMascara(string numero) => Treasury.BankAccounts.CuentasBancariasPropias.Enmascarar(numero);

    public static string Pesos(decimal valor) => valor.ToString("N2", Es);
}

/// <summary><c>GET /api/treasury/direct-payments/setup</c>: lo que la pantalla del egreso necesita para empezar. (nuevo)</summary>
public sealed record GetDirectPaymentSetupQuery : IRequest<Result<ConfiguracionDelEgresoDto>>;

public sealed class GetDirectPaymentSetupQueryHandler(ReglasDelEgresoDirecto reglas, ParametrosDeTesoreria parametros, IDateTimeService reloj)
    : IRequestHandler<GetDirectPaymentSetupQuery, Result<ConfiguracionDelEgresoDto>>
{
    public async Task<Result<ConfiguracionDelEgresoDto>> Handle(GetDirectPaymentSetupQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var mios = await reglas.PermisosAsync(ct);
        return Result.Success(new ConfiguracionDelEgresoDto(await reglas.TiposAsync(hoy, ct), await reglas.CuentasPorPagarAsync(ct), await reglas.RetencionesAsync(hoy, ct),
            await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, hoy, ct),
            ReglasDelEgresoDirecto.Obligatorios.Where(o => !mios.Contains(o.Codigo)).Select(o => $"{o.Para} ({o.Codigo})").ToList()));
    }
}

/// <summary><c>POST /api/treasury/direct-payments/review</c>: la revisión previa, sin grabar nada. (nuevo)</summary>
public sealed record ReviewDirectPaymentQuery(EgresoDirectoInput Egreso) : IRequest<Result<RevisionDelEgresoDto>>;

public sealed class ReviewDirectPaymentQueryHandler(ReglasDelEgresoDirecto reglas) : IRequestHandler<ReviewDirectPaymentQuery, Result<RevisionDelEgresoDto>>
{
    public async Task<Result<RevisionDelEgresoDto>> Handle(ReviewDirectPaymentQuery request, CancellationToken ct) =>
        Result.Success(await reglas.RevisarAsync(request.Egreso, ct));
}

/// <summary>
/// <c>POST /api/treasury/direct-payments</c> (con <c>Idempotency-Key</c>): registra el egreso de una vez. Primero la revisión; con un problema que bloquea
/// responde <c>Treasury.DirectPayment.Invalid</c> con <c>data.problems</c> y no graba nada. Después corre, en la transacción de la operación: borrador de la
/// causación, contabilizarla, la orden desde la cuenta por pagar recién causada (por cheque si se eligió cheque), el lote y su envío a aprobación; si la
/// persona puede aprobar (<c>TES/UnaPersonaHaceTodo</c> y el permiso), lo aprueba y, por el portal, lo marca enviado. Cualquier rechazo de los pasos
/// obligatorios revierte todo. (nuevo)
/// </summary>
public sealed record RegisterDirectPaymentCommand(EgresoDirectoInput Egreso) : IRequest<Result<EgresoDirectoDto>>, IOperacionIdempotente, IEscrituraDeTesoreria
{
    public Guid OperationKey { get; init; }
}

public sealed class RegisterDirectPaymentCommandValidator : AbstractValidator<RegisterDirectPaymentCommand>
{
    public RegisterDirectPaymentCommandValidator()
    {
        RuleFor(x => x.Egreso).NotNull();
        RuleFor(x => x.Egreso.Concept).MaximumLength(120).When(x => x.Egreso is not null);
        RuleFor(x => x.Egreso.Expenses).Must(l => l.Count <= 50).WithMessage("Hasta 50 cuentas de gasto por egreso.").When(x => x.Egreso is not null);
        RuleFor(x => x.Egreso.UploadedAtBankBy).MaximumLength(120).When(x => x.Egreso is not null);
        RuleFor(x => x.Egreso.AuthorizedAtBankBy).MaximumLength(120).When(x => x.Egreso is not null);
    }
}

public sealed class RegisterDirectPaymentCommandHandler(IApplicationDbContext db, ReglasDelEgresoDirecto reglas, ISender sender, ICerrojoDeTesoreria cerrojo)
    : IRequestHandler<RegisterDirectPaymentCommand, Result<EgresoDirectoDto>>
{
    public const string CodigoInvalido = "Treasury.DirectPayment.Invalid";
    public const string CodigoOrdenNoLista = "Treasury.DirectPayment.OrderNotReady";

    public async Task<Result<EgresoDirectoDto>> Handle(RegisterDirectPaymentCommand request, CancellationToken ct)
    {
        var e = request.Egreso;
        var revision = await reglas.RevisarAsync(e, ct);
        if (!revision.CanRegister)
        {
            var bloqueantes = revision.Problems.Where(p => p.Blocking).ToList();
            return Fallo(new ErrorConDatos(CodigoInvalido,
                bloqueantes.Count == 1 ? bloqueantes[0].Message : $"No se registró nada: hay {bloqueantes.Count} cosas por corregir.", new { problems = bloqueantes }));
        }

        return await TransaccionExplicita.EjecutarAsync(db, async () =>
        {
            var tipo = e.VoucherTypeCode.Trim().ToUpperInvariant();
            var concepto = e.Concept.Trim();

            // 0. Los cerrojos de lo que ya existe, en su orden y antes de numerar nada (data-model §0.5). El egreso corre comandos enteros en una sola
            //    transacción: la orden numera y después el lote vuelve a pedir la cuenta de origen, la orden y el lote. Sin esto el cerrojo lanzaba «pidió
            //    TES_BankAccounts después de la numeración» y el egreso no se registraba (producción, 2026-12-04). La cuenta va en exclusivo porque marcar
            //    enviado la pide así; la orden y el lote los crea esta transacción y se anotan como suyos al crearlos.
            await cerrojo.TomarSetupAsync(ct: ct);
            var cuentaId = await db.OwnBankAccounts.AsNoTracking().Where(c => c.PublicId == e.BankAccountPublicId).Select(c => c.Id).SingleAsync(ct);
            await cerrojo.BloquearAsync(NivelDeTesoreria.CuentaDeOrigen, [cuentaId], exclusivo: true, ct);

            // 1. La causación en Contabilidad.
            var borrador = await sender.Send(new SaveDraftDocumentCommand(null, tipo, e.Date, $"Egreso: {concepto}", ReglasDelEgresoDirecto.Lineas(e)), ct);
            if (borrador.IsFailure) return Fallo(borrador.Error);
            if (borrador.Value.Errors.FirstOrDefault(x => x.Severity != "Aviso") is { } error)
                return Fallo(new ErrorConDatos(CodigoInvalido, $"La causación tiene un error en la línea {error.LineNumber}: {error.Message}", new { problems = new[] { error } }));
            var contabilizado = await sender.Send(new PostDocumentCommand(borrador.Value.PublicId), ct);
            if (contabilizado.IsFailure) return Fallo(contabilizado.Error);
            var comprobante = string.Create(CultureInfo.InvariantCulture, $"{tipo} {contabilizado.Value.Number}");

            // 2. La orden desde la cuenta por pagar recién causada (sin documento cruce: la clave es tipo#número).
            var cruce = ClaveDeCuentaPorPagar.DelComprobante(tipo, contabilizado.Value.Number);
            var orden = await sender.Send(new ConvertAccountingPayableCommand(e.BeneficiaryPersonPublicId, cruce, ReglasDelEgresoDirecto.Neto(e), e.Date, concepto)
                { OperationKey = Guid.NewGuid() }, ct);
            if (orden.IsFailure) return Fallo(orden.Error);
            var ordenId = orden.Value.PaymentOrderPublicId!.Value;
            var ordenInterna = await db.PaymentOrders.AsNoTracking().Where(o => o.PublicId == ordenId).Select(o => o.Id).SingleAsync(ct);
            cerrojo.AnotarFilasPropias(NivelDeTesoreria.Ordenes, [ordenInterna]);
            if (e.Form == PaymentBatchForm.Checks)
            {
                var cheque = await sender.Send(new PayPaymentOrderByCheckCommand(ordenId, "Egreso directo pagado con cheque") { OperationKey = Guid.NewGuid() }, ct);
                if (cheque.IsFailure) return Fallo(cheque.Error);
            }
            var actual = await sender.Send(new GetPaymentOrderQuery(ordenId), ct);
            if (actual.IsSuccess && actual.Value.Status != PaymentOrderState.Ready)
                actual = await sender.Send(new RevalidatePaymentOrderCommand(ordenId) { OperationKey = Guid.NewGuid() }, ct);
            if (actual.IsFailure) return Fallo(actual.Error);
            if (actual.Value.Status != PaymentOrderState.Ready)
                return Fallo(new ErrorConDatos(CodigoOrdenNoLista,
                    $"No se registró nada: la orden no quedaría lista para pagar. {string.Join(" ", actual.Value.PendingReasons.Select(NombresDeTesoreria.Motivo))}",
                    new { reasons = actual.Value.PendingReasons }));

            // 3. El lote, enviado a aprobación.
            var lote = await sender.Send(new CreatePaymentBatchCommand(e.BankAccountPublicId, e.Form, e.Date, [ordenId], Note: $"Egreso directo: {concepto}")
                { OperationKey = Guid.NewGuid() }, ct);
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

            // 4. Aprobar y enviar, si la persona puede; si no, queda por aprobar (no es un error).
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
                var (enviado, motivo) = await IntentarAsync(() => sender.Send(new MarkPaymentBatchSentByPortalCommand(estado.PublicId, e.UploadedAtBankBy!.Trim(),
                    e.AuthorizedAtBankBy!.Trim()) { OperationKey = Guid.NewGuid() }, ct), ct);
                if (enviado is not null) estado = enviado;
                pendiente ??= motivo;
            }

            return Result.Success(new EgresoDirectoDto(comprobante, ordenId, orden.Value.OrderNumber!, estado.PublicId, estado.Number, estado.Status,
                NombresDeTesoreria.EtapaDeLote(estado.Status), QueSigue(estado), pendiente));
        }, ct);
    }

    /// <summary>
    /// Un paso opcional (aprobar o marcar enviado) dentro de un punto de guardado: si lo rechaza, lo que alcanzó a escribir se revierte y el egreso sigue
    /// en el estado anterior; el motivo se devuelve para decirlo en pantalla.
    /// </summary>
    private async Task<(PaymentBatchDto? Lote, string? Motivo)> IntentarAsync(Func<Task<Result<PaymentBatchDto>>> paso, CancellationToken ct)
    {
        var guardado = await TransaccionExplicita.PuntoDeGuardadoAsync(db, ct);
        var r = await paso();
        if (r.IsSuccess) return (r.Value, null);
        await TransaccionExplicita.VolverAAsync(db, guardado, ct);
        return (null, r.Error.Message);
    }

    private static string QueSigue(PaymentBatchDto lote) => (lote.Status, lote.Form) switch
    {
        (PaymentBatchState.PendingApproval, _) => $"Aprobar el lote {lote.Number} en Lotes de pago.",
        (PaymentBatchState.Approved, PaymentBatchForm.File) => $"Generar el archivo del lote {lote.Number}, cargarlo en el banco y marcarlo enviado.",
        (PaymentBatchState.Approved, PaymentBatchForm.BankPortal) => "Hacer el pago en el portal del banco y marcar el lote enviado.",
        (PaymentBatchState.Approved, _) => "Emitir el cheque y entregarlo.",
        (PaymentBatchState.Sent, _) => "Cuando el banco confirme, registre el pago con su constancia.",
        _ => "Siga el pago en la bandeja.",
    };

    private static Result<EgresoDirectoDto> Fallo(Error error) => Result.Failure<EgresoDirectoDto>(error);
}
