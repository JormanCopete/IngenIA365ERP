using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Recaudo;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// La lógica de «Puntos de venta abiertos», en Mi caja: consultarlos y refrescarlos solos cada minuto. La dibujan <c>PuntosDeVentaAbiertos</c> (la
/// versión de hoy) y <c>SesionesDeCajaConElKit/PuntosDeVentaDeLaOficina</c> (feature 036, T426: salió de la primera sin cambiar nada).
/// </summary>
public abstract class PanelDePuntosDeVenta : ComponentBase, IDisposable
{
    [Inject] protected SesionesClient Cliente { get; set; } = default!;

    /// <summary>La sesión de Recaudo abierta (la de la caja principal, si lo es).</summary>
    [Parameter, EditorRequired] public Guid Sesion { get; set; }

    protected readonly EstadoDeCarga _carga = new();
    protected PuntosDeVentaAbiertosDto? _datos;
    protected string? _error;
    private System.Threading.Timer? _vigia;
    private Guid _cargada;

    protected override async Task OnParametersSetAsync()
    {
        if (Sesion == _cargada) return;
        _cargada = Sesion;
        _datos = null;
        await CargarAsync(deFondo: false);
        _vigia ??= new System.Threading.Timer(_ => InvokeAsync(async () =>
        {
            if (_datos is not { Applies: true } || _carga.Activa) return;
            await CargarAsync(deFondo: true);
            StateHasChanged();
        }), null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
    }

    protected async Task CargarAsync(bool deFondo)
    {
        using var carga = _carga.Iniciar();
        var r = await Cliente.PuntosDeVentaAbiertosAsync(Sesion, deFondo);
        if (r.IsSuccess && r.Value is { } v)
        {
            _datos = v;
            _error = null;
        }
        else if (_datos is null)
        {
            // Sin permiso o sin respuesta no se muestra nada (no es un panel obligatorio).
            _datos = new PuntosDeVentaAbiertosDto(false, [], DateTime.UtcNow);
        }
        else
        {
            _error = r.ErrorMessage ?? "No se pudo actualizar.";
        }
    }

    public void Dispose() => _vigia?.Dispose();
}
