using IngenIA365ERP.Shared.Models.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// Lo que la ventana del comprobante le pide a sus líneas. Lo cumplen las de hoy (<c>LineasDeComprobante</c>) y las hechas con el kit
/// (<c>ComprobanteConElKit/LineasDelComprobante</c>): la clase de estado no sabe cuál de las dos está a la vista (feature 036, T436).
/// </summary>
public interface IGrillaDelComprobante
{
    /// <summary>Cuántas líneas hay seleccionadas.</summary>
    int Seleccionadas { get; }

    /// <summary>Hay una línea activa sobre la que actúan Ctrl+D y F6.</summary>
    bool HayActiva { get; }

    /// <summary>La línea activa y su número (1..n), para el panel de saldos.</summary>
    LineaDeComprobanteModelo? Activa { get; }
    int NumeroActivo { get; }

    /// <summary>Salta a una línea desde la lista de errores.</summary>
    Task IrALineaAsync(int numero);
    /// <summary>Lleva el cursor a un campo de una línea (los avisos).</summary>
    Task IrAlCampoAsync(int numero, string campo);
    /// <summary>Ctrl+E: el detalle de la línea activa, en su ventana o en su campo.</summary>
    Task DetalleAsync();
    Task EnfocarPrimeraAsync();
    Task NuevaLineaAsync();
    Task DuplicarAsync();
    Task BalancearAsync();
    Task QuitarSeleccionAsync();
    Task BuscarTerceroAsync();
    Task BuscarAsync();
    Task TercerosConSaldoAsync();
    Task DocumentosCruceAsync();
}
