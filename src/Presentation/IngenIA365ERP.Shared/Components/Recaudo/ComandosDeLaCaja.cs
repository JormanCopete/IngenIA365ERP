using IngenIA365ERP.Shared.Services.Teclado;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>La tabla única de comandos de la caja: la despachan teclado.js y los botones de la barra. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public static class ComandosDeLaCaja
{
    public static TablaDeComandos Para(EstadoDeLaCaja caja) => new(
    [
        new("F2", "buscar persona", caja.EnfocarBuscadorAsync),
        new("F3", "ver por dentro", () => { caja.Pagables.VerDetalleDelMarcado(); return Task.CompletedTask; }, () => caja.LoQuePuedePagar is not null,
            PorQueNo: () => "Busque primero a la persona."),
        new("F4", "lo exigible", caja.Items.PreseleccionarAsync, () => caja.LoQuePuedePagar is not null && caja.Recibo is null && caja.Pagables.TieneExigible && !caja.Cobro.Procesando.Activa,
            PorQueNo: () => caja.LoQuePuedePagar is null ? "Busque primero a la persona." : "La persona no tiene nada exigible."),
        new("F7", "todo para cancelar", () => { caja.Items.TodoParaCancelar(); return Task.CompletedTask; }, () => caja.LoQuePuedePagar is not null && caja.Recibo is null && caja.Pagables.TieneParaCancelar,
            PorQueNo: () => caja.LoQuePuedePagar is null ? "Busque primero a la persona." : "La persona no tiene nada que cancelar."),
        new("F6", "repartir", () => { caja.Items.Repartir(); return Task.CompletedTask; }, () => caja.Items.Lista.Count > 0 && caja.Recibo is null && caja.Items.ValorRecibido is > 0m,
            PorQueNo: () => caja.Items.Lista.Count == 0 ? "Elija primero lo que se va a pagar." : "Escriba el valor que entrega la persona."),
        // 2026-12-20 (pedido del dueño): las observaciones del recibo, que se imprimen al final.
        new("F8", "observaciones", () => { caja.AbrirObservaciones(); return Task.CompletedTask; }, () => caja.PuedeAnotar, PorQueNo: () => caja.PorQueNoAnotar),
        new("F10", "cobrar", caja.Cobro.CobrarAsync, () => caja.Recibo is null && caja.Items.Lista.Count > 0 && !caja.Cobro.Procesando.Activa,
            PorQueNo: () => caja.Recibo is not null || caja.Cobro.Procesando.Activa ? null : "Elija primero lo que se va a pagar."),
        new("Ctrl+Delete", "quitar todo", () => { caja.Items.QuitarTodo(); return Task.CompletedTask; }, () => caja.Recibo is null && caja.Items.Lista.Count > 0 && !caja.Cobro.Procesando.Activa,
            PorQueNo: () => caja.Recibo is not null ? null : "No hay nada en «Qué paga»."),
        new("Ctrl+Alt+X", "cancelar", () => { caja.PedirCancelar(); return Task.CompletedTask; }, () => caja.Recibo is null && (caja.Items.Lista.Count > 0 || caja.Operacion is not null)),
        new("Ctrl+P", "tirilla", () => caja.Entrega.ImprimirAsync(false), () => caja.Recibo is not null, PorQueNo: () => "Primero confirme el recibo."),
        new("Ctrl+Shift+P", "carta", () => caja.Entrega.ImprimirAsync(true), () => caja.Recibo is not null, PorQueNo: () => "Primero confirme el recibo."),
        // 2026-11-23: no en el primer segundo y medio tras el recibo, para que el Enter que confirmó no cierre «Pago registrado» de una.
        new("Enter", "nueva (tras el recibo)", caja.NuevaAsync, () => caja.Recibo is not null && DateTime.UtcNow - caja.Entrega.Desde > TimeSpan.FromSeconds(1.5)),
    ]);
}
