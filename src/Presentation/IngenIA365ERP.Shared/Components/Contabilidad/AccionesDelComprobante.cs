using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Nomina;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// Lo que se hace con un comprobante ya digitado: contabilizarlo, anularlo, descartarlo, imprimirlo, bajarlo a Excel y sus soportes. Pieza de
/// <see cref="EstadoDelComprobante"/> (feature 036, T435).
/// </summary>
public sealed class AccionesDelComprobante(EstadoDelComprobante comprobante, ContabilidadClient contabilidad, INotificationService notification, NavigationManager navigation,
    DescargaDeArchivos descargas)
{
    /// <summary>El último contabilizado desde esta ventana: lo imprimen Ctrl+P y Excel en uno nuevo.</summary>
    public (Guid Id, string Referencia)? Ultimo { get; private set; }

    /// <summary>El tipo y la fecha que lleva el comprobante siguiente.</summary>
    public (string Tipo, DateTime Fecha)? Siguiente { get; private set; }

    public bool VerSoportes { get; set; }

    /// <summary>La lista de soportes; la pone la pantalla al dibujarla.</summary>
    public AttachmentList? Soportes { get; set; }

    public Task RefrescarSoportesAsync() => Soportes?.RefreshAsync() ?? Task.CompletedTask;

    /// <summary>F10: guarda, contabiliza y deja listo un comprobante nuevo con el mismo tipo y fecha.</summary>
    public async Task ContabilizarAsync()
    {
        if (comprobante.Ocupado || comprobante.SoloLectura) return;
        if (comprobante.AvisoDeFecha is { } fecha) { await notification.WarningAsync(fecha); return; }
        comprobante.Trabajando = true;
        try
        {
            if (await comprobante.Guardado.GuardarAhoraAsync() is not { } id) return;
            if (comprobante.Errores.FirstOrDefault(x => x.Bloquea) is { } error)
            {
                comprobante.VerErrores = true;
                await notification.WarningAsync($"No se contabilizó: {comprobante.Errores.Count(x => x.Bloquea)} por corregir. El borrador quedó guardado.");
                if (error.LineNumber > 0 && comprobante.Lineas is not null) await comprobante.Lineas.IrALineaAsync(error.LineNumber);
                return;
            }
            var r = await contabilidad.ContabilizarAsync(id);
            if (!r.IsSuccess)
            {
                var detalle = r.ErroresDeLinea();
                if (detalle.Count > 0) { comprobante.Errores = detalle; comprobante.VerErrores = true; }
                await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo contabilizar.");
                return;
            }
            var modelo = comprobante.Modelo;
            var referencia = $"{modelo.TipoCode}-{r.Value!.Number}";
            Ultimo = (id, referencia);
            Siguiente = (modelo.TipoCode, modelo.Fecha);
            await comprobante.Equipo.RecordarTipoAsync(modelo.TipoCode);
            await notification.SuccessAsync($"Contabilizado con el número {referencia}. Ctrl+P lo imprime.");
            comprobante.DarPorCargado(id); // para que la ruta «nuevo» limpie la ventana
            navigation.NavigateTo("/contabilidad/comprobantes/nuevo");
        }
        finally { comprobante.Trabajando = false; }
    }

    // ----------------------------------------------------------------------------------------- anular --

    public bool VerAnulacion { get; set; }
    public string Motivo { get; set; } = "";

    public void PedirAnulacion()
    {
        Motivo = "";
        VerAnulacion = true;
    }

    public async Task ReversarAsync()
    {
        if (comprobante.Trabajando || comprobante.Id is not { } id) return;
        comprobante.Trabajando = true;
        try
        {
            var r = await contabilidad.ReversarAsync(id, new ReversionRequest(Motivo.Trim(), null));
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo reversar."); return; }
            VerAnulacion = false;
            await notification.SuccessAsync($"Reversado con el comprobante {comprobante.Modelo.TipoCode}-{r.Value!.Number}.");
            navigation.NavigateTo($"/contabilidad/comprobantes/{r.Value.ReversalPublicId}");
        }
        finally { comprobante.Trabajando = false; }
    }

    // -------------------------------------------------------------------------------------- descartar --

    public bool ConfirmarDescarte { get; set; }
    public bool ConfirmarDescarteConSoportes { get; set; }
    public int SoportesPorBorrar { get; private set; }

    public async Task DescartarAsync(bool borrarSoportes)
    {
        if (comprobante.Id is not { } id) return;
        comprobante.Guardado.Cancelar();
        var r = await contabilidad.DescartarBorradorAsync(id, borrarSoportes);
        if (!r.IsSuccess && r.ErrorCode == ContabilidadClient.CodigoTieneSoportes)
        {
            // Feature 011 (FR-005): los soportes no se borran sin que la persona lo confirme en el mismo acto.
            SoportesPorBorrar = r.Entero("count") ?? 0;
            ConfirmarDescarteConSoportes = true;
            return;
        }
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descartar."); return; }
        await notification.SuccessAsync("Borrador descartado.");
        navigation.NavigateTo("/contabilidad/borradores");
    }

    // ----------------------------------------------------------------------------- imprimir y exportar --

    /// <summary>Ctrl+P: el comprobante abierto o, en uno nuevo, el último contabilizado desde esta ventana.</summary>
    public async Task ImprimirAsync()
    {
        if ((comprobante.Id ?? Ultimo?.Id) is not { } id) return;
        var r = await contabilidad.ImprimirComprobanteAsync(id);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo imprimir."); return; }
        await descargas.GuardarAsync(r.Value!.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }

    /// <summary>2026-11-16: el comprobante abierto (o el último contabilizado) en Excel, igual que imprimir.</summary>
    public async Task ExportarAsync()
    {
        if ((comprobante.Id ?? Ultimo?.Id) is not { } id) return;
        var r = await contabilidad.ExportarComprobanteAsync(id);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo exportar."); return; }
        await descargas.GuardarAsync(r.Value!.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }
}
