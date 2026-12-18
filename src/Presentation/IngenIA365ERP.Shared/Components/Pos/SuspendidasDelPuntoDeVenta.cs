using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components.Web;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>Suspender, recuperar y descartar la venta. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class SuspendidasDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, VentasClient ventas, INotificationService notification)
{
    private readonly ClaveDeOperacion _claveSuspender = new(), _claveRecuperar = new();

    public List<ResumenDeVentaPosDto> Lista { get; private set; } = [];
    public int Marcada { get; private set; }

    /// <summary>2026-11-12: el diálogo de suspender se abrió desde F9 (o la campana) con una venta en curso: suspendida, abre la lista.</summary>
    public bool LuegoRecuperar { get; set; }
    public string? Rotulo { get; set; }

    /// <summary>El motivo de descartar la venta.</summary>
    public string? Motivo { get; set; }

    /// <summary>2026-11-12: la campana de la barra con las suspendidas de esta caja; la pone la pantalla al dibujarla.</summary>
    public CampanaDeSuspendidasBase? Campana { get; set; }

    public bool DeEstaCaja(ResumenDeVentaPosDto venta) => venta.CashSessionPublicId == estado.SesionId;

    public async Task PedirSuspenderAsync(bool luegoRecuperar)
    {
        Rotulo = null;
        LuegoRecuperar = luegoRecuperar;
        await estado.Dialogos.AbrirAsync(DialogoDelPuntoDeVenta.Suspender);
    }

    /// <summary>
    /// F9 o la campana. 2026-11-12: con la tirilla en pantalla empieza la venta siguiente; con una venta en curso ya no se queda callado:
    /// ofrece suspenderla y abrir la lista (el diálogo de F8 con su aviso). Sin venta, la lista.
    /// </summary>
    public async Task PedirAsync()
    {
        if (estado.Modo == ModoDelPuntoDeVenta.Entregada) estado.NuevaVenta(enfocar: false);
        if (estado.Venta is not null)
        {
            await PedirSuspenderAsync(luegoRecuperar: true);
            return;
        }
        await AbrirAsync();
    }

    public string? PorQueNo() => !estado.Lista ? null : estado.Modo switch
    {
        ModoDelPuntoDeVenta.Cobrando => "Está cobrando: confirme la venta o vuelva a ella (Esc) antes de ver las suspendidas.",
        ModoDelPuntoDeVenta.Esperando => "La venta espera una aprobación: termine con ella antes de ver las suspendidas.",
        _ => null,
    };

    /// <summary>La lista de suspendidas (F9), con la primera marcada cada vez que se abre.</summary>
    private async Task AbrirAsync()
    {
        using (estado.Trabajo.Iniciar())
            await LeerAsync();
        Marcada = 0;
        await estado.Dialogos.AbrirAsync(DialogoDelPuntoDeVenta.Recuperar);
    }

    private async Task LeerAsync()
    {
        if (estado.Sesion is null) return;
        var r = await ventas.VentasDelPosAsync(punto: estado.Sesion.PointOfSale.PointOfSalePublicId, suspendidas: true);
        if (!r.IsSuccess)
        {
            Lista = [];
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las ventas suspendidas.");
            return;
        }
        // 2026-11-12: primero las de esta caja (las que cuenta la campana, que de paso se pone al día); después las del resto del punto.
        Lista = [.. (r.Value ?? []).OrderBy(s => DeEstaCaja(s) ? 0 : 1)];
        Campana?.Fijar(Lista.Count(DeEstaCaja));
    }

    public async Task AlPulsarAsync(KeyboardEventArgs e)
    {
        if (Lista.Count == 0) return;
        switch (e.Key)
        {
            case "ArrowDown": Marcada = Math.Min(Marcada + 1, Lista.Count - 1); break;
            case "ArrowUp": Marcada = Math.Max(Marcada - 1, 0); break;
            case "Enter": await RecuperarAsync(Lista[Math.Clamp(Marcada, 0, Lista.Count - 1)].DraftPublicId); break;
        }
    }

    public async Task SuspenderAsync()
    {
        if (estado.Venta is null) return;
        using (estado.Trabajo.Iniciar())
        {
            var r = await ventas.SuspenderAsync(estado.Venta.DraftPublicId, string.IsNullOrWhiteSpace(Rotulo) ? null : Rotulo.Trim(), _claveSuspender);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo suspender la venta."); return; }
        }
        var luegoRecuperar = LuegoRecuperar;
        LuegoRecuperar = false;
        await notification.InfoAsync("Venta suspendida: se recupera con F9 en cualquier caja del punto.");
        estado.NuevaVenta(enfocar: !luegoRecuperar);
        if (luegoRecuperar)
        {
            // 2026-11-12: «Suspender y ver las suspendidas»: el mismo diálogo pasa a la lista (que también pone al día la campana).
            await AbrirAsync();
            return;
        }
        estado.Dialogos.Visible = false;
        if (Campana is not null) await Campana.ActualizarAsync();
    }

    public async Task RecuperarAsync(Guid id)
    {
        using (estado.Trabajo.Iniciar())
        {
            var r = await ventas.RecuperarAsync(id, estado.SesionId, _claveRecuperar);
            if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo recuperar la venta."); return; }
            estado.Dialogos.Visible = false;
            estado.Mostrar(r.Value);
        }
        if (Campana is not null) await Campana.ActualizarAsync();
    }

    public Task PedirDescartarAsync()
    {
        Motivo = null;
        return estado.Dialogos.AbrirAsync(DialogoDelPuntoDeVenta.Descartar);
    }

    public async Task DescartarAsync()
    {
        if (estado.Venta is null || string.IsNullOrWhiteSpace(Motivo)) return;
        using (estado.Trabajo.Iniciar())
        {
            var r = await ventas.DescartarVentaAsync(estado.Venta.DraftPublicId, Motivo.Trim(), estado.ClaveDeDescartar);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descartar la venta."); return; }
        }
        estado.Dialogos.Visible = false;
        estado.NuevaVenta();
        if (Campana is not null) await Campana.ActualizarAsync();
    }
}
