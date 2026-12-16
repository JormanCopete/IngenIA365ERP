using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Recaudo;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// Recibir la entrega de otra caja contándola, devolverla o retirar la propia, en Mi caja (feature 036, etapa 4: salió de la pantalla sin
/// cambiar nada). Es una pieza de <see cref="EstadoDeMiCaja"/>.
/// </summary>
public sealed class RecepcionDeEntrega(EstadoDeMiCaja caja, SesionesClient cliente, INotificationService notification)
{
    public bool Visible { get; set; }
    public EntregaPorRecibirDto? Elegida { get; private set; }
    public bool Devolver { get; set; }
    public string? Motivo { get; set; }

    // 2026-12-03 (pedido del dueño): la recepción también con un solo valor (Caja.FormaDeConteoDelEfectivo).
    public Dictionary<Guid, int> Billetes { get; } = [];
    public bool PorBilletes { get; set; }
    public decimal? Valor { get; set; }

    // Lo que va para la caja fuerte se cuenta siempre por billetes: la caja fuerte lleva su saldo por denominación.
    private bool SeCuentaPorBilletes => Elegida is { ToVault: true } || FormasDeConteo.PorBilletes(caja.Politica.FormaDelEfectivo, PorBilletes);

    /// <summary>Lo contado.</summary>
    public decimal Recibido => SeCuentaPorBilletes ? caja.Denominaciones.Sum(d => Billetes.GetValueOrDefault(d.Id) * d.Valor) : Valor ?? 0m;

    public void Abrir(EntregaPorRecibirDto e)
    {
        Elegida = e;
        Devolver = false;
        Motivo = null;
        Billetes.Clear();
        foreach (var d in e.Denominations) Billetes[d.DenominationPublicId] = d.Quantity;
        // Viene con lo entregado: por billetes si la entrega trae billetes; si no, con su valor.
        PorBilletes = e.Denominations.Count > 0;
        Valor = e.Amount;
        Visible = true;
    }

    public void AbrirDevolucion(EntregaPorRecibirDto e)
    {
        Abrir(e);
        Devolver = true;
    }

    public async Task ConfirmarAsync()
    {
        if (caja.Actual is null || Elegida is not { } e) return;
        if (!Devolver && Recibido <= 0m) { await notification.WarningAsync("Cuente lo que recibe. Si no la recibe, devuélvala."); return; }
        if ((Devolver || Recibido != e.Amount) && string.IsNullOrWhiteSpace(Motivo))
        {
            await notification.WarningAsync(Devolver ? "Escriba por qué se devuelve." : "Escriba el motivo de la diferencia.");
            return;
        }
        using var g = caja.Guardado.Iniciar();
        var r = Devolver
            ? await cliente.DevolverEntregaAsync(e.PublicId, new DevolucionDeEntregaRequest(Motivo!.Trim()), caja.Clave)
            : await cliente.RecibirEntregaAsync(caja.Actual.PublicId, e.PublicId, SeCuentaPorBilletes
                ? new RecepcionDeEntregaRequest(EstadoDeMiCaja.Contados(Billetes), Motivo?.Trim())
                : new RecepcionDeEntregaRequest([], Motivo?.Trim(), Valor), caja.Clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar."); return; }
        caja.RenovarClave();
        Visible = false;
        await notification.SuccessAsync(Devolver ? (e.Incoming ? "Entrega devuelta." : "Entrega retirada.") : $"Entrega recibida ({r.Value!.Number}).");
        // 2026-12-03: el comprobante de lo recibido (o devuelto), firmado por las dos cajas.
        await caja.ImprimirMovimientoAsync(r.Value!.PublicId, r.Value.Number);
        await caja.CargarAsync();
    }
}
