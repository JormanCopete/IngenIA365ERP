using FluentValidation;
using IngenIA365ERP.Application.Common.Behaviors;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Persistence;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Domain.Enums.Lending;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Deposits.Accounts;

/// <summary>
/// 2026-11-24 (pedido del dueño): corrige la cuota de una cuenta de aportes —cuota, periodicidad, fecha del primer descuento y canal de pago—
/// (<c>PUT /api/lending/accounts/{id}/contribution-installment</c>, <c>Lending.Accounts.Open</c>, con motivo y clave; la auditoría del comando guarda lo
/// nuevo y el motivo). Rige hacia adelante: las cuotas ya generadas no cambian, las que faltan salen con lo corregido. Si la cuenta ya tiene cuota propia
/// o la cooperativa la pide al abrir (<c>Aportes.OrigenDeLaCuota = DeLaCuenta</c>), se corrigen la cuota, la fecha y el canal; si no, la fecha y el canal
/// (2026-12-01). Una fecha nueva no puede ser anterior a hoy; la que la cuenta ya tiene se conserva aunque lo sea. (nuevo)
/// </summary>
public sealed record SetContributionInstallmentCommand(Guid AccountPublicId, ContributionAccountInstallmentInput Input, string Reason)
    : IRequest<Result<MemberAccountDto>>, IOperacionIdempotente, IConMotivo
{
    public Guid OperationKey { get; init; }
}

public sealed class SetContributionInstallmentCommandValidator : ValidadorConMotivo<SetContributionInstallmentCommand>
{
    public SetContributionInstallmentCommandValidator()
    {
        RuleFor(x => x.AccountPublicId).NotEmpty();
        RuleFor(x => x.Input).NotNull();
    }
}

public sealed class SetContributionInstallmentCommandHandler(
    IApplicationDbContext db,
    IAlcanceDeCartera alcance,
    LendingAuditEmitter auditoria,
    ReglasDeParametrosDeCartera parametros,
    IDateTimeService reloj) : IRequestHandler<SetContributionInstallmentCommand, Result<MemberAccountDto>>
{
    public async Task<Result<MemberAccountDto>> Handle(SetContributionInstallmentCommand request, CancellationToken ct)
    {
        var leida = await LectorDeCuentas.CuentaEnAlcanceAsync(db, alcance, auditoria, request.AccountPublicId, seguir: true, ct);
        if (leida.IsFailure) return Result.Failure<MemberAccountDto>(leida.Error);
        var cuenta = leida.Value;
        if (cuenta.Nature != LineNature.Contribution) return Result.Failure<MemberAccountDto>(CuotaPropiaDeAportes.SoloAportes());
        if (cuenta.AdmiteOperaciones() is { } cerrada) return Result.Failure<MemberAccountDto>(ErroresDeCuentas.De(cerrada));

        var hoy = reloj.HoyLocal;
        var todo = cuenta.ContributionInstallmentAmount is not null || await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct);
        if (CuotaPropiaDeAportes.Validar(request.Input, todo, hoy, cuenta.ContributionFirstDueDate) is { IsFailure: true } mala)
            return Result.Failure<MemberAccountDto>(mala.Error);

        CuotaPropiaDeAportes.Aplicar(cuenta, request.Input);
        await db.SaveChangesAsync(ct);
        return Result.Success(await LectorDeCuentas.DtoAsync(db, cuenta, hoy, ct));
    }
}

/// <summary>
/// 2026-11-24: lo que pide hoy la apertura de una cuenta de aportes (<c>GET /api/lending/accounts/contribution-installment-mode?line=</c>): el origen de la
/// cuota (<c>DeLaLinea</c> o <c>DeLaCuenta</c>), los canales de pago que se ofrecen y, si se nombra la línea (2026-12-01), la cuota, la periodicidad y el
/// día de vencimiento que ella propone (<see cref="CondicionesDeCuotaDeAportes.DeLaLineaAsync"/>). (nuevo)
/// </summary>
public sealed record GetContributionInstallmentModeQuery(Guid? LinePublicId = null) : IRequest<Result<ContributionInstallmentModeDto>>;

public sealed class GetContributionInstallmentModeQueryHandler(IApplicationDbContext db, ReglasDeParametrosDeCartera parametros, IDateTimeService reloj,
    IValoresNacionales? valores = null)
    : IRequestHandler<GetContributionInstallmentModeQuery, Result<ContributionInstallmentModeDto>>
{
    public async Task<Result<ContributionInstallmentModeDto>> Handle(GetContributionInstallmentModeQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        var deLaCuenta = await CuotaPropiaDeAportes.DeLaCuentaAsync(parametros, hoy, ct);
        ContributionLineInstallmentDto? deLaLinea = null;
        if (request.LinePublicId is { } publica
            && await db.CreditLines.AsNoTracking().Where(l => l.PublicId == publica && l.Nature == LineNature.Contribution && !l.IsDeleted)
                .Select(l => (int?)l.Id).FirstOrDefaultAsync(ct) is { } lineaId
            && await CondicionesDeCuotaDeAportes.DeLaLineaAsync(db, valores, lineaId, hoy, ct) is { } propuesta)
            deLaLinea = new ContributionLineInstallmentDto(propuesta.Valor, propuesta.Periodicidad, propuesta.DiaDeVencimiento);
        return Result.Success(new ContributionInstallmentModeDto(
            deLaCuenta ? Domain.Lending.Parameters.ParametrosDeCartera.CuotaDeLaCuenta : Domain.Lending.Parameters.ParametrosDeCartera.CuotaDeLaLinea,
            CuotaPropiaDeAportes.Canales, deLaLinea));
    }
}
