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

/// <summary>El recibo ya registrado: imprimirlo, mandarlo por correo y la ventana «Pago registrado». Pieza de <see cref="EstadoDeLaCaja"/> (feature 036, T455).</summary>
public sealed class EntregaDelReciboDeCaja(EstadoDeLaCaja caja, CajaClient cliente, PreferenciasClient preferencias, IImpresionDeDocumentos impresora, DescargaDeArchivos descargas, IJSRuntime js,
    INotificationService notification)
{
    private ClaveDeOperacion _claveDeAviso = new();

    /// <summary>2026-11-23: cómo imprime este usuario el recibo al confirmar (preguntar | tirilla | carta), de sus preferencias.</summary>
    public string Impresion { get; set; } = "preguntar";
    /// <summary>2026-11-23: la ventana «Pago registrado».</summary>
    public bool Visible { get; set; }
    /// <summary>Desde cuándo está el recibo, para que el Enter que confirmó no cierre «Pago registrado» de una.</summary>
    public DateTime Desde { get; set; } = DateTime.MinValue;
    /// <summary>Feature 015, R1 (T0365; FR-020, FR-045): el recibo por correo, sólo con la autorización del canal; el servidor dice si salió.</summary>
    public string? Correo { get; set; }
    public EstadoDeCarga Enviando { get; } = new();

    public async Task AvisarAsync()
    {
        if (caja.Recibo is null) return;
        using var envio = Enviando.Iniciar();
        var r = await cliente.AvisarAsync(caja.Recibo.PublicId, string.IsNullOrWhiteSpace(Correo) ? null : Correo.Trim(), _claveDeAviso);
        _claveDeAviso = new ClaveDeOperacion();
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo enviar el aviso."); return; }
        if (r.Value.Outcome == "Sent") await notification.SuccessAsync(r.Value.Message);
        else await notification.WarningAsync(r.Value.Message);
    }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): el recibo se imprime (abre el diálogo de impresión con el PDF) en vez de descargarse. Si el navegador no deja
    /// imprimir desde la pantalla, se descarga como antes.
    /// </summary>
    public async Task ImprimirAsync(bool carta)
    {
        if (caja.Recibo is null) return;
        // 2026-11-24: la tirilla se imprime como imagen en una página de 80 mm. Como PDF, el diálogo del navegador la ajustaba a la hoja y en una
        // carta salía casi tres veces más grande. Si no se puede, sigue el PDF de siempre.
        if (!carta && await ImprimirTirillaAsync()) return;
        var r = await cliente.DocumentoAsync(caja.Recibo.PublicId, carta, copia: false);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo generar el recibo."); return; }
        try
        {
            using var flujo = new MemoryStream(r.Value!.Contenido);
            using var referencia = new DotNetStreamReference(flujo);
            await js.InvokeVoidAsync("descargas.imprimirPdf", referencia);
        }
        catch (JSException)
        {
            await descargas.GuardarAsync(r.Value!.Nombre, r.Value.TipoContenido, r.Value.Contenido);
        }
    }

    /// <summary>2026-11-24: la tirilla a tamaño real: la imagen de 80 mm del recibo dentro de una página de ese ancho.</summary>
    private async Task<bool> ImprimirTirillaAsync()
    {
        var r = await cliente.TirillaComoImagenAsync(caja.Recibo!.PublicId, copia: false);
        if (!r.IsSuccess || r.Value is null) return false;
        var html = "<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Recibo de caja</title><style>"
            + "@page{size:80mm auto;margin:0}html,body{margin:0;padding:0}img{display:block;width:80mm;height:auto}"
            + "</style></head><body><img alt=\"Recibo de caja\" src=\"data:image/png;base64,"
            + Convert.ToBase64String(r.Value.Contenido) + "\"></body></html>";
        return await impresora.ImprimirAsync(html, "Recibo de caja");
    }

    /// <summary>2026-11-23: guarda en las preferencias del usuario cómo imprime el recibo al confirmar.</summary>
    public async Task CambiarImpresionAsync(string? valor)
    {
        Impresion = valor is "tirilla" or "carta" ? valor : "preguntar";
        var r = await preferencias.EstablecerAsync(new Dictionary<string, string?>
        {
            [IngenIA365ERP.Shared.Services.Security.PreferenciasClient.ClaveImpresionReciboCaja] = Impresion,
        });
        if (!r.IsSuccess) await notification.WarningAsync(r.ErrorMessage ?? "No se pudo guardar la preferencia de impresión; vale mientras esté en la caja.");
    }
}
