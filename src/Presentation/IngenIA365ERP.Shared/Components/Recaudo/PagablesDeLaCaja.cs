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

/// <summary>
/// Una fila de «lo que puede pagar»: crédito, cuenta, pendiente, factura o concepto, con lo que agrega. 2026-11-16: su grupo (Cartera, aportes y
/// ahorros, Contabilidad y Comercial, conceptos) y, si es un crédito, la obligación para verla por dentro.
/// </summary>
public sealed record PagableEnLaCaja(string Grupo, string Rotulo, string? Detalle, decimal? Valor, string? Bloqueo, System.Action Agregar,
    Guid? Obligacion = null, string? Numero = null, CuentaPagableDto? Cuenta = null);

/// <summary>Lo que la persona puede pagar: la lista que se recorre con ↑ ↓ y la obligación que se ve por dentro. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class PagablesDeLaCaja(EstadoDeLaCaja caja, INotificationService notification)
{
    private const string GrupoCartera = "Cartera · créditos", GrupoCuentas = "Aportes y ahorros", GrupoContabilidad = "Contabilidad y Comercial · facturas",
        GrupoConceptos = "Conceptos varios";
    private static readonly string[] OrdenDeGrupos = [GrupoCartera, GrupoCuentas, GrupoContabilidad, GrupoConceptos];

    public List<PagableEnLaCaja> Filas { get; set; } = [];
    public int Marcado { get; private set; }
    /// <summary>La obligación que se ve por dentro (F3).</summary>
    public Guid? DetalleDe { get; set; }
    public string? NumeroDelDetalle { get; private set; }

    /// <summary>La persona tiene algo exigible: cuotas causadas o vencidas de créditos o cuotas pendientes de sus cuentas.</summary>
    public bool TieneExigible => caja.LoQuePuedePagar is { } p
        // 2026-11-16 (feature 024, fase 4): la cuota reconocida al inicio del ciclo es exigible del período.
        && ((p.Obligations?.Obligations ?? []).Any(o => (o.DueToday > 0m || o.CuotaReconocida) && o.BlockReasons.Count == 0)
            || (p.DueInstallments?.Installments ?? []).Any(x => x.Pending > 0m));

    /// <summary>2026-11-18 (pedido del dueño): los créditos que se pueden cancelar hoy (sin bloqueo, con saldo y con la cancelación entre sus modalidades).</summary>
    public IEnumerable<ObligacionPagableDto> CreditosParaCancelar =>
        (caja.LoQuePuedePagar?.Obligations?.Obligations ?? []).Where(o => o.BlockReasons.Count == 0 && o.PayoffAmount > 0m
            && (o.AdmittedModalities is not { Count: > 0 } m || m.Contains(1)));

    public bool TieneParaCancelar => caja.LoQuePuedePagar is { } p
        && (CreditosParaCancelar.Any() || (p.DueInstallments?.Installments ?? []).Any(x => x.Pending > 0m) || caja.CuentasPorCobrar.Any(f => f.Pending > 0m));

    /// <summary>1 = Cartera, 2 = Captaciones: el módulo no está activado (estado 1) y, en cuentas, la persona está en la carga.</summary>
    private bool PuedeDejarPendiente(int modulo) => caja.LoQuePuedePagar is not null && modulo switch
    {
        1 => caja.LoQuePuedePagar.Obligations?.LendingStatus == 1,
        _ => (caja.LoQuePuedePagar.DueInstallments?.DepositsStatus == 1 || caja.LoQuePuedePagar.DueInstallments?.ContributionsStatus == 1)
             && (caja.LoQuePuedePagar.DueInstallments?.MigratedNotActivated ?? []).Contains(caja.LoQuePuedePagar.PersonPublicId),
    };

    public void Armar()
    {
        var lista = new List<PagableEnLaCaja>();
        if (caja.LoQuePuedePagar is { } p)
        {
            foreach (var o in p.Obligations?.Obligations ?? [])
            {
                var obligacion = o;
                lista.Add(new PagableEnLaCaja(GrupoCartera, $"{o.NumeroConReferencia} · {o.CreditLineName}{(o.Role == 2 ? " (codeudor)" : "")}",
                    $"exigible {caja.V(o.DueToday)} · cuota {caja.V(o.CycleInstallment)}{(o.CuotaReconocida ? " (reconocida: se paga completa)" : "")} · vencido {caja.V(o.PastDue)} · para cancelar {caja.V(o.PayoffAmount)}{(o.DaysPastDue > 0 ? $" · {o.DaysPastDue} días de mora" : "")}{(o.SentInstallment is { } enviada ? $" · {(enviada.InstallmentNumber is { } n ? $"cuota {n}" : "cuota del período")} enviada a {(enviada.EnNominaPropia ? "la nómina" : "la pagaduría")}" : "")}",
                    o.DueToday > 0 ? o.DueToday : o.CycleInstallment, o.BlockReasons.Count > 0 ? string.Join(", ", o.BlockReasons.Select(Bloqueo)) : null,
                    () => caja.Items.AgregarCredito(obligacion), o.ObligationPublicId, o.NumeroConReferencia));
            }
            foreach (var c in p.Accounts?.Accounts ?? [])
            {
                var cuenta = c;
                var cuotas = (p.DueInstallments?.Installments ?? []).Where(x => x.AccountPublicId == c.AccountPublicId).ToList();
                lista.Add(new PagableEnLaCaja(GrupoCuentas, $"{c.Number} · {c.LineName}",
                    CuotasDeCuentaEnCaja.Detalle(cuotas, EstadoDeLaCaja.Hoy, caja.V),
                    cuotas.Sum(x => x.Pending), c.AcceptsDeposits ? null : "no recibe consignaciones", () => caja.Items.AgregarCuenta(cuenta), Cuenta: cuenta));
            }
            if (PuedeDejarPendiente(1)) lista.Add(new PagableEnLaCaja(GrupoCartera, "Crédito de la carga (Cartera sin activar)", "Queda pendiente de aplicar el día de la activación.", null, null, () => caja.Items.AgregarPendiente(1)));
            if (PuedeDejarPendiente(2)) lista.Add(new PagableEnLaCaja(GrupoCuentas, "Cuenta de la carga (Captaciones sin activar)", "Queda pendiente de aplicar el día de la activación.", null, null, () => caja.Items.AgregarPendiente(2)));
            // R1 (T0398; FR-049): las facturas comerciales con saldo, con tercero y factura de cruce; nunca como concepto vario.
            foreach (var f in caja.CuentasPorCobrar)
            {
                var factura = f;
                lista.Add(new PagableEnLaCaja(GrupoContabilidad, $"Factura {f.InvoiceNumber}", f.Date.ToString("dd/MM/yyyy"), f.Pending, null, () => caja.Items.AgregarCuentaPorCobrar(factura)));
            }
            foreach (var k in p.MiscConcepts)
            {
                var concepto = k;
                lista.Add(new PagableEnLaCaja(GrupoConceptos, $"Concepto {k.Code} · {k.Name}",
                    k.ThirdPartyMode == 2 && k.DefaultThirdPartyName is { } tercero ? $"a nombre de {tercero}" : null, k.SuggestedAmount, null, () => caja.Items.AgregarConcepto(concepto)));
            }
        }
        // Ordenados por grupo, para que cada grupo salga junto bajo su título; dentro del grupo, como vinieron.
        Filas = lista.Select((x, i) => (x, i)).OrderBy(t => Array.IndexOf(OrdenDeGrupos, t.x.Grupo)).ThenBy(t => t.i).Select(t => t.x).ToList();
        Marcado = 0;
    }

    private static string Bloqueo(string codigo) => codigo switch
    {
        "WrittenOff" => "castigado",
        "Insolvency" => "en proceso de insolvencia",
        _ => codigo,
    };

    public async Task AlPulsarAsync(KeyboardEventArgs e)
    {
        if (Filas.Count == 0) return;
        switch (e.Key)
        {
            case "ArrowDown": Marcado = Math.Min(Marcado + 1, Filas.Count - 1); await caja.Equipo.MostrarMarcadoAsync(); break;
            case "ArrowUp": Marcado = Math.Max(Marcado - 1, 0); await caja.Equipo.MostrarMarcadoAsync(); break;
            case " " or "Enter": Agregar(Marcado); break;
        }
    }

    public void Agregar(int indice)
    {
        if (indice < 0 || indice >= Filas.Count) return;
        Marcado = indice;
        var x = Filas[indice];
        if (x.Bloqueo is not null) { _ = notification.WarningAsync($"No se puede pagar: {x.Bloqueo}."); return; }
        // 2026-11-23: el mismo crédito o la misma cuenta no entra dos veces; su valor se cambia en «Qué paga».
        if (EstaEnQuePaga(x)) { _ = notification.WarningAsync($"{x.Rotulo} ya está en «Qué paga»: cambie ahí su valor o su modalidad."); return; }
        x.Agregar();
        caja.Items.ProgramarSimulacion();
    }

    /// <summary>La fila de «lo que puede pagar» ya está en «Qué paga».</summary>
    public bool EstaEnQuePaga(PagableEnLaCaja x) =>
        (x.Obligacion is { } o && caja.Items.Lista.Any(i => i.Target == 1 && i.ProductPublicId == o))
        || (x.Cuenta is { } c && caja.Items.Lista.Any(i => i.Target == 2 && i.ProductPublicId == c.AccountPublicId));

    public void VerDetalle(Guid obligacion, string? numero)
    {
        DetalleDe = obligacion;
        NumeroDelDetalle = numero;
    }

    public void VerDetalleDelMarcado()
    {
        if (Marcado >= 0 && Marcado < Filas.Count && Filas[Marcado].Obligacion is { } ob) { VerDetalle(ob, Filas[Marcado].Numero); return; }
        if (Marcado >= 0 && Marcado < Filas.Count && Filas[Marcado].Cuenta is { } cuenta && caja.Cuotas.DeLaCuenta(cuenta).Count > 0) { caja.Cuotas.Ver(cuenta); return; }
        if (caja.Items.Lista.Select(caja.Reglas.ObligacionDe).FirstOrDefault(o => o is not null) is { } enQuePaga) VerDetalle(enQuePaga.ObligationPublicId, enQuePaga.Number);
    }
}
