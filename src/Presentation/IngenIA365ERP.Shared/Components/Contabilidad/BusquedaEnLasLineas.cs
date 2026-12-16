using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// F2 y F4 en la grilla de líneas: buscar en el campo o en la ventana, según <c>Accounting.VoucherSearchMode</c>. Pieza de <see cref="EstadoDeLasLineas"/>
/// (feature 036, T435).
/// </summary>
public sealed class BusquedaEnLasLineas(EstadoDeLasLineas lineas, IPantallaDeLineas pantalla, INotificationService notification)
{
    private string _campo = "Account";

    /// <summary>La ventana de búsqueda: si está abierta, qué busca y con qué texto arranca.</summary>
    public bool Visible { get; set; }
    public VentanaDeBusquedaContable.TipoDeBusqueda Tipo { get; private set; }
    public string Titulo { get; private set; } = "Buscar";
    public string? Termino { get; private set; }
    public IReadOnlyList<VentanaDeBusquedaContable.Opcion> Opciones { get; private set; } = [];

    /// <summary>La línea desde la que se abrió la ventana.</summary>
    public int Linea { get; private set; }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): F4, como en todas las ventanas transaccionales, busca el tercero —aquí el de la línea activa—, en el campo o
    /// en la ventana según el parámetro. Sin línea activa va a la primera.
    /// </summary>
    public async Task TerceroAsync()
    {
        if (pantalla.SoloLectura) return;
        if (!lineas.Seleccion.HayActiva) { await lineas.EnfocarPrimeraAsync(); return; }
        var i = lineas.Seleccion.Indice;
        if (pantalla.BuscaEnVentana) { AbrirVentana(i, "Person", null); return; }
        if (lineas.Foco.Terceros.TryGetValue(pantalla.Lineas[i].Clave, out var p)) await p.EnfocarAsync(limpiar: true);
        else await notification.WarningAsync("Esta línea no pide tercero: elija primero una cuenta que lo exija.");
    }

    /// <summary>
    /// F2: busca lo que corresponde al campo donde está el cursor —cuenta, tercero, tipo de documento cruce, centro o sucursal—, en el
    /// campo o en una ventana según el parámetro. Desde un campo sin búsqueda (valores, detalle) busca la cuenta si la línea no la tiene.
    /// </summary>
    public async Task BuscarAsync()
    {
        if (pantalla.SoloLectura) return;
        if (!lineas.Seleccion.HayActiva) { await lineas.EnfocarPrimeraAsync(); return; }
        var i = lineas.Seleccion.Indice;
        var l = pantalla.Lineas[i];
        var campo = lineas.Campo switch
        {
            "Person" when l.Cuenta is not { RequiresThirdParty: true } && l.Tercero is null => null,
            "CrossDocument" when l.Cuenta is not { RequiresCrossDocument: true } => null,
            "CostCenter" when l.Cuenta is not { RequiresCostCenter: true } => null,
            "Person" or "CrossDocument" or "CostCenter" or "Branch" or "Account" => lineas.Campo,
            _ => null,
        };
        if (campo is null)
        {
            if (l.Cuenta is null) campo = "Account";
            else { await notification.WarningAsync("F2 busca en Cuenta, Tercero, Doc. cruce, Centro y Sucursal; este campo no lo exige la cuenta o no tiene búsqueda."); return; }
        }

        if (pantalla.BuscaEnVentana) { AbrirVentana(i, campo, null); return; }

        switch (campo)
        {
            case "Account":
                if (lineas.Foco.Cuentas.TryGetValue(l.Clave, out var b)) await b.LimpiarYEnfocarAsync();
                break;
            case "Person":
                if (lineas.Foco.Terceros.TryGetValue(l.Clave, out var p)) await p.EnfocarAsync(limpiar: true);
                break;
            default:
                await lineas.Foco.DesplegarAsync(i, campo);
                break;
        }
    }

    public void AbrirVentana(int i, string campo, string? termino)
    {
        Linea = i;
        _campo = campo;
        Termino = termino;
        (Tipo, Titulo, Opciones) = campo switch
        {
            "Person" => (VentanaDeBusquedaContable.TipoDeBusqueda.Tercero, $"Buscar tercero · línea {i + 1}", (IReadOnlyList<VentanaDeBusquedaContable.Opcion>)[]),
            "CrossDocument" => (VentanaDeBusquedaContable.TipoDeBusqueda.Catalogo, $"Tipo de documento cruce · línea {i + 1}",
                pantalla.TiposDeCruce.Select(t => new VentanaDeBusquedaContable.Opcion(t.Code, t.Code, t.Name)).ToList()),
            "CostCenter" => (VentanaDeBusquedaContable.TipoDeBusqueda.Catalogo, $"Centro de costo · línea {i + 1}",
                pantalla.Centros.Select(x => new VentanaDeBusquedaContable.Opcion(x.PublicId.ToString(), "", x.Name)).ToList()),
            "Branch" => (VentanaDeBusquedaContable.TipoDeBusqueda.Catalogo, $"Sucursal · línea {i + 1}",
                pantalla.Sucursales.Select(x => new VentanaDeBusquedaContable.Opcion(x.PublicId.ToString(), "", x.Name)).ToList()),
            _ => (VentanaDeBusquedaContable.TipoDeBusqueda.Cuenta, $"Buscar cuenta · línea {i + 1}", (IReadOnlyList<VentanaDeBusquedaContable.Opcion>)[]),
        };
        Visible = true;
        pantalla.Redibujar();
    }

    public Task CuentaAsync(CuentaBuscadaDto cuenta) => lineas.CuentaElegidaAsync(Linea, cuenta);

    public Task TerceroElegidoAsync(PersonSearchPicker.PersonSearchItem persona) => lineas.TerceroElegidoAsync(Linea, persona);

    public async Task OpcionAsync(string valor)
    {
        if (Linea >= pantalla.Lineas.Count) return;
        var l = pantalla.Lineas[Linea];
        switch (_campo)
        {
            case "CrossDocument": l.TipoCruce = valor; break;
            case "CostCenter": l.CentroPublicId = Guid.TryParse(valor, out var c) ? c : null; break;
            case "Branch": l.SucursalPublicId = Guid.TryParse(valor, out var s) ? s : null; break;
        }
        lineas.Foco.DespuesDe(Linea, _campo, " select");
        await pantalla.AvisarCambioAsync();
    }
}
