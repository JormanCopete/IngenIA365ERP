using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Pagos;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>Lo que el punto de venta hace con el equipo: pos.js (las teclas y el lector), el cursor, la caja y el tamaño que recuerda. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class EquipoDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, IJSRuntime js, INotificationService notification, Func<Task<string?>> usuario, Func<Func<Task>, Task> invocar,
    System.Action redibujar, Func<string, Task> ejecutar) : IAsyncDisposable
{
    private DotNetObjectReference<EquipoDelPuntoDeVenta>? _referencia;
    private bool _montado;

    /// <summary>Lo último que se le dijo a pos.js sobre la tirilla en pantalla (Enter = «Nueva venta»).</summary>
    private bool _entregadaEnJs;

    /// <summary>La última línea que se trajo a la vista: sólo se desplaza cuando cambia la elegida.</summary>
    private Guid? _elegidaALaVista;
    private string? _referenciaPorEnfocar;
    private bool _lecturaPorEnfocar;

    /// <summary>2026-11-17: el tamaño de la pantalla, por usuario.</summary>
    public string Tamano { get; private set; } = "normal";

    public async Task AlPintarAsync(bool primera)
    {
        if (primera) await LeerTamanoAsync();
        if (estado.Sesion is null || estado.SinPos) return;
        if (_lecturaPorEnfocar)
        {
            _lecturaPorEnfocar = false;
            await EnfocarLecturaAsync();
        }
        if (_referenciaPorEnfocar is { } porEnfocar)
        {
            _referenciaPorEnfocar = null;
            await EnfocarAsync(porEnfocar);
        }

        // 2026-11-17: la línea elegida (la recién leída, o la que se movió con ↑ ↓) siempre a la vista, aunque haya muchas.
        if (estado.Elegida != _elegidaALaVista)
        {
            _elegidaALaVista = estado.Elegida;
            if (estado.Elegida is not null)
            {
                try { await js.InvokeVoidAsync("ingeniaPos.mostrarElegida"); }
                catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin pos.js la línea elegida no se trae a la vista"); }
            }
        }

        if (!_montado)
        {
            _montado = true;
            _referencia = DotNetObjectReference.Create(this);
            try
            {
                await js.InvokeVoidAsync("ingeniaPos.montar", _referencia, "pos-lectura");
                await RecordarCajaAsync();
            }
            catch (JSException ex)
            {
                await notification.WarningAsync($"El teclado del POS no se pudo preparar ({ex.Message}); use los botones y el campo de lectura.");
            }
        }

        // 2026-11-12: con la tirilla en pantalla, Enter fuera del campo es «Nueva venta»; pos.js lo sabe por aquí, en un solo sitio.
        var entregada = estado.Modo == ModoDelPuntoDeVenta.Entregada;
        if (entregada == _entregadaEnJs) return;
        _entregadaEnJs = entregada;
        try
        {
            await js.InvokeVoidAsync("ingeniaPos.entregada", entregada);
        }
        catch (JSException ex)
        {
            estado.AvisoCaja ??= $"El teclado del POS no responde ({ex.Message}): tras cobrar, use el botón «Nueva venta».";
        }
    }

    /// <summary>Lo que avisa pos.js: una tecla reservada.</summary>
    [JSInvokable]
    public Task Tecla(string tecla) => invocar(async () =>
    {
        if (estado.Sesion is null || estado.SinPos) return;
        // 2026-11-12: con el menú abierto la venta está tapada: Esc cierra el menú y ninguna otra tecla llega a ella.
        if (estado.MenuAbierto)
        {
            if (tecla == "Escape") estado.Menu!.Cerrar();
            return;
        }
        await ejecutar(tecla);
        redibujar();
    });

    /// <summary>Lo que avisa pos.js: una ráfaga del lector que cayó fuera del campo de lectura.</summary>
    [JSInvokable]
    public Task Lector(string texto) => invocar(async () =>
    {
        if (estado.Sesion is null || estado.SinPos) return;
        // 2026-11-12: una lectura con el menú abierto es para vender: se cierra el menú y la lectura sigue.
        if (estado.MenuAbierto) estado.Menu!.Cerrar();
        if (estado.Dialogos.Visible) return;
        // 2026-11-12: con la tirilla en pantalla, la lectura es el primer producto de la venta siguiente (no se pierde).
        if (estado.Modo == ModoDelPuntoDeVenta.Entregada) estado.NuevaVenta();
        if (estado.Modo != ModoDelPuntoDeVenta.Vendiendo) return;
        estado.Lectura.Texto = texto;
        await estado.Lectura.LeerLoEscritoAsync();
        redibujar();
    });

    /// <summary>2026-11-12: abrir el menú vuelve inerte la venta (re-render); cerrarlo devuelve el foco a donde trabaja la caja.</summary>
    public void AlCambiarElMenu() => _ = invocar(async () =>
    {
        redibujar();
        if (estado.MenuAbierto || !estado.Lista) return;
        await Task.Yield();
        await EnfocarSegunElModoAsync();
    });

    public async ValueTask DisposeAsync()
    {
        estado.Lectura.Soltar();
        if (_montado)
        {
            try
            {
                await js.InvokeVoidAsync("ingeniaPos.desmontar");
            }
            catch (JSDisconnectedException)
            {
                // El circuito ya se cerró: no queda teclado que desmontar.
                _montado = false;
            }
            catch (JSException ex)
            {
                // 2026-11-17: sin pos.js (se quitó o no cargó) el desmontaje no puede tumbar la navegación a otra pantalla.
                InteropDeTeclado.Avisar(ex, "el teclado del POS no se pudo desmontar");
            }
        }
        _referencia?.Dispose();
    }

    // ------------------------------------------------------- 2026-11-17: el tamaño de la pantalla, por usuario --

    public static readonly (string Valor, string Rotulo, string Texto)[] Tamanos =
        [("normal", "A", "Normal"), ("grande", "A+", "Grande"), ("extra", "A++", "Muy grande")];

    /// <summary>La clave del tamaño en el equipo, por usuario: en una caja compartida cada cajero ve su tamaño.</summary>
    private async Task<string> ClaveDeTamanoAsync()
    {
        return $"ingenia.pos.tamano:{await usuario() ?? "equipo"}";
    }

    private async Task LeerTamanoAsync()
    {
        try
        {
            var guardado = await js.InvokeAsync<string?>("localStorage.getItem", await ClaveDeTamanoAsync());
            if (guardado is not null && Tamanos.Any(t => t.Valor == guardado) && guardado != Tamano) { Tamano = guardado; redibujar(); }
        }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local queda el tamaño normal"); }
    }

    public async Task CambiarTamanoAsync(string tamano)
    {
        Tamano = Tamanos.Any(t => t.Valor == tamano) ? tamano : "normal";
        try { await js.InvokeVoidAsync("localStorage.setItem", await ClaveDeTamanoAsync(), Tamano); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento local el tamaño dura lo que dure la pantalla"); }
    }

    /// <summary>
    /// La caja del equipo en localStorage: si la recordada no es la de la sesión, se avisa (decide el servidor: la sesión abierta del
    /// usuario manda) y se recuerda la de la sesión.
    /// </summary>
    private async Task RecordarCajaAsync()
    {
        if (estado.Sesion is null) return;
        var recordada = await js.InvokeAsync<string?>("ingeniaPos.leerCaja");
        var actual = estado.Sesion.CashRegister.PublicId.ToString();
        if (!string.IsNullOrEmpty(recordada) && recordada != actual)
        {
            estado.AvisoCaja = $"Este equipo tenía otra caja; su sesión abierta es de la caja {estado.Sesion.CashRegister.Code} y es la que se usa.";
            redibujar();
        }
        await js.InvokeAsync<bool>("ingeniaPos.guardarCaja", actual);
    }

    /// <summary>2026-11-18 (feature 020): si un servicio de vehículo espera su placa o lateral, el foco va ahí; si no, al campo de lectura.</summary>
    public async Task EnfocarLecturaAsync()
    {
        await EnfocarAsync("pos-lectura");
        // El campo de la placa puede no estar pintado todavía (la línea acaba de llegar): se enfoca después del próximo render.
        _referenciaPorEnfocar = estado.Referencias.LaQueFalta() is { } falta
            ? $"pos-{(string.IsNullOrEmpty(falta.ItemReference) ? "referencia" : "complemento")}-{falta.LinePublicId:N}"
            : null;
        if (_referenciaPorEnfocar is not null) redibujar();
    }

    /// <summary>036: el cursor al campo de lectura después del próximo repintado, cuando ya está habilitado (al volver del cobro).</summary>
    public void EnfocarLecturaAlPintar()
    {
        _lecturaPorEnfocar = true;
        redibujar();
    }

    /// <summary>2026-11-12: el foco donde trabaja la caja: «Nueva venta» con la tirilla en pantalla; si no, el campo de lectura.</summary>
    public Task EnfocarSegunElModoAsync() => estado.Modo == ModoDelPuntoDeVenta.Entregada ? EnfocarAsync("pos-nueva-venta") : EnfocarLecturaAsync();

    public async Task EnfocarAsync(string id, bool soloSiFalta = false)
    {
        try { await js.InvokeVoidAsync("ingeniaPos.enfocar", id, soloSiFalta); }
        catch (JSException ex) { estado.AvisoCaja ??= $"El foco automático no está disponible ({ex.Message})."; } // Sin pos.js, el campo se puede tocar igual.
    }
}
