using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// F7 y F8 en la grilla de líneas: los terceros con saldo en la cuenta y los documentos cruce del tercero. Pieza de <see cref="EstadoDeLasLineas"/>
/// (feature 036, T435).
/// </summary>
public sealed class SaldosDeLasLineas(EstadoDeLasLineas lineas, IPantallaDeLineas pantalla, INotificationService notification)
{
    public bool VerTerceros { get; set; }
    public bool VerCruces { get; set; }

    /// <summary>La posición de la línea desde la que se abrió la ventana.</summary>
    public int Indice { get; private set; }
    public LineaDeComprobanteModelo? Linea => Indice < pantalla.Lineas.Count ? pantalla.Lineas[Indice] : null;

    /// <summary>F7: los terceros con saldo en la cuenta de la línea activa.</summary>
    public async Task TercerosAsync()
    {
        if (pantalla.SoloLectura) return;
        if (!lineas.Seleccion.HayActiva) { await lineas.EnfocarPrimeraAsync(); return; }
        await AbrirTercerosAsync(lineas.Seleccion.Indice);
    }

    /// <summary>F8: los documentos cruce del tercero de la línea activa en su cuenta.</summary>
    public async Task CrucesAsync()
    {
        if (pantalla.SoloLectura) return;
        if (!lineas.Seleccion.HayActiva) { await lineas.EnfocarPrimeraAsync(); return; }
        await AbrirCrucesAsync(lineas.Seleccion.Indice);
    }

    public async Task AbrirTercerosAsync(int i)
    {
        var l = pantalla.Lineas[i];
        if (l.Cuenta is null) { await notification.WarningAsync("Elija primero la cuenta de la línea."); return; }
        if (!l.Cuenta.RequiresThirdParty) { await notification.WarningAsync("La cuenta de esta línea no exige tercero."); return; }
        lineas.Seleccion.Marcar(i);
        Indice = i;
        VerTerceros = true;
        pantalla.Redibujar();
    }

    public async Task AbrirCrucesAsync(int i)
    {
        var l = pantalla.Lineas[i];
        if (l.Cuenta is not { RequiresCrossDocument: true }) { await notification.WarningAsync("La cuenta de esta línea no exige documento cruce."); return; }
        if (l.Tercero is null)
        {
            await notification.WarningAsync("Elija primero el tercero: los documentos cruce son suyos.");
            if (l.Cuenta.RequiresThirdParty) await AbrirTercerosAsync(i);
            return;
        }
        lineas.Seleccion.Marcar(i);
        Indice = i;
        VerCruces = true;
        pantalla.Redibujar();
    }

    public async Task CruceElegidoAsync(VentanaDeDocumentosCruce.Eleccion e)
    {
        if (Linea is not { } l) return;
        l.TipoCruce = e.Tipo;
        l.NumeroCruce = e.Numero;
        if (e.Valor is { } valor)
        {
            if (e.AlDebito) { l.Debito = valor; l.Credito = 0; }
            else { l.Credito = valor; l.Debito = 0; }
        }
        lineas.Foco.AlCampo(Indice, e.Valor is null ? "Debit" : pantalla.DetalleEnLaLinea ? "Detail" : e.AlDebito ? "Debit" : "Credit");
        await pantalla.AvisarCambioAsync();
    }
}
