using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Lending.Parameters;
using IngenIA365ERP.Domain.Receipts.Parameters;

namespace IngenIA365ERP.Application.Common.Approvals;

/// <summary>
/// Las únicas excepciones a la segregación fija del motor (FR-010), leídas una vez por petición: el saldo inicial de inventario
/// (<see cref="AutoaprobacionDelSaldoInicial"/>) y Tesorería cuando una sola persona hace todo (<c>TES/UnaPersonaHaceTodo</c>, feature 030),
/// que deja a quien preparó un lote o un traslado aprobarlo, y Recaudo con <c>RCD/Caja.UnaPersonaHaceTodo</c> (feature 031), que deja a quien registró una
/// operación de la caja aprobarla, y las notas de ajuste de cartera con <c>LND/Ajustes.UnaPersonaHaceTodo</c> (feature 035, D1), que deja a quien registró
/// la nota aprobarla, y el proceso de causación de Cartera con <c>LND/Segregacion.UnaPersonaHaceTodo</c> (2026-12-10, pedido del dueño), que deja a quien
/// pidió ponerlo en firme aprobarlo él mismo, presente con su llave o su código. Fuera de esos niveles la regla fija sigue intacta. (nuevo)
/// </summary>
public sealed record ExcepcionesDeAutoaprobacion(bool SaldoInicial, bool Tesoreria, bool Recaudo = false, bool Ajustes = false, bool Causacion = false)
{
    /// <summary>Los niveles de Tesorería que la excepción alcanza: aprobar lotes de pago y traslados entre cuentas.</summary>
    public static readonly IReadOnlySet<string> PermisosDeTesoreria = new HashSet<string>(StringComparer.Ordinal)
    {
        "Treasury.Batches.Approve", "Treasury.Transfers.Approve",
    };

    public static readonly ExcepcionesDeAutoaprobacion Ninguna = new(false, false, false, false, false);

    public static async Task<ExcepcionesDeAutoaprobacion> CargarAsync(IApplicationDbContext db, ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct) =>
        new(await AutoaprobacionDelSaldoInicial.PermitidaAsync(db, ct), await TesoreriaPermitidaAsync(lector, hoy, ct), await RecaudoPermitidaAsync(lector, hoy, ct),
            await AjustesPermitidaAsync(lector, hoy, ct), await CausacionPermitidaAsync(lector, hoy, ct));

    /// <summary>¿Está encendido <c>LND/Segregacion.UnaPersonaHaceTodo</c> a <paramref name="hoy"/>? Sin lector o sin la clave, no. (2026-12-10)</summary>
    public static async Task<bool> CausacionPermitidaAsync(ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct)
    {
        if (lector is null) return false;
        var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.SegregacionUnaPersonaHaceTodo, hoy, ct: ct);
        return leido.IsSuccess && leido.Value.Valor is true;
    }

    /// <summary>¿Aplica la excepción del proceso de causación? Encendida y la solicitud es de un proceso de causación de Cartera. (2026-12-10)</summary>
    public bool CausacionAplica(ApprovalRequest solicitud) =>
        Causacion && string.Equals(solicitud.SourceType, ApprovalSourceTypes.LendingAccrualProcess, StringComparison.Ordinal);

    /// <summary>¿Está encendido <c>LND/Ajustes.UnaPersonaHaceTodo</c> a <paramref name="hoy"/>? Sin lector o sin la clave, no. (feature 035)</summary>
    public static async Task<bool> AjustesPermitidaAsync(ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct)
    {
        if (lector is null) return false;
        var leido = await lector.LeerAsync(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesUnaPersonaHaceTodo, hoy, ct: ct);
        return leido.IsSuccess && leido.Value.Valor is true;
    }

    /// <summary>¿Aplica la excepción de las notas de ajuste? Encendida y la solicitud es de una nota de ajuste de cartera. (feature 035)</summary>
    public bool AjustesAplica(ApprovalRequest solicitud) =>
        Ajustes && string.Equals(solicitud.SourceType, ApprovalSourceTypes.AdjustmentNote, StringComparison.Ordinal);

    /// <summary>¿Está encendido <c>TES/UnaPersonaHaceTodo</c> a <paramref name="hoy"/>? Sin lector (pruebas viejas) o sin la clave, no.</summary>
    public static async Task<bool> TesoreriaPermitidaAsync(ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct)
    {
        if (lector is null) return false;
        var leido = await lector.LeerAsync(ParametrosDeRecaudoYTesoreria.ModuloTesoreria, ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, hoy, ct: ct);
        return leido.IsSuccess && leido.Value.Valor is true;
    }

    /// <summary>¿Está encendido <c>RCD/Caja.UnaPersonaHaceTodo</c> a <paramref name="hoy"/>? Sin lector o sin la clave, no.</summary>
    public static async Task<bool> RecaudoPermitidaAsync(ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct)
    {
        if (lector is null) return false;
        var leido = await lector.LeerAsync(ParametrosDeRecaudoYTesoreria.ModuloRecaudo, ParametrosDeRecaudoYTesoreria.CajaUnaPersonaHaceTodo, hoy, ct: ct);
        return leido.IsSuccess && leido.Value.Valor is true;
    }

    /// <summary>¿Aplica la excepción de Recaudo? Encendida y la solicitud es de la fuente de operaciones de Recaudo.</summary>
    public bool RecaudoAplica(ApprovalRequest solicitud) =>
        Recaudo && string.Equals(solicitud.SourceType, ApprovalSourceTypes.ReceiptsOperation, StringComparison.Ordinal);

    /// <summary>¿Aplica la excepción de Tesorería a esta solicitud? Encendida y el nivel actual es uno de <see cref="PermisosDeTesoreria"/>.</summary>
    public bool TesoreriaAplica(ApprovalRequest solicitud) =>
        Tesoreria && VistaDeSolicitudes.NivelActual(solicitud)?.PermissionCode is { } permiso && PermisosDeTesoreria.Contains(permiso);

    /// <summary>La segregación del motor con las excepciones que apliquen a <paramref name="solicitud"/>.</summary>
    public MotivoDeExclusion? Validar(int decisor, ApprovalRequest solicitud)
    {
        var tesoreria = TesoreriaAplica(solicitud) || RecaudoAplica(solicitud) || AjustesAplica(solicitud) || CausacionAplica(solicitud);
        return EvaluadorDePolitica.ValidarDecision(decisor, VistaDeSolicitudes.ParticipantesDe(solicitud),
            admiteAlCreador: tesoreria || AutoaprobacionDelSaldoInicial.Aplica(SaldoInicial, solicitud), admiteParticipantes: tesoreria);
    }
}
