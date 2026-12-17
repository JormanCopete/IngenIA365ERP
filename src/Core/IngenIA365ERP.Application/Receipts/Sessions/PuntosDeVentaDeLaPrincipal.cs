using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-03 (pedido del dueño): en «Mi caja» de la caja principal, los puntos de venta abiertos de la oficina, en vivo: quién atiende, desde cuándo, lo
// vendido por medio, el efectivo en su caja y lo que ya retiró; y, por cada uno, lo que retiró y la principal todavía no recibe. Tarjetas y transferencias
// sólo se ven. (nuevo)

/// <summary>Un punto de venta abierto visto desde la caja principal, con lo que ya retiró y falta recibir. (nuevo)</summary>
public sealed record PuntoDeVentaEnLaPrincipalDto(PuntoDeVentaAbiertoDto Point, decimal PendingToReceive);

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/points-of-sale</c>: los puntos de venta abiertos de la oficina. <see cref="Applies"/> es falso si la sesión no es de la
/// caja principal de la oficina (no se muestra el panel). (nuevo)
/// </summary>
public sealed record PuntosDeVentaAbiertosDto(bool Applies, IReadOnlyList<PuntoDeVentaEnLaPrincipalDto> Points, DateTime AsOf);

public sealed record ListOpenPointsOfSaleQuery(Guid SessionPublicId) : IRequest<Result<PuntosDeVentaAbiertosDto>>;

public sealed class ListOpenPointsOfSaleQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance, ISender sender, ParametrosDeCaja parametros,
    IDateTimeService reloj) : IRequestHandler<ListOpenPointsOfSaleQuery, Result<PuntosDeVentaAbiertosDto>>
{
    public async Task<Result<PuntosDeVentaAbiertosDto>> Handle(ListOpenPointsOfSaleQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<PuntosDeVentaAbiertosDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var boveda = await db.Vaults.AsNoTracking().FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is not { Mode: VaultMode.MainCashBox } || boveda.MainCashBoxId != sesion.CashBoxId)
            return Result.Success(new PuntosDeVentaAbiertosDto(false, [], reloj.UtcNow));

        var abiertos = await sender.Send(new ListOpenPosSessionsOfBranchQuery(oficina), ct);
        if (abiertos.IsFailure) return Result.Failure<PuntosDeVentaAbiertosDto>(abiertos.Error);
        var pendientes = sesion.Status is CashSessionState.Open or CashSessionState.ForgottenOpen
            ? await EntregasDelPuntoDeVenta.PendientesAsync(db, sender, parametros, sesion, null, ct)
            : [];
        var porCaja = pendientes.GroupBy(p => p.CashRegisterCode).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        return Result.Success(new PuntosDeVentaAbiertosDto(true,
            abiertos.Value.Select(p => new PuntoDeVentaEnLaPrincipalDto(p, porCaja.GetValueOrDefault(p.CashRegisterCode))).ToList(), reloj.UtcNow));
    }
}
