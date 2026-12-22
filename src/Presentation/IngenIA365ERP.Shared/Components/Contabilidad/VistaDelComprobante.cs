using System.Text.Json;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// Cómo ve este usuario la ventana del comprobante: columnas, detalle y tamaños (2026-12-21, pedido del dueño). Lo elegido se aplica al instante y se
/// guarda en sus preferencias, así que lo sigue a cualquier equipo. Pieza de <see cref="EstadoDelComprobante"/>.
/// </summary>
public sealed class VistaDelComprobante(PreferenciasClient preferencias, INotificationService notification)
{
    public enum Menu { Ninguno, Columnas, Tamano }

    /// <summary>El menú de la franja que está abierto.</summary>
    public Menu Abierto { get; set; }

    public void Alternar(Menu menu) => Abierto = Abierto == menu ? Menu.Ninguno : menu;

    /// <summary>Las columnas opcionales que eligió; vacía = automático.</summary>
    public IReadOnlyList<string> Elegidas { get; private set; } = [];
    public string Detalle { get; private set; } = VistaDeDigitacion.DetalleConBoton;
    public string Ancho { get; private set; } = VistaDeDigitacion.Normal;
    public string Letra { get; private set; } = VistaDeDigitacion.Normal;
    public string Botones { get; private set; } = VistaDeDigitacion.Normal;

    /// <summary>Las clases de la ventana: los tamaños. Los códigos ya vienen de una lista cerrada.</summary>
    public string Clases => $"campos-{Ancho} letra-{Letra} botones-{Botones}";

    public async Task LeerAsync()
    {
        var r = await preferencias.LeerDelServidorAsync();
        if (!r.IsSuccess || r.Value?.VistaDelComprobante is not { } v) return;
        Elegidas = [.. v.Columnas];
        Detalle = VistaDeDigitacion.ModosDeDetalle.Any(m => m.Codigo == v.Detalle) ? v.Detalle : VistaDeDigitacion.DetalleConBoton;
        Ancho = VistaDeDigitacion.TamanoValido(v.AnchoDeCampos);
        Letra = VistaDeDigitacion.TamanoValido(v.TamanoDeLetra);
        Botones = VistaDeDigitacion.TamanoValido(v.TamanoDeBotones);
    }

    /// <summary>Muestra u oculta una columna. Partiendo de lo automático, lo elegido arranca en lo que se ve.</summary>
    public Task MostrarAsync(string columna, bool mostrar, IReadOnlySet<string> aLaVista)
    {
        var quedan = (Elegidas.Count == 0 ? aLaVista : Elegidas.AsEnumerable()).Where(c => c != columna).ToHashSet(StringComparer.Ordinal);
        if (mostrar) quedan.Add(columna);
        Elegidas = [VistaDeDigitacion.Cuenta, .. VistaDeDigitacion.Opcionales.Select(o => o.Codigo).Where(quedan.Contains)];
        return GuardarAsync((VistaDeDigitacion.PreferenciaColumnas, JsonSerializer.Serialize(Elegidas)));
    }

    public Task ColumnasAutomaticasAsync()
    {
        Elegidas = [];
        return GuardarAsync((VistaDeDigitacion.PreferenciaColumnas, null));
    }

    public Task CambiarDetalleAsync(string? modo)
    {
        Detalle = modo ?? VistaDeDigitacion.DetalleConBoton;
        return GuardarAsync((VistaDeDigitacion.PreferenciaDetalle, Detalle));
    }

    public Task CambiarAnchoAsync(string tamano)
    {
        Ancho = tamano;
        return GuardarAsync((VistaDeDigitacion.PreferenciaAncho, tamano));
    }

    public Task CambiarLetraAsync(string tamano)
    {
        Letra = tamano;
        return GuardarAsync((VistaDeDigitacion.PreferenciaLetra, tamano));
    }

    public Task CambiarBotonesAsync(string tamano)
    {
        Botones = tamano;
        return GuardarAsync((VistaDeDigitacion.PreferenciaBotones, tamano));
    }

    /// <summary>Los tres tamaños, como vienen.</summary>
    public Task TamanosNormalesAsync()
    {
        (Ancho, Letra, Botones) = (VistaDeDigitacion.Normal, VistaDeDigitacion.Normal, VistaDeDigitacion.Normal);
        return GuardarAsync((VistaDeDigitacion.PreferenciaAncho, null), (VistaDeDigitacion.PreferenciaLetra, null), (VistaDeDigitacion.PreferenciaBotones, null));
    }

    private async Task GuardarAsync(params (string Clave, string? Valor)[] cambios)
    {
        var r = await preferencias.EstablecerAsync(cambios.ToDictionary(c => c.Clave, c => c.Valor));
        if (!r.IsSuccess) await notification.WarningAsync($"La vista cambió, pero no quedó guardada: {r.ErrorMessage}");
    }
}
