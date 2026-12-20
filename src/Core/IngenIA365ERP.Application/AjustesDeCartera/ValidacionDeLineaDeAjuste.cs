using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.AjustesDeCartera;

// 2026-12-08 (feature 035, entrega D; pedido del dueño: «validaciones contables al salir del campo, como en Comprobantes»). (nuevo)

/// <summary>
/// <c>POST /api/lending/adjustments/{id}/lines/validate</c> (<c>Lending.Adjustments.Register</c>): revisa <b>una</b> línea de la grilla sin guardar nada, para
/// que la pantalla la señale al salir del campo. Resuelve la línea como al guardar (<see cref="NotasDeAjuste.ResolverAsync"/>) y, si es contable, le aplica las
/// reglas de la nota (activa, de movimiento, habilitada para Ajustes —con «Ajustes.CualquierCuentaDelPlan», sólo de movimiento—, cuenta libre) y las de la cuenta por el contrato contable
/// (<see cref="AccountingPoster.ValidarAsync"/>: tercero, documento cruce, centro de costo, sucursal y base), las mismas que aplicará al contabilizar. La línea
/// va con su espejo para que el comprobante de prueba cuadre; sólo se devuelve lo de la línea. Los errores de encabezado (tipo, período) son de la revisión de
/// la nota, no de aquí. Vacío = la línea está bien. (nuevo)
/// </summary>
public sealed record ValidateAdjustmentLineQuery(Guid NotePublicId, AdjustmentLineInput Line) : IRequest<Result<IReadOnlyList<ProblemaDeLaNotaDto>>>;

public sealed class ValidateAdjustmentLineQueryHandler(
    IApplicationDbContext db,
    NotasDeAjuste notas,
    AccountingPoster poster,
    ILectorDeParametros lector,
    IPermissionChecker permisos) : IRequestHandler<ValidateAdjustmentLineQuery, Result<IReadOnlyList<ProblemaDeLaNotaDto>>>
{
    public async Task<Result<IReadOnlyList<ProblemaDeLaNotaDto>>> Handle(ValidateAdjustmentLineQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request.Line);
        var nota = await db.AdjustmentNotes.AsNoTracking().FirstOrDefaultAsync(n => n.PublicId == request.NotePublicId && !n.IsDeleted, ct);
        if (nota is null) return Result.Failure<IReadOnlyList<ProblemaDeLaNotaDto>>(ErroresDeAjustes.Inexistente());

        var problemas = new List<ProblemaDeLaNotaDto>();
        var resueltas = await notas.ResolverAsync(nota, [request.Line], ct);
        if (resueltas.IsFailure)
        {
            if (resueltas.Error is ErrorConDatos { Data: var datos } && datos?.GetType().GetProperty("errors")?.GetValue(datos) is IEnumerable<ErrorDeFilaDeAjuste> filas)
                problemas.AddRange(filas.Select(f => new ProblemaDeLaNotaDto(null, f.Column, ErroresDeAjustes.CodigoLineasInvalidas, f.Message)));
            else problemas.Add(new ProblemaDeLaNotaDto(null, "line", resueltas.Error.Code, resueltas.Error.Message));
            return Result.Success<IReadOnlyList<ProblemaDeLaNotaDto>>(problemas);
        }

        var linea = resueltas.Value[0];
        if (linea.Kind != AdjustmentLineKind.LedgerAccount || linea.AccountId is not { } cuentaId)
            return Result.Success<IReadOnlyList<ProblemaDeLaNotaDto>>(problemas);

        var cuenta = await db.ChartOfAccounts.AsNoTracking().Where(c => c.Id == cuentaId)
            .Select(c => new { c.Code, c.IsActive, c.IsMovement, c.EnabledModules }).FirstAsync(ct);
        void Bloquea(string campo, string codigo, string mensaje) => problemas.Add(new ProblemaDeLaNotaDto(null, campo, codigo, mensaje));
        // 2026-12-20: con «Ajustes.CualquierCuentaDelPlan» en «Sí» basta que sea de movimiento (también en el comprobante de prueba, abajo).
        var cualquierCuenta = await CuentaDeAjuste.CualquierCuentaDelPlanAsync(lector, nota.ValueDate, ct);
        switch (CuentaDeAjuste.Rechazo(cuenta.IsActive, cuenta.IsMovement, cuenta.EnabledModules, cualquierCuenta))
        {
            case RechazoDeCuentaDeAjuste.Inactiva:
                Bloquea("account", "Accounting.Account.Inactive", $"La cuenta {cuenta.Code} está inactiva.");
                break;
            case RechazoDeCuentaDeAjuste.NoDeMovimiento:
                Bloquea("account", "Accounting.Account.NotMovement", $"La cuenta {cuenta.Code} no recibe movimiento: elija una auxiliar.");
                break;
            case RechazoDeCuentaDeAjuste.NoHabilitada:
                Bloquea("account", "Accounting.Account.ModuleNotEnabled", $"La cuenta {cuenta.Code} no está habilitada para «Ajustes de cartera» en el plan de cuentas.");
                break;
        }
        var propuesta = nota.ReasonId is { } motivo
            ? await db.AdjustmentReasons.AsNoTracking().Where(r => r.Id == motivo).Select(r => r.ProposedAccountId).FirstOrDefaultAsync(ct)
            : null;
        if (propuesta != cuentaId && !await permisos.HasPermissionAsync(ReglasDeLaNotaDeAjuste.PermisoCuentaLibre, ct))
            Bloquea("account", ReglasDeLaNotaDeAjuste.PermisoCuentaLibre, propuesta is null
                ? $"El motivo no propone cuenta: usar la cuenta {cuenta.Code} exige el permiso «Cuenta libre en notas de ajuste»."
                : $"El motivo propone otra cuenta: usar la cuenta {cuenta.Code} exige el permiso «Cuenta libre en notas de ajuste».");
        if (problemas.Count > 0) return Result.Success<IReadOnlyList<ProblemaDeLaNotaDto>>(problemas);

        // Las reglas de la cuenta, por el contrato: la línea y su espejo con la misma cuenta, para que el comprobante de prueba cuadre.
        var tipo = await ReglasDeLaNotaDeAjuste.TipoDeComprobanteAsync(lector, nota.ValueDate, ct) ?? string.Empty;
        var cruce = string.IsNullOrWhiteSpace(linea.CrossDocument) ? null : linea.CrossDocument.Trim();
        var debito = linea.Operation == AdjustmentOperation.Debit;
        var propia = new PostingLine
        {
            AccountId = cuentaId,
            Debit = debito ? linea.Amount : 0m,
            Credit = debito ? 0m : linea.Amount,
            Detail = nota.Number,
            PersonId = linea.ThirdPartyPersonId ?? linea.PersonId,
            BranchId = linea.AccountBranchId ?? nota.BranchId,
            CostCenterId = linea.CostCenterId,
            CrossDocumentType = ContenidoDeLaNota.TipoDeCruce(linea, ConstructorDeComprobanteDeModulo.CruceOtro),
            CrossDocumentNumber = cruce,
        };
        var espejo = propia with { Debit = propia.Credit, Credit = propia.Debit };
        var validacion = await poster.ValidarAsync(new PostingRequest(tipo, nota.ValueDate, $"Nota de ajuste {nota.Number}",
            new AccountingOrigin(ModuloContable.Ajustes, ComprobanteDeLaNota.TipoDeOrigen, nota.PublicId), [propia, espejo]) { CualquierCuentaEnAjustes = cualquierCuenta }, ct);
        problemas.AddRange(validacion.Errores.Where(e => e.LineNumber == 1).Select(e => new ProblemaDeLaNotaDto(null, e.Field, e.Code, e.Message)));
        problemas.AddRange(validacion.Avisos.Where(e => e.LineNumber == 1).Select(e => new ProblemaDeLaNotaDto(null, e.Field, e.Code, e.Message, false)));
        return Result.Success<IReadOnlyList<ProblemaDeLaNotaDto>>(problemas);
    }
}

/// <summary>
/// <c>GET /api/lending/adjustments/persons/{personId}/loans/{loanId}</c> (<c>Lending.Adjustments.Read</c>): el detalle de un crédito de la persona —saldos por
/// concepto y cuotas con lo que cada una debe— para la ventana de estado de cuenta de la nota. Es el mismo detalle que mira la caja (por
/// <see cref="GetPayableObligationDetailQuery"/>); el crédito tiene que ser de la persona como deudora. (nuevo)
/// </summary>
public sealed record GetAdjustmentLoanDetailQuery(Guid PersonPublicId, Guid LoanPublicId) : IRequest<Result<DetalleDeObligacionDto>>;

public sealed class GetAdjustmentLoanDetailQueryHandler(IApplicationDbContext db, ISender sender) : IRequestHandler<GetAdjustmentLoanDetailQuery, Result<DetalleDeObligacionDto>>
{
    public async Task<Result<DetalleDeObligacionDto>> Handle(GetAdjustmentLoanDetailQuery request, CancellationToken ct)
    {
        var deLaPersona = await db.Loans.AsNoTracking().AnyAsync(l => l.PublicId == request.LoanPublicId && !l.IsDeleted
            && db.People.Any(p => p.Id == l.DebtorPersonId && p.PublicId == request.PersonPublicId), ct);
        if (!deLaPersona)
            return Result.Failure<DetalleDeObligacionDto>(new Error("Lending.Adjustment.LoanNotOfPerson", "El crédito no es de la persona como deudora."));
        return await sender.Send(new GetPayableObligationDetailQuery(request.LoanPublicId), ct);
    }
}
