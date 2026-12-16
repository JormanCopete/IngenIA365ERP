using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// Lo que este equipo recuerda de la ventana del comprobante (el último tipo y si se ven la guía y el panel de saldos) y las llamadas sueltas a
/// teclado.js. Es comodidad del equipo, no un dato. Pieza de <see cref="EstadoDelComprobante"/> (feature 036, T435).
/// </summary>
public sealed class MemoriaDelComprobante(IJSRuntime js)
{
    private const string ClaveGuia = "ingenia.comprobante.guia";
    private const string ClaveTipo = "ingenia.comprobante.tipo";
    private const string ClaveSaldos = "ingenia.comprobante.saldos";

    public bool VerGuia { get; private set; }
    public bool VerSaldos { get; private set; }

    /// <summary>Después del primer dibujo: si se ven la guía y los saldos.</summary>
    public async Task LeerAsync()
    {
        VerGuia = await RecordadoAsync(ClaveGuia) == "1";
        VerSaldos = await RecordadoAsync(ClaveSaldos) == "1";
    }

    public ValueTask<string?> TipoAsync() => RecordadoAsync(ClaveTipo);

    public Task RecordarTipoAsync(string tipo) => RecordarAsync(ClaveTipo, tipo);

    public Task AlternarGuiaAsync()
    {
        VerGuia = !VerGuia;
        return RecordarAsync(ClaveGuia, VerGuia ? "1" : null);
    }

    public Task AlternarSaldosAsync()
    {
        VerSaldos = !VerSaldos;
        return RecordarAsync(ClaveSaldos, VerSaldos ? "1" : null);
    }

    private ValueTask<string?> RecordadoAsync(string clave) => js.InvokeAsync<string?>("ingeniaTeclado.recordado", clave);

    private async Task RecordarAsync(string clave, string? valor)
    {
        try { await js.InvokeAsync<bool>("ingeniaTeclado.recordar", clave, valor); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { /* comodidad del equipo, no un dato */ }
    }

    public async Task LlamarAsync(string funcion, string argumento)
    {
        try { await js.InvokeAsync<bool>(funcion, argumento); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { /* sin teclado.js se usa el mouse */ }
    }
}
