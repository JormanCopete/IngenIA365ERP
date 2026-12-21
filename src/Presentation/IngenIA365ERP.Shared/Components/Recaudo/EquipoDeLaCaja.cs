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

/// <summary>Lo que la caja hace con el equipo: teclado.js, el cursor y la disposición que recuerda. Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class EquipoDeLaCaja(EstadoDeLaCaja caja, IJSRuntime js, INotificationService notification, Func<Func<Task>, Task> invocar, System.Action redibujar,
    Func<string, Task<EjecucionDeComando>> ejecutar) : IAsyncDisposable
{
    public const string Apilada = "apilada", Columnas = "columnas";
    private const string ClaveDeDisposicion = "ingenia.caja.disposicion";
    private DotNetObjectReference<EquipoDeLaCaja>? _referencia;
    private int? _registroDeTeclas;

    /// <summary>Cómo se reparte la pantalla: «apilada» (por defecto) o «columnas». Se recuerda en este navegador.</summary>
    public string Disposicion { get; private set; } = Apilada;

    /// <summary>Ya se sabe qué versión de la ventana es y está pintada (feature 036, T456); antes no se prepara nada.</summary>
    public bool Pintada { get; set; }

    private bool _leida;

    public async Task AlPintarAsync()
    {
        if (!Pintada) return;
        (var primera, _leida) = (!_leida, true);
        if (primera) await LeerDisposicionAsync();
        if (_registroDeTeclas is not null || caja.Sesion is null) return;
        _referencia = DotNetObjectReference.Create(this);
        try
        {
            _registroDeTeclas = await js.InvokeAsync<int>("ingeniaTeclado.registrar", _referencia,
                new[] { "F2", "F3", "F4", "F6", "F7", "F8", "F10", "Ctrl+Alt+X", "Ctrl+Delete", "Ctrl+P", "Ctrl+Shift+P", "Enter" });
        }
        catch (JSException ex)
        {
            await notification.WarningAsync($"El teclado de la caja no se pudo preparar ({ex.Message}); use los botones.");
            _registroDeTeclas = -1;
        }
    }

    /// <summary>Lo que avisa teclado.js (o el botón de la barra): una tecla de la tabla de comandos de la caja.</summary>
    [JSInvokable]
    public Task Tecla(string tecla) => invocar(async () =>
    {
        if (caja.MenuAbierto) return;
        try
        {
            var r = await ejecutar(tecla);
            if (r.Aviso is { } aviso) await notification.WarningAsync(aviso);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 2026-11-17: un error de una acción no tumba la pantalla («Ha ocurrido un error inesperado»): se avisa y se sigue.
            await notification.ErrorAsync($"No se pudo completar la acción ({ex.Message}). Intente de nuevo.");
        }
        redibujar();
    });

    public async ValueTask DisposeAsync()
    {
        caja.Items.SoltarSimulacion();
        if (_registroDeTeclas is > 0)
        {
            try { await js.InvokeVoidAsync("ingeniaTeclado.soltar", _registroDeTeclas); }
            catch (JSDisconnectedException ex) { InteropDeTeclado.Avisar(ex, "el circuito ya se cerró"); }
            catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js no hay nada que soltar"); }
        }
        _referencia?.Dispose();
        caja.Items.Dispose();
    }

    private async Task LeerDisposicionAsync()
    {
        try
        {
            var guardada = await js.InvokeAsync<string?>("localStorage.getItem", ClaveDeDisposicion);
            if (guardada is Columnas or Apilada && guardada != Disposicion) { Disposicion = guardada; redibujar(); }
        }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local queda la disposición de defecto"); }
    }

    public async Task CambiarDisposicionAsync(string disposicion)
    {
        Disposicion = disposicion == Columnas ? Columnas : Apilada;
        try { await js.InvokeVoidAsync("localStorage.setItem", ClaveDeDisposicion, Disposicion); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local la disposición dura lo que dure la pantalla"); }
    }

    public async Task MostrarMarcadoAsync()
    {
        try { await js.InvokeVoidAsync("ingeniaTeclado.mostrarMarcado", "#lista-pagable"); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js la lista se recorre igual"); }
    }

    public async Task EnfocarAsync(string selector)
    {
        try { await js.InvokeVoidAsync("ingeniaTeclado.enfocar", selector); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js el foco se pone a mano"); }
    }
}
