using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending.Deposits;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Lending.Deposits.Activation;
using IngenIA365ERP.Application.Lending.Deposits.Contributions;
using IngenIA365ERP.Application.Lending.Deposits.Operations;
using IngenIA365ERP.Application.Lending.Payments;
using IngenIA365ERP.Domain.Adjustments;
using IngenIA365ERP.Domain.Entities.Lending.Deposits.Accounts;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Deposits;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Integration;

/// <summary>
/// La implementación de <see cref="IAjustesEnCuentas"/> (feature 035, 2026-12-10, pedido del dueño): la baja sin dinero de una cuenta de aportes o de ahorro que
/// pide una nota de ajuste de cartera. Corre en la transacción de quien llama: revisa la activación y el parámetro <c>Ajustes.BajarCuentas</c> de la línea, toma
/// el cerrojo de Cartera (setup compartido, el titular y la cuenta, el orden del contrato de cuentas), en aportes reparte la baja por clase de aporte con las reglas
/// del dueño (el mínimo no reducible del asociado con sus otras cuentas, nunca en cero con créditos vivos, el mínimo irreducible de la entidad), valida que la baja
/// se pueda contabilizar y la aplica por <see cref="RetiroDeCuenta"/> con <c>PorNota</c>: sin GMF, topes, firmas ni cargos. (nuevo)
/// </summary>
public sealed class AjustesEnCuentasDeCartera(
    IApplicationDbContext db,
    ITransaccionDelRecaudador transaccion,
    ICerrojoDeCartera cerrojo,
    ValidacionPreviaContableDeCartera validacionPrevia,
    EmisionDeCartera emision,
    ReglasDeAportes reglas,
    ReglasDeParametrosDeCartera parametros,
    RetiroDeCuenta retiros,
    ReversionDeCuentas reversion) : IAjustesEnCuentas
{
    /// <summary>El recaudador de las bajas por nota: su código y la clase con que Contabilidad lleva la contrapartida al puente de ajustes.</summary>
    public static Recaudador DeLaNota { get; } = new(IAjustesEnCuentas.Recaudador, ClaseDeRecaudador.Adjustment);

    /// <summary>El prefijo del número de la operación de una baja por nota.</summary>
    public const string Prefijo = "AJC-";

    public async Task<Result<BajaDeCuentaAplicada>> BajarAsync(SolicitudDeBajaDeCuenta solicitud, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentException.ThrowIfNullOrWhiteSpace(solicitud.Clave);
        if (!transaccion.HayEnCurso()) return Falla(ErroresDePagos.TransaccionRequerida());
        if (solicitud.Amount <= 0m) return Falla(new Error(ErroresDePagos.CodigoNoEncontrado, "El valor de la baja tiene que ser mayor que cero."));

        var huella = new HuellaDeCartera().Texto("key", solicitud.Clave).Identificador("account", solicitud.AccountPublicId).Decimal("amount", solicitud.Amount, 2)
            .Fecha("valueDate", solicitud.ValueDate).Texto("note", solicitud.NoteNumber).Calcular();
        var previa = await reversion.OperacionAsync(IAjustesEnCuentas.Recaudador, solicitud.Clave, ct);
        if (previa is not null)
            return string.Equals(previa.RequestSha256, huella, StringComparison.Ordinal)
                ? Result.Success(new BajaDeCuentaAplicada(previa.PublicId, previa.Number, true))
                : Falla(ErroresDePagos.ClaveReusada(solicitud.Clave));

        var cuenta = await db.MemberAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.PublicId == solicitud.AccountPublicId && !a.IsDeleted, ct);
        if (cuenta is null) return Falla(new Error(ErroresDePagos.CodigoNoEncontrado, "La cuenta no existe."));
        if (!(await ActivacionesDeCaptacion.LeerAsync(db, ct)).Activada(cuenta.Nature))
        {
            var (codigo, mensaje) = ContratoDeCuentasSinActivar.NoActivada(cuenta.Nature);
            return Falla(new ErrorConDatos(codigo, mensaje, new { nature = cuenta.Nature.ToString() }));
        }
        var clase = cuenta.Nature == LineNature.Contribution ? BajaDeCuenta.Aportes : BajaDeCuenta.Ahorros;
        if (!(await PermitidasAsync(cuenta, solicitud.ValueDate, ct)).HasFlag(clase))
            return Falla(new ErrorConDatos(IAjustesEnCuentas.CodigoNoPermitida,
                $"La nota no puede bajar la cuenta {cuenta.Number}: el parámetro «Ajustes.BajarCuentas» no incluye «{BajasDeCuenta.Texto(clase)}».",
                new { account = cuenta.Number, kind = clase.ToString() }));

        await cerrojo.TomarSetupAsync(exclusivo: false, ct);
        await cerrojo.BloquearDeudoresAsync([cuenta.HolderPersonId], ModoDeEspera.Esperar, ct);
        await cerrojo.BloquearCuentasAsync([cuenta.Id], ModoDeEspera.Esperar, ct);

        IReadOnlyList<(MemberAccountConcept Concepto, decimal Monto)>? porciones = null;
        if (cuenta.Nature == LineNature.Contribution)
        {
            var aportes = await PorcionesDeAportesAsync(cuenta, solicitud.Amount, solicitud.ValueDate, ct);
            if (aportes.IsFailure) return Falla(aportes.Error);
            porciones = aportes.Value;
        }

        // La baja se tiene que poder contabilizar (Contabilidad.FaltaDeRegla): el retiro con su recaudador «Adjustment» contra el puente de ajustes.
        var hecho = await emision.HechoDeCuentaAsync(cuenta, solicitud.ValueDate, ct);
        if (hecho.IsFailure) return Falla(hecho.Error);
        var decision = await validacionPrevia.DecidirAsync(Representativo(hecho.Value, porciones), OrigenDeValidacionPrevia.Pantalla,
            $"la baja de la cuenta {cuenta.Number} por la nota {solicitud.NoteNumber}", ct);
        if (decision.Bloqueo is { } bloqueo) return Falla(bloqueo);

        var motivo = $"Nota de ajuste {solicitud.NoteNumber}: {solicitud.Reason}".Trim();
        var pedido = new RetiroPedido(DeLaNota, solicitud.Clave, huella, cuenta.PublicId, solicitud.Amount, solicitud.ValueDate, ClaseDeMedioDeRecaudo.Adjustment, [],
            null, new ReferenciaDeRecibo(solicitud.NoteNumber, solicitud.ValueDate, solicitud.OfficePublicId, solicitud.NoteNumber, "NotaDeAjuste"), null,
            decision.Outcome, decision.Avisos, motivo)
        {
            ExigeFirmas = false,
            ExigeAtribucion = false,
            PorNota = true,
            PorcionesDeAportes = porciones,
            Prefijo = Prefijo,
        };
        var aplicado = await retiros.AplicarAsync(pedido, ct);
        if (aplicado.IsFailure) return Falla(aplicado.Error);
        return Result.Success(new BajaDeCuentaAplicada(aplicado.Value.Operacion.PublicId, aplicado.Value.Operacion.Number, aplicado.Value.YaAplicado));
    }

    public async Task<Result> ReversarAsync(string clave, string motivo, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        if (!transaccion.HayEnCurso()) return Result.Failure(ErroresDePagos.TransaccionRequerida());
        var original = await reversion.OperacionAsync(IAjustesEnCuentas.Recaudador, clave, ct);
        if (original is null || original.ReversedByOperationId is not null) return Result.Success();
        var cuenta = await db.MemberAccounts.AsNoTracking().FirstAsync(a => a.Id == original.MemberAccountId, ct);
        await cerrojo.TomarSetupAsync(exclusivo: false, ct);
        await cerrojo.BloquearDeudoresAsync([cuenta.HolderPersonId], ModoDeEspera.Esperar, ct);
        await cerrojo.BloquearCuentasAsync([cuenta.Id], ModoDeEspera.Esperar, ct);
        var reversado = await reversion.ReversarAsync(original, motivo, "AdjustmentNoteVoided", ct);
        return reversado.IsFailure ? Result.Failure(reversado.Error) : Result.Success();
    }

    /// <summary>
    /// De qué clases de aporte sale la baja: el reparto de una devolución (extraordinarios, revalorización, ordinarios y por último el mínimo) sin dejar al asociado
    /// bajo su mínimo no reducible —con lo que tiene en sus otras cuentas de aportes—, sin dejar sus aportes en cero si tiene créditos vivos y sin bajar el capital
    /// social del mínimo irreducible de la entidad. Lo pignorado y lo embargado lo respeta el retiro.
    /// </summary>
    public async Task<Result<IReadOnlyList<(MemberAccountConcept Concepto, decimal Monto)>>> PorcionesDeAportesAsync(MemberAccount cuenta, decimal monto,
        DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cuenta);
        var saldos = (await LectorDeCuentas.SaldosAsync(db, [cuenta.Id], ct)).GetValueOrDefault(cuenta.Id) ?? [];
        var enEsta = LectorDeCuentas.SaldoDelTitular(LineNature.Contribution, saldos);
        if (enEsta < monto) return FallaDeAportes(ErroresDeAportes.InsuficientePorNota(cuenta.Number, enEsta, monto));

        var total = (await reglas.AportesDeAsync(cuenta.HolderPersonId, ct)).Values.Sum();
        var creditos = await reglas.CreditosVivosAsync(cuenta.HolderPersonId, ct);
        if (creditos.Count > 0 && total - monto <= 0m) return FallaDeAportes(ErroresDeAportes.ACeroConCreditos(creditos));

        var version = await reglas.VersionAsync(cuenta, fecha, ct);
        var minimo = version is null ? 0m : await reglas.MinimoAsync(version, cuenta.HolderPersonId, fecha, ct);
        var minimoDeEsta = Math.Max(0m, minimo - Math.Max(0m, total - enEsta));
        var porciones = DebitoDeAportes.Repartir(saldos, monto, minimoDeEsta);
        if (porciones is null) return FallaDeAportes(ErroresDeAportes.MinimoPorNota(cuenta.Number, minimo, total, monto));

        if (await reglas.MinimoDeLaEntidadAsync(fecha, ct) is { } deLaEntidad && deLaEntidad > 0m)
        {
            var capital = await reglas.CapitalSocialAsync(ct);
            if (capital - monto < deLaEntidad) return FallaDeAportes(ErroresDeAportes.MinimoDeLaEntidadPorNota(deLaEntidad, capital, monto));
        }
        return Result.Success(porciones);
    }

    /// <summary>Lo que <c>Ajustes.BajarCuentas</c> deja bajar para la línea de la cuenta a la fecha; sin el parámetro, nada.</summary>
    private async Task<BajaDeCuenta> PermitidasAsync(MemberAccount cuenta, DateOnly fecha, CancellationToken ct)
    {
        var leido = await parametros.LeerAsync(ParametrosDeCartera.AjustesBajarCuentas, fecha, null, ParameterScopeKind.CreditLine, cuenta.CreditLineId, ct);
        return leido.IsSuccess ? BajasDeCuenta.Leer(leido.Value.Texto) : BajaDeCuenta.Ninguna;
    }

    /// <summary>La unidad que valida la baja: el retiro con su recaudador de la nota, por las clases de aporte que salen (en ahorros, el capital).</summary>
    private static IReadOnlyList<Application.Common.Integration.Accounting.MensajeContableDto> Representativo(HechoDeCuenta hecho,
        IReadOnlyList<(MemberAccountConcept Concepto, decimal Monto)>? porciones)
    {
        var d = hecho.Dimensiones();
        var cuenta = HechosRepresentativosDeCaptaciones.Cuenta(d, hecho.TitularPublicId, hecho.Cuenta.Number);
        var conceptos = porciones?.Select(p => p.Concepto).ToList() ?? [MemberAccountConcept.Principal];
        var retiro = new RetiroDeCuentaAplicadoV1
        {
            Account = cuenta.Referencia, HolderPersonPublicId = cuenta.Titular, Dimensions = d,
            Collector = new CollectorRefV1 { CollectorClass = nameof(ClaseDeRecaudador.Adjustment), PayerPersonPublicId = cuenta.Titular },
            Amounts = conceptos.Select(c => new DepositConceptAmountV1
            {
                Concept = c.ToString(), ContributionClass = EmisionDeCartera.ClaseDeAporte(c)?.ToString(), Amount = -1m, ReasonCode = RetiroDeCuenta.MotivoDeLaBajaPorNota,
            }).ToList(),
        };
        return HechosRepresentativosDeCaptaciones.Unidad(hecho.FechaContable, cuenta, retiro);
    }

    private static Result<BajaDeCuentaAplicada> Falla(Error e) => Result.Failure<BajaDeCuentaAplicada>(e);

    private static Result<IReadOnlyList<(MemberAccountConcept Concepto, decimal Monto)>> FallaDeAportes(Error e) =>
        Result.Failure<IReadOnlyList<(MemberAccountConcept Concepto, decimal Monto)>>(e);
}
