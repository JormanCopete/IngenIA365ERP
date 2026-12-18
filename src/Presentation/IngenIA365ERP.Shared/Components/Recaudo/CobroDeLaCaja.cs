using IngenIA365ERP.Shared.Components.Pagos.CobroConElKit;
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

/// <summary>Cobrar: los medios de pago, lo que exige cumplimiento y la confirmación del recibo. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class CobroDeLaCaja(EstadoDeLaCaja caja, CajaClient cliente, CumplimientoClient cumplimiento, INotificationService notification, System.Action redibujar)
{
    private ClaveDeOperacion _claveDeMedios = new(), _claveDeDeclaracion = new(), _claveDeQuienEfectua = new();

    /// <summary>2026-11-23 (pedido del dueño): todo el cobro —simular, imputar los medios y confirmar— es un solo «procesando». Mientras dura, F10 y los botones no hacen nada y se ve «Procesando el pago…»: antes una segunda pulsación mientras simulaba chocaba con la primera.</summary>
    public EstadoDeCarga Procesando { get; } = new();
    public EstadoDeCarga CargaDeMedios { get; } = new();
    public EstadoDeCarga Confirmando { get; } = new();
    public CobroMultiple Pagos { get; set; } = new(0m);
    public IReadOnlyList<MedioDisponible> Medios { get; set; } = [];
    public IReadOnlyList<decimal> Billetes { get; set; } = [];
    public IReadOnlyList<OpcionDeMedio> Bancos { get; set; } = [];
    /// <summary>El popup de medios está abierto (2026-11-10). Cerrarlo (Esc) no borra los medios registrados.</summary>
    public bool Visible { get; set; }
    /// <summary>El panel de medios; lo pone la pantalla al dibujarlo.</summary>
    public PanelDeMediosDePago? Panel { get; set; }

    /// <summary>El cobro con el kit (T456), que lleva su propio panel; lo pone la pantalla al dibujarlo.</summary>
    public DialogoDelCobro? DelKit { get; set; }
    public Guid? Aprobacion { get; set; }
    public string? Huella { get; private set; }
    public string? Origen { get; set; }
    /// <summary>Feature 022 (T034, FR-056): el soporte del origen de los fondos se adjunta como archivo; la caja cita su PublicId en la declaración.</summary>
    public string? Soporte { get; set; }
    public bool PideDeclaracion { get; set; }
    /// <summary>Decisión del dueño del 2026-10-24 (T0115): quién efectúa el pago es obligatorio con el efectivo en el umbral de la transacción individual o si el pagador no es el titular.</summary>
    public bool PideQuienEfectua { get; set; }
    public PersonSearchPicker.PersonSearchItem? QuienEfectua { get; set; }
    public string? MotivoQuienEfectua { get; private set; }

    public async Task AbrirAsync()
    {
        if (caja.Items.Lista.Count == 0) { await notification.WarningAsync("Elija primero lo que se va a pagar."); return; }
        Visible = true;
    }

    public void Cerrar() => Visible = false;

    public async Task EnfocarAsync()
    {
        if (Panel is not null) await Panel.EnfocarAsync();
        else if (DelKit is not null) await DelKit.EnfocarAsync();
    }

    public async Task CobrarAsync()
    {
        if (Procesando.Activa) return;
        if (!Visible)
        {
            if (caja.Reglas.HayBloqueantes) { await notification.WarningAsync("Antes de cobrar: " + string.Join(" ", caja.Reglas.Problemas(soloBloqueantes: true))); return; }
            await AbrirAsync();
            return;
        }
        if (Pagos.Pagos.Count == 0 || Pagos.Problema() is not null) { await EnfocarAsync(); return; }
        await ImputarYConfirmarAsync(null);
    }

    // ----------------------------------------------------------------------------------- confirmación --

    /// <summary>Q12: imputa (los medios del panel) y confirma en un paso. La simulación pendiente se hace antes.</summary>
    public async Task ImputarYConfirmarAsync(Guid? aprobacion)
    {
        // 2026-11-23: un solo cobro a la vez; la comprobación y el inicio van antes del primer await.
        if (Procesando.Activa) return;
        using var procesando = Procesando.Iniciar();
        redibujar();
        if (Pagos.Problema() is { } problema) { await notification.WarningAsync(problema); return; }
        caja.Items.SoltarSimulacion();
        if (!await caja.Items.SimularAsync()) return;
        using (CargaDeMedios.Iniciar())
        {
            var r = await cliente.MediosAsync(caja.Operacion!.PublicId, AdaptadoresDeCobro.ParaRecaudo(Pagos), null, _claveDeMedios);
            _claveDeMedios = new ClaveDeOperacion();
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo imputar."); return; }
            caja.Operacion = r.Value;
        }
        await ConfirmarAsync(aprobacion);
    }

    public async Task DeclararAsync()
    {
        if (caja.Operacion is null || string.IsNullOrWhiteSpace(Origen) || !Guid.TryParse(Soporte, out var soporte))
        {
            await notification.WarningAsync("Escriba el origen y adjunte el soporte.");
            return;
        }
        using var carga = CargaDeMedios.Iniciar();
        var efectivo = caja.Operacion.Means.Where(m => caja.Sesion!.Means.FirstOrDefault(x => x.PaymentMeansPublicId == m.PaymentMeansPublicId)?.Class == 1).Sum(m => m.Amount);
        var r = await cliente.DeclararAsync(caja.Operacion.PublicId, Origen.Trim(), efectivo, soporte, _claveDeDeclaracion);
        _claveDeDeclaracion = new ClaveDeOperacion();
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar la declaración."); return; }
        caja.Operacion = r.Value;
        PideDeclaracion = false;
    }

    public async Task RegistrarQuienEfectuaAsync()
    {
        if (caja.Operacion is null || QuienEfectua is null) return;
        IngenIA365ERP.Shared.Services.Inventario.ResultadoDeInventario<OperacionDeCajaDto> r;
        using (Confirmando.Iniciar()) r = await cliente.QuienEfectuaAsync(caja.Operacion.PublicId, QuienEfectua.PublicId, _claveDeQuienEfectua);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar quién efectúa el pago."); return; }
        _claveDeQuienEfectua = new ClaveDeOperacion();
        caja.Operacion = r.Value;
        PideQuienEfectua = false;
        await ConfirmarAsync(null);
    }

    public async Task ConfirmarAsync(Guid? aprobacion)
    {
        if (caja.Operacion is null) return;
        using var carga = Confirmando.Iniciar();
        var r = await cliente.ConfirmarAsync(caja.Operacion.PublicId, caja.ClaveDeConfirmacion, aprobacion);
        switch (r.ErrorCode)
        {
            case null when r.IsSuccess:
                caja.Recibo = r.Value;
                Visible = false;
                Aprobacion = null;
                caja.Entrega.Desde = DateTime.UtcNow;
                // 036 (carrera de foco): «Nueva operación» de la caja recibe el foco ANTES de abrir «Pago registrado» (2026-11-23, pedido del dueño), que lo guarda para devolverlo al cerrarse y, abierto, pone el suyo en su botón; después nadie lo mueve.
                redibujar();
                await caja.Equipo.EnfocarAsync("#caja-nueva");
                caja.Entrega.Visible = true; redibujar();
                await notification.SuccessAsync($"Pago registrado: recibo {caja.Recibo!.Number}.");
                if (caja.Entrega.Impresion is "tirilla" or "carta") await caja.Entrega.ImprimirAsync(caja.Entrega.Impresion == "carta");
                return;
            case "Approvals.PresenceRequired":
                Aprobacion = r.Dato<Guid?>("approvalRequestPublicId");
                Huella = r.Dato<string>("contentSha256");
                return;
            case "Receipts.Compliance.DeclarationRequired":
                PideDeclaracion = true;
                break;
            case "Receipts.Compliance.WithholdRequired":
                // US14 (T0245): coincidencia no vinculante con «retiene»: el efectivo queda en custodia hasta que el oficial lo libere o lo devuelva.
                var retenida = await cumplimiento.RetenerAsync(caja.Operacion.PublicId, new ClaveDeOperacion());
                if (retenida.IsSuccess)
                {
                    await notification.WarningAsync("La operación quedó retenida por cumplimiento: el efectivo está en custodia hasta que el oficial decida.");
                    return;
                }
                break;
            case "Receipts.Compliance.DeliveredByRequired":
                PideQuienEfectua = true;
                MotivoQuienEfectua = r.ErrorMessage;
                return;
            case "Receipts.Receipt.DistributionChanged":
                await caja.Items.SimularAsync();
                break;
            case "Receipts.Receipt.ItemRejected":
                foreach (var x in r.Dato<List<RechazoDeItem>>("items") ?? []) caja.Items.Rechazados[x.ItemId] = x.Message;
                break;
        }
        await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar el recibo.");
    }
}
