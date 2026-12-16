using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Recaudo;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// La lógica de «Mis cajas cerradas de hoy», en Mi caja: consultarlas y pedir o retirar la reapertura. La dibujan <c>MisCajasCerradas</c> (la versión
/// de hoy) y <c>SesionesDeCajaConElKit/CajasCerradasDeHoy</c> (feature 036, T426: salió de la primera sin cambiar nada).
/// </summary>
public abstract class PanelDeMisCajasCerradas : ComponentBase
{
    [Inject] protected SesionesClient Cliente { get; set; } = default!;

    [Inject] protected INotificationService Notification { get; set; } = default!;

    /// <summary>Se llama después de pedir o retirar una solicitud, para que la página se actualice.</summary>
    [Parameter] public EventCallback Cambio { get; set; }

    protected readonly EstadoDeCarga _carga = new(), _guardado = new();
    protected List<CajaCerradaDto> _cajas = [];
    protected CajaCerradaDto? _pidiendo;
    protected string _motivo = "";
    private ClaveDeOperacion _clave = new();

    protected override Task OnInitializedAsync() => CargarAsync();

    /// <summary>Vuelve a consultar las cajas cerradas (la página lo llama al actualizar).</summary>
    public async Task CargarAsync()
    {
        // La pantalla lo llama por referencia y no lo vuelve a pintar: se pinta solo al terminar, por cualquier salida y con el indicador ya
        // apagado (036, 2026-12-16: quedaba en «Consultando sus cajas cerradas…»).
        try { await ConsultarAsync(); }
        finally { StateHasChanged(); }
    }

    private async Task ConsultarAsync()
    {
        using var carga = _carga.Iniciar();
        var r = await Cliente.MisCajasCerradasAsync();
        // Sin permiso o sin respuesta no se muestra nada: no es un panel obligatorio.
        _cajas = r.IsSuccess && r.Value is not null
            ? r.Value.Where(c => c.CanCorrect || c.CanRequestReopening || c.LastRequest is not null || c.Blocker is not null).ToList()
            : [];
    }

    protected void AbrirPedido(CajaCerradaDto caja)
    {
        _pidiendo = caja;
        _motivo = "";
        _clave = new ClaveDeOperacion();
    }

    protected async Task PedirAsync()
    {
        if (_pidiendo is not { } caja) return;
        using (_guardado.Iniciar())
        {
            var r = await Cliente.PedirReaperturaAsync(caja.SessionPublicId, new PedirReaperturaRequest(_motivo.Trim()), _clave);
            if (!r.IsSuccess)
            {
                await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo enviar la solicitud.");
                return;
            }
            _pidiendo = null;
            _clave = new ClaveDeOperacion();
            await Notification.SuccessAsync("Solicitud enviada: la caja principal o un supervisor la aprueba o la rechaza.");
        }
        await CargarAsync();
        await Cambio.InvokeAsync();
    }

    protected async Task RetirarAsync(SolicitudDeReaperturaDto solicitud)
    {
        using (_guardado.Iniciar())
        {
            var r = await Cliente.RetirarReaperturaAsync(solicitud.PublicId, new ClaveDeOperacion());
            if (!r.IsSuccess)
            {
                await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo retirar la solicitud.");
                return;
            }
            await Notification.SuccessAsync("Solicitud retirada.");
        }
        await CargarAsync();
        await Cambio.InvokeAsync();
    }
}
