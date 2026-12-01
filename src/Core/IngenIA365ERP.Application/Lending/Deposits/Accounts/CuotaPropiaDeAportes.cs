using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using IngenIA365ERP.Domain.Lending.Parameters;

namespace IngenIA365ERP.Application.Lending.Deposits.Accounts;

/// <summary>
/// 2026-11-24: lo que se digita de la cuota de una cuenta de aportes al abrirla o al corregirla. Con <c>Aportes.OrigenDeLaCuota = DeLaCuenta</c> van la
/// cuota, la fecha del primer descuento y el canal (la periodicidad, si no viene, es la de la línea); con <c>DeLaLinea</c>, la fecha del primer descuento
/// y el canal, opcionales (2026-12-01). (nuevo)
/// </summary>
public sealed record ContributionAccountInstallmentInput(
    decimal? Amount = null,
    RepaymentPeriodicity? Periodicity = null,
    DateOnly? FirstDueDate = null,
    RepaymentChannel? PaymentChannel = null);

/// <summary>
/// Las condiciones de la cuota de una cuenta de aportes: las propias si las tiene; si no, rige la línea. <see cref="CurrentAmount"/> y
/// <see cref="CurrentPeriodicity"/> (2026-12-01) son las que rigen hoy, propias o de la línea (<see cref="CondicionesDeCuotaDeAportes"/>). (nuevo)
/// </summary>
public sealed record ContributionAccountInstallmentDto(
    bool OwnInstallment,
    decimal? Amount,
    RepaymentPeriodicity? Periodicity,
    DateOnly? FirstDueDate,
    RepaymentChannel? PaymentChannel)
{
    /// <summary>La cuota que rige hoy: la propia o la de la línea; nula si no se pudo calcular.</summary>
    public decimal? CurrentAmount { get; init; }

    /// <summary>La periodicidad que rige hoy: la propia o la de la línea.</summary>
    public RepaymentPeriodicity? CurrentPeriodicity { get; init; }
}

/// <summary>2026-12-01: la cuota que propone la línea a una cuenta nueva: su valor (nulo si no se pudo calcular), la periodicidad y el día de vencimiento.</summary>
public sealed record ContributionLineInstallmentDto(decimal? Amount, RepaymentPeriodicity Periodicity, byte? DueDay);

/// <summary>
/// Lo que la apertura de una cuenta de aportes pide hoy: el origen de la cuota, los canales de pago que se ofrecen y, si se nombró la línea, la cuota que
/// ella propone (2026-12-01). (nuevo)
/// </summary>
public sealed record ContributionInstallmentModeDto(string Mode, IReadOnlyList<RepaymentChannel> Channels, ContributionLineInstallmentDto? Line = null);

/// <summary>
/// 2026-11-24 (pedido del dueño): la cuota de una cuenta de aportes puede ser propia de la cuenta. El parámetro
/// <see cref="ParametrosDeCartera.AportesOrigenDeLaCuota"/> decide si se digita al abrirla (<c>DeLaCuenta</c>) o rige la de la línea (<c>DeLaLinea</c>, de
/// fábrica). Lo digitado queda en la cuenta y lo usa el generador de cuotas, aunque después cambie el parámetro. El canal de pago dice quién descuenta:
/// la nómina propia, la pagaduría o ninguno de los dos (caja); el débito automático no se ofrece porque hoy sólo paga créditos. 2026-12-01: la fecha del
/// primer descuento se pide en los dos modos (su día es el vencimiento de cada cuota), no puede ser anterior a hoy, y la periodicidad es la de la línea.
/// (nuevo)
/// </summary>
public static class CuotaPropiaDeAportes
{
    public const string CodigoCuotaRequerida = "Lending.Contributions.InstallmentRequired";
    public const string CodigoCuotaDeLaLinea = "Lending.Contributions.InstallmentFromLine";
    public const string CodigoCuotaInvalida = "Lending.Contributions.InstallmentInvalid";
    public const string CodigoCanalNoAdmitido = "Lending.Contributions.ChannelNotAllowed";
    public const string CodigoSoloAportes = "Lending.Contributions.InstallmentOnlyForContributions";

    /// <summary>Los canales que se ofrecen para una cuenta de aportes.</summary>
    public static IReadOnlyList<RepaymentChannel> Canales { get; } =
        [RepaymentChannel.Cashier, RepaymentChannel.OwnPayroll, RepaymentChannel.PaymasterDeduction];

    /// <summary>¿La cooperativa pide la cuota al abrir cada cuenta a <paramref name="fecha"/>? Si el parámetro no se lee, su defecto (la de la línea).</summary>
    public static async Task<bool> DeLaCuentaAsync(ReglasDeParametrosDeCartera parametros, DateOnly fecha, CancellationToken ct)
    {
        var leido = await parametros.LeerAsync(ParametrosDeCartera.AportesOrigenDeLaCuota, fecha, ct: ct);
        return leido.IsSuccess && string.Equals(leido.Value.Valor?.ToString(), ParametrosDeCartera.CuotaDeLaCuenta, StringComparison.Ordinal);
    }

    /// <inheritdoc cref="DeLaCuentaAsync(ReglasDeParametrosDeCartera, DateOnly, CancellationToken)"/>
    public static async Task<bool> DeLaCuentaAsync(ILectorDeParametros lector, DateOnly fecha, CancellationToken ct)
    {
        var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.AportesOrigenDeLaCuota, fecha, ct: ct);
        return leido.IsSuccess && string.Equals(leido.Value.Valor?.ToString(), ParametrosDeCartera.CuotaDeLaCuenta, StringComparison.Ordinal);
    }

    /// <summary>
    /// Valida lo digitado. Con <paramref name="deLaCuenta"/>: cuota (0 o más), fecha del primer descuento y canal obligatorios; la periodicidad, si viene,
    /// periódica (sin ella rige la de la línea). Sin él: la cuota y la periodicidad son de la línea y no se digitan; la fecha y el canal, opcionales. La
    /// fecha no puede ser anterior a <paramref name="hoy"/> salvo que sea la que la cuenta ya tiene (<paramref name="fechaActual"/>, al corregir).
    /// </summary>
    public static Result Validar(ContributionAccountInstallmentInput? e, bool deLaCuenta, DateOnly hoy, DateOnly? fechaActual = null)
    {
        if (e?.PaymentChannel is { } canal && !Canales.Contains(canal))
            return Result.Failure(new ErrorConDatos(CodigoCanalNoAdmitido,
                "Una cuenta de aportes se paga por caja, por nómina o por pagaduría; el débito automático sólo paga créditos.",
                new { field = "contributionInstallment.paymentChannel" }));
        if (!deLaCuenta)
        {
            return e is { Amount: not null } or { Periodicity: not null }
                ? Result.Failure(new ErrorConDatos(CodigoCuotaDeLaLinea,
                    "La cooperativa toma la cuota de aportes de la línea: no se digitan la cuota ni la periodicidad. Para digitar la cuota de cada cuenta, "
                    + "cambie «Aportes.OrigenDeLaCuota» a «DeLaCuenta» en Parámetros de Cartera.", new { field = "contributionInstallment" }))
                : Fecha(e?.FirstDueDate, hoy, fechaActual);
        }

        var faltan = new List<string>();
        if (e?.Amount is null) faltan.Add("la cuota");
        if (e?.FirstDueDate is null) faltan.Add("la fecha del primer descuento");
        if (e?.PaymentChannel is null) faltan.Add("el canal de pago");
        if (faltan.Count > 0)
            return Result.Failure(new ErrorConDatos(CodigoCuotaRequerida,
                $"La cooperativa pide la cuota de cada cuenta de aportes: falta {string.Join(", ", faltan)}.", new { field = "contributionInstallment", missing = faltan }));
        // 2026-11-28: 0 = la cuenta no cobra cuota (una segunda cuenta de aportes del asociado, por ejemplo).
        if (e!.Amount < 0m) return Invalida("La cuota de aportes no puede ser negativa (0 = la cuenta no cobra cuota).", "amount");
        if (e.Periodicity is { } p && CuotasDeAportes.MesesPorPeriodo(p) == 0) return Invalida("Las cuotas de aportes son periódicas: elija una periodicidad.", "periodicity");
        return Fecha(e.FirstDueDate, hoy, fechaActual);
    }

    /// <summary>
    /// Deja en la cuenta lo digitado (lo que no viene queda nulo: rige la línea). La fecha del primer descuento que no viene se conserva: corregir sólo el
    /// canal no la borra.
    /// </summary>
    public static void Aplicar(MemberAccount cuenta, ContributionAccountInstallmentInput? e)
    {
        ArgumentNullException.ThrowIfNull(cuenta);
        cuenta.ContributionInstallmentAmount = e?.Amount;
        cuenta.ContributionInstallmentPeriodicity = e?.Periodicity;
        cuenta.ContributionFirstDueDate = e?.FirstDueDate ?? cuenta.ContributionFirstDueDate;
        cuenta.ContributionPaymentChannel = e?.PaymentChannel;
    }

    /// <summary>
    /// Las condiciones de la cuota de una cuenta de aportes; nulo en las demás naturalezas. Con <paramref name="vigentes"/>, también la cuota y la
    /// periodicidad que rigen hoy.
    /// </summary>
    public static ContributionAccountInstallmentDto? Dto(MemberAccount cuenta, CondicionesDeCuota? vigentes = null) => cuenta.Nature != LineNature.Contribution
        ? null
        : new ContributionAccountInstallmentDto(cuenta.ContributionInstallmentAmount is not null, cuenta.ContributionInstallmentAmount,
            cuenta.ContributionInstallmentPeriodicity, cuenta.ContributionFirstDueDate, cuenta.ContributionPaymentChannel)
        {
            CurrentAmount = vigentes?.Valor ?? cuenta.ContributionInstallmentAmount,
            CurrentPeriodicity = vigentes?.Periodicidad ?? cuenta.ContributionInstallmentPeriodicity,
        };

    /// <summary>¿Trae algún dato?</summary>
    public static bool TieneDatos(ContributionAccountInstallmentInput? e) =>
        e is { Amount: not null } or { Periodicity: not null } or { FirstDueDate: not null } or { PaymentChannel: not null };

    public static Error SoloAportes() => new ErrorConDatos(CodigoSoloAportes,
        "La cuota propia, la periodicidad, la fecha del primer descuento y el canal de pago son de las cuentas de aportes.", new { field = "contributionInstallment" });

    private static Result Fecha(DateOnly? fecha, DateOnly hoy, DateOnly? actual) =>
        fecha is { } f && f < hoy && f != actual
            ? Invalida($"La fecha del primer descuento no puede ser anterior a hoy ({hoy:dd/MM/yyyy}).", "firstDueDate")
            : Result.Success();

    private static Result Invalida(string mensaje, string campo) =>
        Result.Failure(new ErrorConDatos(CodigoCuotaInvalida, mensaje, new { field = $"contributionInstallment.{campo}" }));
}
