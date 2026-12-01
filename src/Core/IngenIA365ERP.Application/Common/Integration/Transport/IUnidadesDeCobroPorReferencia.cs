namespace IngenIA365ERP.Application.Common.Integration.Transport;

// 2026-11-30 (pedido del dueño: COOFLOPAL cobra el fondo de solidaridad FDOSOL por cada vehículo del parque, no por asociado): la lectura con la que los
// cargos masivos de Cartera arman una línea por unidad de cobro. Cartera no lee tablas TRN_ ni conoce Transporte (LaCarteraNoConoceTransporte):
// Transporte publica este puerto de sólo lectura y lo implementa en Application/Transport. (nuevo)

/// <summary>
/// Una unidad de cobro vigente (nuevo): la persona que paga (el dueño), la referencia con que se identifica en la corrida (la placa, o el lateral si no
/// tiene), la oficina de la unidad si la tiene (<c>COR_Branches.Id</c>), que sólo se usa si el dueño no tiene la suya, y el número de la unidad (el
/// lateral), con el que la obligación se numera si la línea tiene prefijo (<c>CargoMasivo.PrefijoDelNumero</c>, 2026-11-30).
/// </summary>
public sealed record UnidadDeCobro(int PersonId, string Reference, int? BranchId, string? Number = null);

/// <summary>
/// <b>Las unidades de cobro por referencia</b> (2026-11-30), de sólo lectura: hoy, los vehículos activos y no retirados del parque de Transporte con su
/// propietario. Lo usa la corrida de cargos masivos con origen <c>ChargeUnits</c>; sin el módulo que las ofrece encendido en la cooperativa,
/// <see cref="DisponibleAsync"/> es falso y la corrida no se arma. (nuevo)
/// </summary>
public interface IUnidadesDeCobroPorReferencia
{
    /// <summary>¿Está encendido en la cooperativa actual el módulo que ofrece las unidades?</summary>
    Task<bool> DisponibleAsync(CancellationToken ct);

    /// <summary>Las unidades vigentes, una por unidad (un dueño con varias aparece varias veces), en orden de referencia.</summary>
    Task<IReadOnlyList<UnidadDeCobro>> VigentesAsync(CancellationToken ct);

    /// <summary>¿Sigue vigente la unidad con esa referencia y ese dueño? Se relee al ejecutar cada línea.</summary>
    Task<bool> SigueVigenteAsync(int personId, string referencia, CancellationToken ct);
}
