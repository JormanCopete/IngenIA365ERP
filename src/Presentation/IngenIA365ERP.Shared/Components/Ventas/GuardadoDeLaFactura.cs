using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>El borrador de la factura de oficina, que se guarda solo. Pieza de <see cref="EstadoDeLaFacturaDeVenta"/> (feature 036, T445).</summary>
public sealed class GuardadoDeLaFactura(EstadoDeLaFacturaDeVenta estado, VentasClient ventas, INotificationService notification, NavigationManager navigation,
    Func<Func<Task>, Task> invocar, System.Action redibujar) : IDisposable
{
    private readonly ClaveDeOperacion _clave = new();
    private CancellationTokenSource? _espera;
    private bool _guardando, _otraVez;

    /// <summary>
    /// 2026-11-12: cuántas veces cambió la pantalla (líneas o cabecera) y hasta cuál quedó guardado. Si cambió mientras el guardado
    /// automático estaba en vuelo, la respuesta no reemplaza lo de la pantalla —antes se perdía la línea agregada en ese momento— y el
    /// guardado siguiente lo lleva.
    /// </summary>
    private int _cambiosLocales, _cambiosGuardados;

    /// <summary>Se está guardando, cargando una cotización o confirmando.</summary>
    public EstadoDeCarga Trabajando { get; } = new();

    public bool HayCambiosSinGuardar => _cambiosLocales != _cambiosGuardados;

    public void ContarCambio() => _cambiosLocales++;

    /// <summary>La pantalla cambió: cuenta el cambio y programa el guardado automático.</summary>
    public void Cambio()
    {
        ContarCambio();
        Programar();
    }

    public void Reiniciar() => _cambiosLocales = _cambiosGuardados = 0;

    /// <summary>Lo de la pantalla es lo que tiene el servidor.</summary>
    public void DarPorGuardado() => _cambiosGuardados = _cambiosLocales;

    /// <summary>Detiene el guardado automático que esperaba.</summary>
    public void Detener() => _espera?.Cancel();

    /// <summary>Q13: el borrador se guarda solo 800 ms después del último cambio, una escritura a la vez (la siguiente espera).</summary>
    public void Programar()
    {
        _espera?.Cancel();
        _espera = new CancellationTokenSource();
        var token = _espera.Token;
        _ = invocar(async () =>
        {
            try { await Task.Delay(800, token); }
            catch (OperationCanceledException) { return; }
            await GuardarEnColaAsync();
            redibujar();
        });
    }

    private async Task GuardarEnColaAsync()
    {
        if (_guardando) { _otraVez = true; return; }
        _guardando = true;
        try
        {
            do
            {
                _otraVez = false;
                await GuardarAsync(avisar: false);
            } while (_otraVez);
        }
        finally { _guardando = false; }
    }

    private BorradorDeVentaRequest Borrador() => new(
        estado.Tipo!.Value, estado.Bodega ?? Guid.Empty,
        FormularioDelCiclo.Pedido(estado.Lineas.Todas),
        estado.Documento is null ? [] : AdaptadoresDeCobro.ParaVenta(estado.Cobro.Pagos, estado.Sesion?.CashSessionPublicId),
        estado.Fecha, estado.Cliente?.PublicId, estado.Vendedor, DueDate: estado.Vence,
        ExternalReference: string.IsNullOrWhiteSpace(estado.Referencia) ? null : estado.Referencia.Trim(),
        Notes: string.IsNullOrWhiteSpace(estado.Notas) ? null : estado.Notas.Trim(),
        DocumentDiscount: estado.DescuentoTotal is > 0 ? new DescuentoRequest(Percent: estado.DescuentoTotal / 100m) : null,
        OriginPublicIds: estado.Origenes.Count > 0 ? estado.Origenes.Select(o => o.PublicId).ToList() : null, RowVersion: estado.Documento?.RowVersion);

    public async Task<bool> GuardarAsync(bool avisar = true)
    {
        if (estado.Tipo is null || (estado.Bodega is null && estado.Origenes.Count == 0))
        {
            if (avisar) await notification.WarningAsync("Elija el tipo y la bodega.");
            return false;
        }
        // 2026-11-12: sólo el borrador que todavía no existe necesita un producto; uno guardado se guarda también sin líneas (quitar la
        // última dejaba la grilla vacía y el borrador con sus líneas y sus totales en el servidor). Confirmarlo sigue exigiendo líneas.
        if (estado.Documento is null && estado.Lineas.Todas.Count == 0 && estado.Origenes.Count == 0)
        {
            if (avisar) await notification.WarningAsync("Agregue al menos un producto.");
            return false;
        }
        using var guardado = Trabajando.Iniciar();
        var nueva = estado.Documento is null;
        var version = _cambiosLocales;
        var enviadas = estado.Lineas.Todas.ToList();
        var r = await ventas.GuardarFacturaAsync(estado.Documento?.DocumentPublicId, Borrador(), _clave);
        if (!r.IsSuccess || r.Value is null)
        {
            // FR-070 / IX: el borrador automático que falla lo dice; con otra edición en medio se recarga sin perder lo digitado.
            if (r.ErrorCode == "Generic.Concurrency" && estado.Documento is not null)
            {
                await estado.CargarAsync(estado.Documento.DocumentPublicId);
                _cambiosGuardados = _cambiosLocales;
                await notification.WarningAsync("Alguien más cambió la factura: se recargó.");
                return false;
            }
            await notification.ErrorAsync(CobroDeLaFactura.Mensaje(r.ErrorCode, r.ErrorMessage, "No se pudo guardar el borrador."));
            return false;
        }
        var cambioMientras = version != _cambiosLocales;
        await estado.CargarAsync(r.Value.DocumentPublicId, cambioMientras ? enviadas : null);
        if (cambioMientras) Programar();
        else _cambiosGuardados = version;
        await estado.RecordarLoUltimoAsync();
        if (nueva) navigation.NavigateTo($"/ventas/facturas/nueva?documento={r.Value.DocumentPublicId}", replace: true);
        return true;
    }

    public void Dispose() => _espera?.Cancel();
}
