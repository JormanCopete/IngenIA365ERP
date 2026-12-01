using IngenIA365ERP.Application.Common.Integration.Transport;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Platform.Modules;
using IngenIA365ERP.Domain.Enums.Transport;
using IngenIA365ERP.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Transport.Integration;

/// <summary>
/// Los vehículos del parque como unidades de cobro de los cargos masivos de Cartera (2026-11-30, pedido del dueño: COOFLOPAL cobra el fondo de solidaridad
/// por vehículo). Implementa <see cref="IUnidadesDeCobroPorReferencia"/>, así que Cartera sigue sin conocer Transporte:
/// <list type="bullet">
/// <item>vigente es el vehículo <see cref="VehicleStatus.Active"/> sin fecha de retiro (el inactivo y el retirado no se cobran);</item>
/// <item>la referencia es la placa; sin placa, el lateral (código radio-móvil); sin ninguno, el número interno;</item>
/// <item>la persona es el propietario actual del vehículo y la oficina, la del vehículo;</item>
/// <item>el número de la unidad es el lateral (código radio-móvil), con el que la obligación se numera si la línea tiene prefijo (2026-11-30);</item>
/// <item>sin Transporte encendido en la cooperativa no hay unidades.</item>
/// </list>
/// (nuevo)
/// </summary>
public sealed class VehiculosComoUnidadesDeCobro(IApplicationDbContext db, IModulosHabilitados? modulos = null) : IUnidadesDeCobroPorReferencia
{
    public async Task<bool> DisponibleAsync(CancellationToken ct)
    {
        if (modulos is null) return true;
        return (await modulos.DeLaCooperativaActualAsync(ct)).Contains(ModulosHabilitables.Transporte);
    }

    public async Task<IReadOnlyList<UnidadDeCobro>> VigentesAsync(CancellationToken ct)
    {
        if (!await DisponibleAsync(ct)) return [];
        var vehiculos = await Vigentes()
            .Select(v => new { v.OwnerPersonId, v.Plate, v.RadioCode, v.InternalNumber, v.BranchId }).ToListAsync(ct);
        return vehiculos
            .Select(v => new UnidadDeCobro(v.OwnerPersonId, Referencia(v.Plate, v.RadioCode, v.InternalNumber), v.BranchId,
                string.IsNullOrWhiteSpace(v.RadioCode) ? null : v.RadioCode.Trim()))
            .Where(u => u.Reference.Length > 0)
            .OrderBy(u => u.Reference, StringComparer.Ordinal).ToList();
    }

    public async Task<bool> SigueVigenteAsync(int personId, string referencia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        if (!await DisponibleAsync(ct)) return false;
        var candidatos = await Vigentes()
            .Where(v => v.OwnerPersonId == personId && (v.Plate == referencia || v.RadioCode == referencia || v.InternalNumber == referencia))
            .Select(v => new { v.Plate, v.RadioCode, v.InternalNumber }).ToListAsync(ct);
        return candidatos.Any(v => Referencia(v.Plate, v.RadioCode, v.InternalNumber) == referencia);
    }

    /// <summary>La referencia de un vehículo: la placa; sin placa, el lateral; sin ninguno, el número interno.</summary>
    public static string Referencia(string? placa, string? lateral, string? numeroInterno) =>
        !string.IsNullOrWhiteSpace(placa) ? placa.Trim()
        : !string.IsNullOrWhiteSpace(lateral) ? lateral.Trim()
        : numeroInterno?.Trim() ?? string.Empty;

    private IQueryable<Domain.Entities.Transport.Vehicle> Vigentes() =>
        db.Vehicles.AsNoTracking().Where(v => !v.IsDeleted && v.Status == VehicleStatus.Active && v.RetiredOn == null);
}
