using IngenIA365ERP.Shared.Services.Pagos;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Services.Teclado;

/// <summary>
/// Las teclas de una ventana en teclado.js: se registran una vez, avisan a la ventana y se sueltan al salir. Feature 036, T431: estaba escrito
/// igual en la compra directa y en la factura de proveedor.
/// </summary>
public sealed class RegistroDeTeclas(IJSRuntime js, Func<string, Task> alTeclear) : IAsyncDisposable
{
    private DotNetObjectReference<RegistroDeTeclas>? _referencia;
    private int? _registro;

    /// <summary>Lo que avisa teclado.js.</summary>
    [JSInvokable]
    public Task Tecla(string tecla) => alTeclear(tecla);

    /// <summary>Se llama en cada OnAfterRenderAsync; sólo la primera vez registra. Sin teclado.js la ventana funciona con el ratón.</summary>
    public async Task RegistrarAsync(string[] teclas)
    {
        if (_registro is not null) return;
        _registro = -1;
        _referencia = DotNetObjectReference.Create(this);
        try { _registro = await js.InvokeAsync<int>("ingeniaTeclado.registrar", _referencia, teclas); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "las teclas de la ventana no se registraron"); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_registro is > 0)
        {
            try { await js.InvokeVoidAsync("ingeniaTeclado.soltar", _registro); }
            catch (JSDisconnectedException ex) { InteropDeTeclado.Avisar(ex, "el circuito ya se cerró"); }
            catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js no hay nada que soltar"); }
        }
        _referencia?.Dispose();
    }
}
