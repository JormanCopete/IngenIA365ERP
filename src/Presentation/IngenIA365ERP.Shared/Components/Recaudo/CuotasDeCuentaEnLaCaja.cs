using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Pagos;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Layout;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>2026-11-17 (pedido del dueño): las cuotas pendientes de una cuenta de aportes o ahorro y cuáles se pagan. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class CuotasDeCuentaEnLaCaja(EstadoDeLaCaja caja)
{
    public CuentaPagableDto? De { get; set; }
    public HashSet<Guid> Marcadas { get; } = [];

    public List<ExigiblePagableDto> DeLaCuenta(CuentaPagableDto c) =>
        [.. (caja.LoQuePuedePagar?.DueInstallments?.Installments ?? []).Where(x => x.AccountPublicId == c.AccountPublicId && x.Pending > 0m).OrderBy(x => x.DueDate)];

    public void Ver(CuentaPagableDto c)
    {
        De = c;
        Marcadas.Clear();
        // Lo que ya está en «Qué paga» de esa cuenta sale marcado; si no hay nada, todas.
        var enQuePaga = caja.Items.Lista.FirstOrDefault(i => i.Target == 2 && i.ProductPublicId == c.AccountPublicId);
        foreach (var q in DeLaCuenta(c).Where(q => enQuePaga?.InstallmentPublicIds is not { Count: > 0 } ids || ids.Contains(q.InstallmentPublicId)))
            Marcadas.Add(q.InstallmentPublicId);
    }

    /// <summary>Las cuotas se pagan en orden: marcar una marca las anteriores; desmarcarla desmarca las posteriores.</summary>
    public void Marcar(Guid cuota, bool marcar)
    {
        if (De is not { } c) return;
        var cuotas = DeLaCuenta(c);
        var indice = cuotas.FindIndex(q => q.InstallmentPublicId == cuota);
        if (indice < 0) return;
        for (var k = 0; k < cuotas.Count; k++)
        {
            if (marcar && k <= indice) Marcadas.Add(cuotas[k].InstallmentPublicId);
            if (!marcar && k >= indice) Marcadas.Remove(cuotas[k].InstallmentPublicId);
        }
    }

    public void Agregar()
    {
        if (De is not { } c) return;
        var marcadas = DeLaCuenta(c).Where(q => Marcadas.Contains(q.InstallmentPublicId)).ToList();
        if (marcadas.Count == 0) return;
        caja.Items.Lista.RemoveAll(i => i.Target == 2 && i.ProductPublicId == c.AccountPublicId);
        // Por cuotas (modalidad 2): la cuenta las recibe de la más antigua a la más nueva, y como se marcan en ese orden, el valor de las marcadas cubre
        // exactamente esas.
        caja.Items.Agregar(new ItemPedidoRequest(2, marcadas.Sum(q => q.Pending), c.AccountPublicId, AccountModality: 2,
            InstallmentPublicIds: marcadas.Select(q => q.InstallmentPublicId).ToList()), $"Cuenta {c.Number} · {string.Join(", ", marcadas.Select(q => q.Period))}");
        De = null;
        caja.Items.ProgramarSimulacion();
    }
}
