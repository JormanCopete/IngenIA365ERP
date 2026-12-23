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

/// <summary>«Qué paga»: los ítems, lo que cambia el cajero en cada uno y su simulación con el módulo dueño. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class ItemsDeLaCaja(EstadoDeLaCaja caja, CajaClient cliente, INotificationService notification, Func<Func<Task>, Task> invocar, System.Action redibujar) : IDisposable
{
    private ClaveDeOperacion _claveDeItems = new(), _claveDePreseleccion = new();
    private CancellationTokenSource? _simulacion;
    /// <summary>Una sola simulación a la vez: dos PUT de la misma operación chocaban por concurrencia (500 en producción el 2026-11-17).</summary>
    private readonly SemaphoreSlim _cerrojoDeSimulacion = new(1, 1);

    public EstadoDeCarga Carga { get; } = new();
    public List<ItemPedidoRequest> Lista { get; } = [];
    public Dictionary<Guid, string> Rotulos { get; } = [];
    public Dictionary<Guid, string> Rechazados { get; } = [];
    /// <summary>2026-11-26 (pedido del dueño): los ítems a los que el cajero aplicó el descuento por pago anticipado en el detalle (puede quitarlo y volver a ponerlo).</summary>
    public HashSet<Guid> DescuentoOfrecido { get; } = [];
    public Dictionary<Guid, PersonSearchPicker.PersonSearchItem> Terceros { get; } = [];
    /// <summary>Lo que la persona entrega en total, para repartirlo (F6).</summary>
    public decimal? ValorRecibido { get; set; }

    /// <summary>La simulación que esperaba ya no sale.</summary>
    public void SoltarSimulacion() => _simulacion?.Cancel();

    public void Dispose() => _cerrojoDeSimulacion.Dispose();

    /// <summary>
    /// Lo que paga la persona: lo de los ítems menos el descuento por pago anticipado que asume la cooperativa (2026-11-26), según la última simulación.
    /// </summary>
    public decimal Total => Lista.Sum(i => i.Amount) - TotalDescuentos + TotalRedondeo;

    /// <summary>
    /// 2026-12-01 (pedido del dueño, <c>Caja.RedondeoAlPeso</c>): los centavos que la última simulación sumó a cada crédito para cobrarlo en pesos enteros. Sólo
    /// los de créditos que siguen en «Qué paga»; el servidor los recalcula en cada simulación.
    /// </summary>
    private decimal TotalRedondeo => (caja.Operacion?.Items ?? []).Where(x => x.IsRounding && Lista.Any(i => i.Target == 1 && i.ProductPublicId == x.ProductPublicId))
        .Sum(x => x.Amount);

    /// <summary>El redondeo del crédito de <paramref name="i"/>, sólo bajo su último ítem.</summary>
    public ItemDeCajaDto? RedondeoDe(ItemPedidoRequest i) =>
        i.Target == 1 && i.ProductPublicId is { } producto && Lista.LastOrDefault(x => x.Target == 1 && x.ProductPublicId == producto)?.ItemId == i.ItemId
            ? caja.Operacion?.Items.FirstOrDefault(x => x.IsRounding && x.ProductPublicId == producto)
            : null;

    /// <summary>2026-11-26 (pedido del dueño): el descuento por pago anticipado de los ítems que lo llevan, según la última simulación.</summary>
    public decimal TotalDescuentos => Lista.Where(i => i.ApplyAdvanceDiscount || i.DiscountOptionCode is not null).Sum(DescuentoDe);

    /// <summary>El descuento por pago anticipado o, feature 032, el de la opción del concepto vario, según la última simulación.</summary>
    private decimal DescuentoDe(ItemPedidoRequest i) =>
        i.ApplyAdvanceDiscount ? caja.Operacion?.Items.FirstOrDefault(x => x.ItemId == i.ItemId)?.AdvanceDiscount ?? 0m
        : i.DiscountOptionCode is not null ? caja.Operacion?.Items.FirstOrDefault(x => x.ItemId == i.ItemId)?.ConceptDiscount ?? 0m
        : 0m;

    // ------------------------------------------------------------------------------------- qué paga --
    public Guid Agregar(ItemPedidoRequest item, string rotulo)
    {
        var conId = item with { ItemId = Guid.NewGuid() };
        Lista.Add(conId);
        Rotulos[conId.ItemId!.Value] = rotulo;
        return conId.ItemId.Value;
    }

    public void AgregarPendiente(int modulo) =>
        Agregar(new ItemPedidoRequest(5, 0, PendingTarget: modulo), modulo == 1 ? "Pendiente de aplicar · crédito" : "Pendiente de aplicar · cuenta");

    /// <summary>
    /// 2026-11-16: con algo exigible y la regla de la cooperativa, entra lo exigible (modalidad «lo vencido»); sin nada exigible, la cuota del ciclo
    /// por su valor completo. 2026-11-26 (pedido del dueño): lo que decide es lo vencido; por período calendario, con sólo el interés ya causado del mes
    /// entra la cuota del período completa.
    /// </summary>
    public void AgregarCredito(ObligacionPagableDto o)
    {
        if (o.ConVencido && (caja.LoQuePuedePagar?.OverdueOnlyDue ?? true))
            Agregar(new ItemPedidoRequest(1, o.DueToday, o.ObligationPublicId, LoanModality: 2), $"Crédito {o.NumeroConReferencia}");
        else
            Agregar(new ItemPedidoRequest(1, o.CycleInstallment > 0 ? o.CycleInstallment : o.DueToday, o.ObligationPublicId, LoanModality: 3), $"Crédito {o.NumeroConReferencia}");
    }

    public void AgregarCuenta(CuentaPagableDto c)
    {
        var exigibles = (caja.LoQuePuedePagar?.DueInstallments?.Installments ?? []).Where(x => x.AccountPublicId == c.AccountPublicId).ToList();
        Agregar(new ItemPedidoRequest(2, exigibles.Sum(x => x.Pending), c.AccountPublicId, AccountModality: exigibles.Count > 0 ? 2 : 1,
            InstallmentPublicIds: exigibles.Select(x => x.InstallmentPublicId).ToList()), $"Cuenta {c.Number}");
    }

    public void AgregarCuentaPorCobrar(CuentaPorCobrarComercialDto f) =>
        Agregar(new ItemPedidoRequest(4, f.Pending, CrossDocument: f.InvoiceNumber, InvoicePublicId: f.AccountingDocumentPublicId), $"Factura {f.InvoiceNumber}");

    /// <summary>2026-11-16: con su valor sugerido y, si el concepto tiene tercero fijo, a nombre de ese tercero.</summary>
    /// <remarks>2026-11-23: el recaudo para terceros propone el documento cruce del período ({código}-{aaaamm}), el que se le liquida al tercero.</remarks>
    public void AgregarConcepto(ConceptoVarioPagableDto k) =>
        Agregar(new ItemPedidoRequest(3, k.SuggestedAmount ?? 0m, MiscConceptPublicId: k.MiscConceptPublicId,
            BeneficiaryPersonPublicId: k.ThirdPartyMode == 2 ? k.DefaultThirdPartyPublicId
                : k.ThirdPartyMode == 3 ? k.AllowedThirdParties?.FirstOrDefault(t => t.IsDefault)?.PersonPublicId : null,
            // 2026-12-01: el documento cruce del período cuando el concepto lo lleva así.
            // 2026-12-07: «por recibo» empieza vacío (lo completa el número del recibo).
            CrossDocument: k.CrossDocumentMode == 2 || k.CollectedForThirdParty && k.CrossDocumentMode == 0 ? $"{k.Code}-{EstadoDeLaCaja.Hoy:yyyyMM}" : null), $"Concepto {k.Code}{(k.IsAdvance ? " (anticipo)" : "")}");

    /// <summary>La versión vigente del ítem (la de la lista), para no pisar con un cambio lo que otro cambio ya hizo.</summary>
    private ItemPedidoRequest Vigente(ItemPedidoRequest i) => Lista.FirstOrDefault(x => x.ItemId == i.ItemId) ?? i;

    /// <summary>
    /// Cambia un ítem por su versión nueva, buscándolo por su identificador. 2026-11-17: antes se buscaba el registro mismo (IndexOf); si entre el
    /// render y el cambio otro paso lo había reemplazado (Repartir, F4, la simulación), no aparecía, el índice era -1 y la pantalla caía con «Ha
    /// ocurrido un error inesperado».
    /// </summary>
    private void Reemplazar(ItemPedidoRequest viejo, ItemPedidoRequest nuevo)
    {
        var indice = Lista.FindIndex(x => x.ItemId == viejo.ItemId);
        if (indice < 0) return;
        Lista[indice] = nuevo with { ItemId = viejo.ItemId };
        ProgramarSimulacion();
    }

    public void CambiarValor(ItemPedidoRequest i, decimal? valor) => Reemplazar(i, Vigente(i) with { Amount = valor ?? 0m });

    /// <summary>2026-11-16: al cambiar la modalidad se propone su valor (lo exigible, la cuota del ciclo, lo de cancelar).</summary>
    public void CambiarModalidad(ItemPedidoRequest viejo, string? valor)
    {
        var i = Lista.FirstOrDefault(x => x.ItemId == viejo.ItemId) ?? viejo;
        var modalidad = int.TryParse(valor, out var m) ? m : 3;
        var o = caja.Reglas.ObligacionDe(i);
        var propuesto = (modalidad, o) switch
        {
            (1, { } ob) => ob.PayoffAmount,
            (2, { } ob) => ob.DueToday,
            (3, { } ob) => ob.CycleInstallment,
            (8, { PayoffExceptSentInstallmentAmount: { } salvo }) => salvo,
            _ => i.Amount,
        };
        Reemplazar(i, i with { LoanModality = modalidad, Choice = null, Amount = propuesto, InstallmentNumber = modalidad == 6 ? i.InstallmentNumber : null });
    }

    /// <summary>2026-11-27 (feature 028, E2, T071): con «Preguntar», el cajero deja o incluye la cuota enviada (cambia la modalidad y el valor propuesto).</summary>
    public void DejarLaCuota(ItemPedidoRequest viejo, bool dejarla)
    {
        var i = Lista.FirstOrDefault(x => x.ItemId == viejo.ItemId) ?? viejo;
        if (caja.Reglas.ObligacionDe(i) is not { } o) return;
        var (modalidad, valor) = CuotaEnviadaEnLaCaja.AlDejarla(o, dejarla);
        Reemplazar(i, i with { LoanModality = modalidad, Choice = null, Amount = valor, InstallmentNumber = null });
    }

    public void CambiarCuota(ItemPedidoRequest i, string? valor) => Reemplazar(i, Vigente(i) with { InstallmentNumber = int.TryParse(valor, out var n) && n > 0 ? n : null });

    public void CambiarCruce(ItemPedidoRequest i, string? valor) => Reemplazar(i, Vigente(i) with { CrossDocument = string.IsNullOrWhiteSpace(valor) ? null : valor.Trim() });

    /// <summary>2026-12-01: el tercero elegido de la lista de terceros permitidos del concepto.</summary>
    public void CambiarTerceroPermitido(ItemPedidoRequest i, string? valor) =>
        Reemplazar(i, Vigente(i) with { BeneficiaryPersonPublicId = Guid.TryParse(valor, out var g) ? g : null });

    public PersonSearchPicker.PersonSearchItem? TerceroDe(ItemPedidoRequest i) => i.ItemId is { } id ? Terceros.GetValueOrDefault(id) : null;

    public void CambiarTercero(ItemPedidoRequest i, PersonSearchPicker.PersonSearchItem? tercero)
    {
        if (i.ItemId is { } id) { if (tercero is null) Terceros.Remove(id); else Terceros[id] = tercero; }
        Reemplazar(i, Vigente(i) with { BeneficiaryPersonPublicId = tercero?.PublicId });
    }

    public void CambiarEleccion(ItemPedidoRequest i, string? valor) => Reemplazar(i, Vigente(i) with { Choice = int.TryParse(valor, out var c) ? c : null });

    public void AceptarAviso(ItemPedidoRequest i, bool acepta) => Reemplazar(i, Vigente(i) with { AdvanceNoticeAccepted = acepta });

    /// <summary>Feature 032 (2026-12-03): elige o quita la opción de descuento del concepto vario.</summary>
    public void CambiarOpcionDeDescuento(ItemPedidoRequest i, string? codigo) =>
        Reemplazar(i, Vigente(i) with { DiscountOptionCode = string.IsNullOrWhiteSpace(codigo) ? null : codigo });

    /// <summary>2026-11-26: quita o vuelve a pedir el descuento por pago anticipado de una cuota anticipada.</summary>
    public void CambiarDescuento(ItemPedidoRequest i, bool aplica) => Reemplazar(i, Vigente(i) with { ApplyAdvanceDiscount = aplica });

    public void Quitar(ItemPedidoRequest i)
    {
        Lista.RemoveAll(x => x.ItemId == i.ItemId);
        Rechazados.Remove(i.ItemId!.Value);
        ProgramarSimulacion();
    }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): quita de una vez todo lo de «Qué paga» y conserva a la persona y lo que puede pagar (Ctrl+Supr). Los medios
    /// ya registrados quedan, como al quitar un ítem.
    /// </summary>
    public void QuitarTodo()
    {
        if (Lista.Count == 0 || caja.Recibo is not null || caja.Cobro.Procesando.Activa) return;
        var cuantos = Lista.Count;
        Lista.Clear();
        Rotulos.Clear();
        Rechazados.Clear();
        Terceros.Clear();
        ValorRecibido = null;
        ProgramarSimulacion();
        _ = notification.InfoAsync(cuantos == 1 ? "Se quitó el ítem de «Qué paga»." : $"Se quitaron los {cuantos} ítems de «Qué paga».");
    }

    /// <summary>
    /// F6: reparte lo que entrega la persona entre lo que va a pagar. Primero lo exigible de cada ítem, en el orden de la prelación de la cooperativa
    /// (o el de la lista si no hay); después, si sobra, hasta lo propuesto de cada uno en el mismo orden. Lo que todavía sobre queda «por repartir»:
    /// el cajero lo escribe en el producto que la persona quiera abonar.
    /// </summary>
    public void Repartir()
    {
        if (ValorRecibido is not > 0m || Lista.Count == 0) return;
        var orden = caja.Reglas.Prelacion.Count > 0 ? caja.Reglas.Prelacion : ReglasDeLaCajaEnPantalla.ClasesPorDefecto;
        var items = Lista.Select((x, i) => (Item: x, Indice: i))
            .OrderBy(t => Array.IndexOf([.. orden], caja.Reglas.ClaseDe(t.Item)) is var k && k < 0 ? int.MaxValue : k).ThenBy(t => t.Indice).ToList();
        var resto = ValorRecibido.Value;
        var asignado = items.ToDictionary(t => t.Indice, _ => 0m);
        foreach (var pasada in new Func<ItemPedidoRequest, decimal>[] { caja.Reglas.ExigibleDe, caja.Reglas.PropuestoDe })
            foreach (var (item, indice) in items)
            {
                if (resto <= 0m) break;
                var tope = Math.Max(0m, pasada(item) - asignado[indice]);
                var parte = Math.Min(resto, tope);
                asignado[indice] += parte;
                resto -= parte;
            }
        for (var i = 0; i < Lista.Count; i++) Lista[i] = Lista[i] with { Amount = asignado[i] };
        Lista.RemoveAll(x => x.Amount <= 0m && x.Target != 3);
        ProgramarSimulacion();
    }

    /// <summary>
    /// Las cuotas que el asociado quiere anticipar: un ítem «cuota específica» por cada una, con su valor completo. 2026-11-26 (pedido del dueño): con cuotas
    /// vencidas (y la cooperativa que lo permite), antes va «Lo exigible» por todo lo exigible, así el recibo cubre primero lo vencido; y lo que de una cuota
    /// del período en curso ya pagó lo exigible (su interés causado) no se vuelve a anticipar.
    /// </summary>
    public void AnticiparCuotas(AnticipoElegido elegido)
    {
        if (caja.Pagables.DetalleDe is not { } obligacion) return;
        var cuotas = elegido.Cuotas;
        var numero = caja.Pagables.NumeroDelDetalle ?? "";
        // 2026-12-03 (pedido del dueño): sólo algunas cuotas vencidas, sin anticipar: «Lo exigible» por lo que deben esas cuotas.
        if (elegido.Cuotas.Count == 0 && elegido.Vencido is { } parcial && parcial > 0m)
        {
            var actual = Lista.FirstOrDefault(x => x.Target == 1 && x.ProductPublicId == obligacion && x.LoanModality == 2);
            if (actual is null) Agregar(new ItemPedidoRequest(1, parcial, obligacion, LoanModality: 2), $"Crédito {numero} · lo exigible");
            else Reemplazar(actual, actual with { Amount = parcial });
            caja.Pagables.DetalleDe = null;
            ProgramarSimulacion();
            return;
        }
        var conVencido = caja.LoQuePuedePagar?.Obligations?.Obligations.FirstOrDefault(o => o.ObligationPublicId == obligacion) is { ConVencido: true } ob ? ob : null;
        // Lo que ya está en «Qué paga» de este crédito y cubre primero lo exigible (todo menos la cuota específica): si alcanza para lo vencido, no se agrega nada.
        var yaCubre = Lista.Where(x => x.Target == 1 && x.ProductPublicId == obligacion && x.LoanModality is not (null or 6)).Sum(x => x.Amount);
        if (conVencido is not null && yaCubre < conVencido.Vencido)
        {
            var exigible = Lista.FirstOrDefault(x => x.Target == 1 && x.ProductPublicId == obligacion && x.LoanModality == 2);
            if (exigible is null)
                Agregar(new ItemPedidoRequest(1, conVencido.DueToday, obligacion, LoanModality: 2), $"Crédito {numero} · lo exigible");
            else if (exigible.Amount < conVencido.DueToday)
                Reemplazar(exigible, exigible with { Amount = conVencido.DueToday });
        }
        foreach (var q in cuotas)
        {
            Lista.RemoveAll(x => x.Target == 1 && x.ProductPublicId == obligacion && x.LoanModality == 6 && x.InstallmentNumber == q.Number);
            var valor = conVencido is null ? q.ValueToAnticipate : Math.Max(0m, q.ValueToAnticipate - q.DueInPeriod);
            // 2026-11-26 (pedido del dueño): el descuento por pago anticipado, si el cajero lo aplicó y la cuota lo admite (el servidor lo calcula y lo decide).
            var conDescuento = elegido.ConDescuento && q.AdmiteDescuentoPorAnticipo;
            if (valor <= 0m) continue;
            var id = Agregar(new ItemPedidoRequest(1, valor, obligacion, LoanModality: 6, InstallmentNumber: q.Number, ApplyAdvanceDiscount: conDescuento),
                $"Crédito {numero} · cuota {q.Number}");
            if (conDescuento) DescuentoOfrecido.Add(id);
        }
        caja.Pagables.DetalleDe = null;
        ProgramarSimulacion();
    }

    /// <summary>
    /// F7, 2026-11-18 (pedido del dueño): todo lo que la persona debe, sin elegirlo uno a uno. Cada crédito por su valor de cancelación (modalidad
    /// «cancelación»), las cuotas pendientes de sus cuentas y el saldo de sus facturas. Los conceptos varios y las consignaciones libres no entran: no
    /// son una deuda. Reemplaza lo que hubiera en «Qué paga».
    /// </summary>
    public void TodoParaCancelar()
    {
        if (caja.LoQuePuedePagar is null || caja.Recibo is not null) return;
        Lista.Clear();
        Rotulos.Clear();
        Rechazados.Clear();
        // 2026-11-27 (feature 028, E2, T071): con la cuota del período ya en su canal y la línea en «Excluir», todo menos esa cuota; el aviso va en el ítem.
        foreach (var o in caja.Pagables.CreditosParaCancelar)
        {
            var (modalidad, valor) = CuotaEnviadaEnLaCaja.ParaCancelar(o);
            Agregar(new ItemPedidoRequest(1, valor, o.ObligationPublicId, LoanModality: modalidad), $"Crédito {o.NumeroConReferencia}");
        }
        foreach (var c in caja.LoQuePuedePagar.Accounts?.Accounts ?? [])
            if (c.AcceptsDeposits && (caja.LoQuePuedePagar.DueInstallments?.Installments ?? []).Any(x => x.AccountPublicId == c.AccountPublicId && x.Pending > 0m))
                AgregarCuenta(c);
        foreach (var f in caja.CuentasPorCobrar.Where(f => f.Pending > 0m)) AgregarCuentaPorCobrar(f);
        ProgramarSimulacion();
    }

    /// <summary>Q12: la simulación se actualiza sola, 400 ms después del último cambio; un cambio nuevo cancela la anterior.</summary>
    public void ProgramarSimulacion()
    {
        caja.Cobro.Pagos.CambiarAPagar(Total);
        _simulacion?.Cancel();
        _simulacion = new CancellationTokenSource();
        var token = _simulacion.Token;
        _ = invocar(async () =>
        {
            try
            {
                await Task.Delay(400, token);
                if (Lista.Count == 0) { redibujar(); return; }
                await SimularAsync();
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                // 2026-11-17: un fallo de la simulación en segundo plano se avisa; antes quedaba suelto.
                await notification.ErrorAsync($"No se pudo simular ({ex.Message}).");
            }
            redibujar();
        });
    }

    public async Task<bool> SimularAsync()
    {
        using var carga = Carga.Iniciar();
        await _cerrojoDeSimulacion.WaitAsync();
        try { return await SimularSinCerrojoAsync(); }
        finally { _cerrojoDeSimulacion.Release(); }
    }

    private async Task<bool> SimularSinCerrojoAsync()
    {
        if (!await caja.AsegurarOperacionAsync()) return false;
        Rechazados.Clear();
        // 2026-11-16: un concepto recién agregado sin valor todavía no se manda (el servidor rechaza un ítem en cero y con él toda la lista).
        var r = await cliente.ItemsAsync(caja.Operacion!.PublicId, Lista.Where(i => i.Amount > 0m).ToList(), _claveDeItems);
        _claveDeItems = new ClaveDeOperacion();
        if (!r.IsSuccess)
        {
            if (r.ErrorCode == "Receipts.Receipt.ItemRejected")
                foreach (var x in r.Dato<List<RechazoDeItem>>("items") ?? []) Rechazados[x.ItemId] = x.Message;
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo simular.");
            return false;
        }
        caja.Operacion = r.Value;
        caja.Cobro.PideDeclaracion = caja.Operacion!.Items.Any(x => x.RequiresSourceOfFunds) && !caja.Operacion.SourceOfFundsDeclared;
        // 2026-11-27 (pedido del dueño): el descuento por pago anticipado lo trae la simulación; sin esto el cobro se quedaba con el total sin
        // descuento que se fijó antes de simular, y el diálogo de medios pedía la cuota completa.
        caja.Cobro.Pagos.CambiarAPagar(Total);
        return true;
    }

    public async Task PreseleccionarAsync()
    {
        using var carga = Carga.Iniciar();
        await _cerrojoDeSimulacion.WaitAsync();
        try { await PreseleccionarSinCerrojoAsync(); }
        finally { _cerrojoDeSimulacion.Release(); }
    }

    private async Task PreseleccionarSinCerrojoAsync()
    {
        if (!await caja.AsegurarOperacionAsync()) return;
        Rechazados.Clear();
        var r = await cliente.PreseleccionarAsync(caja.Operacion!.PublicId, caja.ComoCodeudor, _claveDePreseleccion);
        _claveDePreseleccion = new ClaveDeOperacion();
        if (!r.IsSuccess)
        {
            if (r.ErrorCode == "Receipts.Receipt.ItemRejected")
                foreach (var x in r.Dato<List<RechazoDeItem>>("items") ?? []) Rechazados[x.ItemId] = x.Message;
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo preseleccionar lo exigible.");
            return;
        }
        caja.Operacion = r.Value;
        Lista.Clear();
        foreach (var i in caja.Operacion!.Items.Where(x => !x.IsRounding))
        {
            Lista.Add(new ItemPedidoRequest(i.Target, i.Amount, i.ProductPublicId, i.BeneficiaryPersonPublicId, i.LoanModality, i.AccountModality, i.Choice,
                i.InstallmentNumber, i.InstallmentPublicIds, i.AdvanceNoticeAccepted, i.MiscConceptPublicId, i.CrossDocument, i.InvoicePublicId, i.ItemId,
                i.PendingTarget, i.LoadObligationPublicId, i.ProductReference, ApplyAdvanceDiscount: i.AdvanceDiscount > 0m,
                DiscountOptionCode: i.ConceptDiscount > 0m ? i.ConceptDiscountOptionCode : null));
            if (!Rotulos.ContainsKey(i.ItemId)) Rotulos[i.ItemId] = $"{CajaClient.Destino(i.Target)} {i.ProductNumber}";
        }
        caja.Cobro.Pagos.CambiarAPagar(Total);
        caja.Cobro.PideDeclaracion = caja.Operacion.Items.Any(x => x.RequiresSourceOfFunds) && !caja.Operacion.SourceOfFundsDeclared;
    }
}
