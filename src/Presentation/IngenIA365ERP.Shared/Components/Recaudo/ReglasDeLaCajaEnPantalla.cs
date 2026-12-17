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

/// <summary>Lo que se ofrece y lo que se revisa antes de cobrar. Las mismas reglas que valida el servidor, que es quien decide. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class ReglasDeLaCajaEnPantalla(EstadoDeLaCaja caja)
{
    public static readonly string[] ClasesPorDefecto = ["Aportes", "Creditos", "Ahorros", "Facturas", "Conceptos"];

    private readonly record struct Problema(string Texto, bool Bloquea);

    public ObligacionPagableDto? ObligacionDe(ItemPedidoRequest i) =>
        i.Target == 1 ? caja.LoQuePuedePagar?.Obligations?.Obligations.FirstOrDefault(o => o.ObligationPublicId == i.ProductPublicId) : null;

    public ConceptoVarioPagableDto? ConceptoDe(ItemPedidoRequest i) => caja.LoQuePuedePagar?.MiscConcepts.FirstOrDefault(k => k.MiscConceptPublicId == i.MiscConceptPublicId);

    /// <summary>
    /// Las modalidades que se ofrecen: las que admite la obligación y, si tiene algo exigible y la cooperativa así lo dice
    /// (<c>Caja.ConMoraSoloExigible</c>), sólo lo exigible, la cancelación y una cuota específica (para pagar una vencida). 2026-11-26 (pedido del dueño):
    /// lo que decide es lo vencido, y con <c>Caja.ConMoraPermiteAnticipar</c> se ofrecen todas: las que cubren primero lo exigible y la cuota específica
    /// detrás de «Lo exigible».
    /// </summary>
    public IReadOnlyList<int> ModalidadesPermitidas(ObligacionPagableDto? o)
    {
        // 2026-11-27 (feature 028, E2, T071): «todo menos la cuota enviada» sólo si la línea deja la cuota enviada y Cartera dio lo que cuesta.
        int[] orden = [2, 3, 1, CuotaEnviadaEnLaCaja.SalvoLaCuota, 5, 6, 4, 7];
        var admitidas = o?.AdmittedModalities is { Count: > 0 } a ? a : orden;
        var lista = orden.Where(admitidas.Contains).Where(m => m != CuotaEnviadaEnLaCaja.SalvoLaCuota || (o is not null && CuotaEnviadaEnLaCaja.OfreceDejarla(o)));
        if (o is { ConVencido: true } && (caja.LoQuePuedePagar?.OverdueOnlyDue ?? true) && caja.LoQuePuedePagar?.OverdueAllowsAdvance != true)
            lista = lista.Where(m => m is 1 or 2 or 6);
        return lista.ToList();
    }

    /// <summary>
    /// Sin nada exigible y con la regla de la cooperativa, la cuota del ciclo se paga completa: el mínimo es su valor menos lo que ya tenga
    /// anticipado (lo mismo que exige el servidor). 2026-11-26: «nada exigible» es nada vencido.
    /// </summary>
    private decimal? MinimoDe(ItemPedidoRequest i, ObligacionPagableDto o) =>
        !o.ConVencido && (caja.LoQuePuedePagar?.MinimumOneInstallment ?? true) && i.LoanModality == 3 && o.CycleInstallment - o.Advance > 0m
            ? o.CycleInstallment - o.Advance : null;

    /// <summary>La prelación por clase que configuró la cooperativa (vacía = libre).</summary>
    public IReadOnlyList<string> Prelacion => caja.LoQuePuedePagar?.PriorityClasses ?? [];

    public static string NombreDeClase(string clase) => clase switch
    {
        "Aportes" => "aportes", "Creditos" => "créditos", "Ahorros" => "ahorros", "Facturas" => "facturas", "Conceptos" => "conceptos", _ => clase,
    };

    public string ClaseDe(ItemPedidoRequest i) => i.Target switch
    {
        1 => "Creditos",
        2 => caja.LoQuePuedePagar?.Accounts?.Accounts.FirstOrDefault(c => c.AccountPublicId == i.ProductPublicId)?.Nature == 3 ? "Aportes" : "Ahorros",
        4 => "Facturas",
        5 => i.PendingTarget == 2 ? "Ahorros" : "Creditos",
        _ => "Conceptos",
    };

    /// <summary>Lo exigible de un ítem: lo causado y vencido de un crédito, las cuotas pendientes de una cuenta, el saldo de una factura.</summary>
    public decimal ExigibleDe(ItemPedidoRequest i) => i.Target switch
    {
        1 => ObligacionDe(i)?.DueToday ?? 0m,
        2 => (caja.LoQuePuedePagar?.DueInstallments?.Installments ?? []).Where(x => x.AccountPublicId == i.ProductPublicId).Sum(x => x.Pending),
        4 => caja.CuentasPorCobrar.FirstOrDefault(f => f.InvoiceNumber == i.CrossDocument)?.Pending ?? i.Amount,
        _ => 0m,
    };

    /// <summary>Lo que se propone para un ítem cuando sobra después de lo exigible: la cuota del ciclo, lo de cancelar la cuenta o el valor escrito.</summary>
    public decimal PropuestoDe(ItemPedidoRequest i) => i.Target switch
    {
        1 when ObligacionDe(i) is { } o => i.LoanModality switch
        {
            1 => o.PayoffAmount,
            2 => o.DueToday,
            // 2026-11-27 (feature 028, E2, T071): todo menos la cuota enviada.
            CuotaEnviadaEnLaCaja.SalvoLaCuota => o.PayoffExceptSentInstallmentAmount ?? i.Amount,
            _ => Math.Max(o.CycleInstallment, o.DueToday),
        },
        _ => Math.Max(i.Amount, ExigibleDe(i)),
    };

    /// <summary>
    /// Lo que se ve antes de cobrar: lo que el servidor va a rechazar (bloqueante) y lo que conviene revisar. Las mismas reglas que valida el servidor
    /// (<c>ReglasDeLaCaja</c>); el servidor sigue siendo quien decide.
    /// </summary>
    public List<string> Problemas(bool soloBloqueantes = false)
    {
        var lista = new List<string>();
        foreach (var i in caja.Items.Lista)
        {
            var rotulo = caja.Items.Rotulos.GetValueOrDefault(i.ItemId!.Value) ?? "Un ítem";
            foreach (var p in ProblemasDelItem(i, ObligacionDe(i)).Where(p => !soloBloqueantes || p.Bloquea)) lista.Add($"{rotulo}: {p.Texto}");
        }
        if (!soloBloqueantes && caja.Items.ValorRecibido is { } recibido && recibido > 0m && recibido < caja.Items.Total)
            lista.Add($"Lo que entrega ({caja.V(recibido)}) no alcanza para lo que va a pagar ({caja.V(caja.Items.Total)}): ajuste los valores o use «Repartir» (F6).");
        return lista;
    }

    public bool HayBloqueantes => caja.Items.Lista.Any(i => ProblemasDelItem(i, ObligacionDe(i)).Any(p => p.Bloquea));

    private IEnumerable<Problema> ProblemasDelItem(ItemPedidoRequest i, ObligacionPagableDto? o)
    {
        if (caja.Items.Rechazados.TryGetValue(i.ItemId!.Value, out var rechazo)) yield return new(rechazo, true);
        if (i.Amount <= 0m) { yield return new("escriba el valor que paga.", true); yield break; }
        if (i.Target == 1 && o is not null)
        {
            if (!ModalidadesPermitidas(o).Contains(i.LoanModality ?? 0))
                yield return new($"con {caja.V(o.DueToday)} exigible sólo se paga lo exigible, una cuota vencida o la cancelación.", true);
            if (MinimoDe(i, o) is { } minimo && i.Amount < minimo) yield return new($"sin nada exigible se paga al menos una cuota completa: {caja.V(minimo)}.", true);
            if (i.LoanModality == 5 && i.Choice is null) yield return new("el deudor tiene que elegir si el abono reduce el plazo o la cuota.", true);
            if (i.LoanModality == 6 && i.InstallmentNumber is null) yield return new("diga el número de la cuota.", true);
            if (i.LoanModality != 1 && o.PayoffAmount > 0m && i.Amount > o.PayoffAmount)
                yield return new($"paga más de lo que vale cancelar el crédito ({caja.V(o.PayoffAmount)}); lo que sobre queda a favor del deudor.", false);
            else if (i.LoanModality == 2 && o.DueToday > 0m && i.Amount < o.DueToday)
                yield return new($"paga menos de lo exigible ({caja.V(o.DueToday)}): el crédito sigue en mora por {caja.V(o.DueToday - i.Amount)}.", false);
        }
        if (caja.Operacion?.Items.FirstOrDefault(x => x.ItemId == i.ItemId) is { AdvanceWithoutPrincipal: true } && !i.AdvanceNoticeAccepted)
            yield return new("el anticipo no abona a capital: el deudor tiene que aceptarlo (marque la casilla).", true);
        if (i.Target == 3 && ConceptoDe(i) is { } k)
        {
            if (k.ThirdPartyMode == 3 && i.BeneficiaryPersonPublicId is null) yield return new("elija el tercero del concepto.", true);
            if ((k.RequiresCrossDocument && k.CrossDocumentMode != 3 || k.RequiresInvoice) && string.IsNullOrWhiteSpace(i.CrossDocument))
                yield return new("escriba el documento cruce.", true);
            if (k.MaxAmount is { } tope && i.Amount > tope) yield return new($"el concepto admite hasta {caja.V(tope)}.", true);
        }
        if (i.Target == 2 && i.InstallmentPublicIds is { Count: > 0 } marcadas)
        {
            var debe = (caja.LoQuePuedePagar?.DueInstallments?.Installments ?? []).Where(x => marcadas.Contains(x.InstallmentPublicId)).Sum(x => x.Pending);
            if (i.Amount < debe) yield return new($"las cuotas elegidas suman {caja.V(debe)}: paga menos que eso.", false);
        }
    }

    /// <summary>Los avisos de un ítem que se ven en su tarjeta (los mismos de «Antes de cobrar», sin el rótulo).</summary>
    public IEnumerable<string> AvisosDelItem(ItemPedidoRequest i, ObligacionPagableDto? o) =>
        ProblemasDelItem(i, o).Where(p => !caja.Items.Rechazados.ContainsKey(i.ItemId!.Value) || p.Texto != caja.Items.Rechazados[i.ItemId!.Value]).Select(p => p.Texto);

    /// <summary>Cómo queda el producto después de este pago, en una frase.</summary>
    public string? QuedaDespues(DesgloseDelPagoDto d)
    {
        if (d.AccountBalanceAfter is { } saldo) return $"Saldo de la cuenta después: {caja.V(saldo)}";
        if (d.PaidOff) return "Con este pago el crédito queda cancelado.";
        if (d.PayoffAfter is not { } cancelar) return null;
        var texto = $"Queda: para cancelar {caja.V(cancelar)}";
        texto += d.PastDueAfter is > 0m ? $" · vencido {caja.V(d.PastDueAfter.Value)}{(d.DaysPastDueAfter is > 0 ? $" ({d.DaysPastDueAfter} días de mora)" : "")}" : " · al día";
        if (d.NextDueDate is { } proxima) texto += $" · próxima cuota {(d.NextInstallment is { } v ? caja.V(v) + " " : "")}el {proxima:dd/MM/yyyy}";
        return texto;
    }
}
