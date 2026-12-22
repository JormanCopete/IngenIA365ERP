using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// El borrador del comprobante: F9 lo crea y desde ahí cada cambio se guarda solo (pedido del dueño del 2026-11-16). Pieza de
/// <see cref="EstadoDelComprobante"/> (feature 036, T435).
/// </summary>
public sealed class GuardadoDelBorrador(EstadoDelComprobante comprobante, ContabilidadClient contabilidad, INotificationService notification, NavigationManager navigation,
    Func<Task> redibujar) : IDisposable
{
    private enum Estado { Nada, Pendiente, Guardando, Guardado, Error }

    private readonly SemaphoreSlim _cerrojo = new(1, 1);
    private CancellationTokenSource? _debounce;
    private Estado _estado = Estado.Nada;
    private DateTime _guardadoA;
    private string? _error;

    public string Texto => _estado switch
    {
        Estado.Guardando => "Guardando…",
        Estado.Guardado => $"Borrador guardado {_guardadoA:HH:mm:ss}",
        Estado.Error => $"No se guardó: {_error}",
        Estado.Pendiente when comprobante.Modelo.LineaSinCuenta is { } n => $"Falta la cuenta de la línea {n}: se guarda al completarla",
        Estado.Pendiente => "Cambios sin guardar…",
        _ => comprobante.Id is null && comprobante.Modelo.LineasAGuardar.Count > 0 ? "Sin guardar: F9 guarda el borrador" : "",
    };

    public string Clase => _estado switch { Estado.Error => "texto-peligro", Estado.Guardado => "texto-exito", _ => "texto-tenue" };

    /// <summary>Otro comprobante en pantalla: todavía no hay nada guardado desde aquí.</summary>
    public void Reiniciar() => _estado = Estado.Nada;

    /// <summary>Lo que esperaba para guardarse ya no se guarda.</summary>
    public void Cancelar() => _debounce?.Cancel();

    /// <summary>
    /// Algo cambió: espera 600 ms de silencio y, si el borrador ya existe y toda línea tiene cuenta, lo guarda (pedido del dueño del
    /// 2026-11-16: desde el primer F9 todo se guarda solo); si no, sólo valida (FR-041). No se espera aquí: la grilla sigue sin demora.
    /// </summary>
    public void Cambio()
    {
        if (comprobante.SoloLectura) return;
        if (comprobante.Id is not null) _estado = Estado.Pendiente;
        _ = SincronizarAsync();
    }

    private async Task SincronizarAsync()
    {
        _debounce?.Cancel();
        _debounce = new CancellationTokenSource();
        var token = _debounce.Token;
        try
        {
            await Task.Delay(600, token);
            var modelo = comprobante.Modelo;
            if (string.IsNullOrEmpty(modelo.TipoCode) || modelo.LineasAGuardar.Count == 0) { comprobante.Errores = []; return; }
            if (comprobante.Id is { } id && comprobante.PuedeCrear && modelo.LineaSinCuenta is null && !comprobante.Trabajando)
            {
                await GuardarEnElServidorAsync(id, token);
                return;
            }
            var r = await contabilidad.ValidarAsync(modelo.ARequest(), token);
            if (token.IsCancellationRequested) return;
            if (r.IsSuccess) comprobante.Errores = [.. r.Value!.Errors];
        }
        catch (TaskCanceledException) { return; /* llegó otro cambio: esa validación ya no sirve */ }
        finally { await redibujar(); }
    }

    /// <summary>Guarda el borrador existente; serializado para que dos guardados no se crucen. La petición no se cancela a mitad.</summary>
    private async Task<bool> GuardarEnElServidorAsync(Guid id, CancellationToken token)
    {
        await _cerrojo.WaitAsync(CancellationToken.None);
        try
        {
            if (token.IsCancellationRequested) return false;
            _estado = Estado.Guardando;
            await redibujar();
            var r = await contabilidad.ActualizarBorradorAsync(id, comprobante.Modelo.ARequest());
            if (!r.IsSuccess)
            {
                _estado = Estado.Error;
                _error = r.ErrorMessage ?? "el servidor no lo aceptó";
                return false;
            }
            Quedo(r.Value!);
            return true;
        }
        finally { _cerrojo.Release(); }
    }

    /// <summary>Guarda ya (crea el borrador la primera vez). Devuelve su identificador, o nulo si no se pudo.</summary>
    public async Task<Guid?> GuardarAhoraAsync()
    {
        _debounce?.Cancel();
        comprobante.LineaRevisada = comprobante.Lineas?.Activa?.Clave;
        var modelo = comprobante.Modelo;
        if (string.IsNullOrEmpty(modelo.TipoCode)) { await notification.WarningAsync("Elija el tipo de comprobante."); return null; }
        if (modelo.LineasAGuardar.Count == 0) { await notification.WarningAsync("Digite al menos una línea."); return null; }
        if (modelo.LineaSinCuenta is { } n)
        {
            await notification.WarningAsync($"La línea {n} no tiene cuenta: elíjala (F2) o quítela (Ctrl+Supr).");
            if (comprobante.Lineas is not null) await comprobante.Lineas.IrALineaAsync(n);
            return null;
        }
        if (comprobante.Id is { } id) return await GuardarEnElServidorAsync(id, CancellationToken.None) ? id : null;

        await _cerrojo.WaitAsync();
        try
        {
            _estado = Estado.Guardando;
            var r = await contabilidad.GuardarBorradorAsync(comprobante.Modelo.ARequest());
            if (!r.IsSuccess)
            {
                _estado = Estado.Error;
                _error = r.ErrorMessage ?? "el servidor no lo aceptó";
                await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar el borrador.");
                return null;
            }
            Quedo(r.Value!);
            // Sin recargar: la grilla sigue como está y desde aquí cada cambio se guarda solo.
            comprobante.DarPorCargado(r.Value!.PublicId);
            navigation.NavigateTo($"/contabilidad/comprobantes/{r.Value.PublicId}", replace: true);
            return r.Value.PublicId;
        }
        finally { _cerrojo.Release(); }
    }

    private void Quedo(BorradorGuardadoDto guardado)
    {
        comprobante.Errores = [.. guardado.Errors];
        _estado = Estado.Guardado;
        _guardadoA = DateTime.Now;
    }

    /// <summary>F9.</summary>
    public async Task GuardarAsync()
    {
        if (comprobante.Ocupado || comprobante.SoloLectura) return;
        comprobante.Trabajando = true;
        try
        {
            if (await GuardarAhoraAsync() is null) return;
            await notification.SuccessAsync(comprobante.Errores.Any(x => x.Bloquea)
                ? "Borrador guardado; quedan errores por corregir antes de contabilizar. Desde ahora cada cambio se guarda solo."
                : "Borrador guardado. Desde ahora cada cambio se guarda solo.");
        }
        finally { comprobante.Trabajando = false; }
    }

    public void Dispose() => _debounce?.Cancel();
}
