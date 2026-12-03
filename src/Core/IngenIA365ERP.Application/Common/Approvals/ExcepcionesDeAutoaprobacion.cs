using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Receipts.Parameters;

namespace IngenIA365ERP.Application.Common.Approvals;

/// <summary>
/// Las únicas excepciones a la segregación fija del motor (FR-010), leídas una vez por petición: el saldo inicial de inventario
/// (<see cref="AutoaprobacionDelSaldoInicial"/>) y Tesorería cuando una sola persona hace todo (<c>TES/UnaPersonaHaceTodo</c>, feature 030),
/// que deja a quien preparó un lote o un traslado aprobarlo. Fuera de esos niveles la regla fija sigue intacta. (nuevo)
/// </summary>
public sealed record ExcepcionesDeAutoaprobacion(bool SaldoInicial, bool Tesoreria)
{
    /// <summary>Los niveles de Tesorería que la excepción alcanza: aprobar lotes de pago y traslados entre cuentas.</summary>
    public static readonly IReadOnlySet<string> PermisosDeTesoreria = new HashSet<string>(StringComparer.Ordinal)
    {
        "Treasury.Batches.Approve", "Treasury.Transfers.Approve",
    };

    public static readonly ExcepcionesDeAutoaprobacion Ninguna = new(false, false);

    public static async Task<ExcepcionesDeAutoaprobacion> CargarAsync(IApplicationDbContext db, ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct) =>
        new(await AutoaprobacionDelSaldoInicial.PermitidaAsync(db, ct), await TesoreriaPermitidaAsync(lector, hoy, ct));

    /// <summary>¿Está encendido <c>TES/UnaPersonaHaceTodo</c> a <paramref name="hoy"/>? Sin lector (pruebas viejas) o sin la clave, no.</summary>
    public static async Task<bool> TesoreriaPermitidaAsync(ILectorDeParametros? lector, DateOnly hoy, CancellationToken ct)
    {
        if (lector is null) return false;
        var leido = await lector.LeerAsync(ParametrosDeRecaudoYTesoreria.ModuloTesoreria, ParametrosDeRecaudoYTesoreria.TesoreriaUnaPersonaHaceTodo, hoy, ct: ct);
        return leido.IsSuccess && leido.Value.Valor is true;
    }

    /// <summary>¿Aplica la excepción de Tesorería a esta solicitud? Encendida y el nivel actual es uno de <see cref="PermisosDeTesoreria"/>.</summary>
    public bool TesoreriaAplica(ApprovalRequest solicitud) =>
        Tesoreria && VistaDeSolicitudes.NivelActual(solicitud)?.PermissionCode is { } permiso && PermisosDeTesoreria.Contains(permiso);

    /// <summary>La segregación del motor con las excepciones que apliquen a <paramref name="solicitud"/>.</summary>
    public MotivoDeExclusion? Validar(int decisor, ApprovalRequest solicitud)
    {
        var tesoreria = TesoreriaAplica(solicitud);
        return EvaluadorDePolitica.ValidarDecision(decisor, VistaDeSolicitudes.ParticipantesDe(solicitud),
            admiteAlCreador: tesoreria || AutoaprobacionDelSaldoInicial.Aplica(SaldoInicial, solicitud), admiteParticipantes: tesoreria);
    }
}
