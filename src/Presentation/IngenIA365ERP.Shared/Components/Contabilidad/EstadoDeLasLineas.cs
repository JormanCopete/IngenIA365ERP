using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Contabilidad;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>Una sucursal o un centro de costo, para elegirlo en la línea.</summary>
public sealed record ItemDeCatalogo(Guid PublicId, string Name);

/// <summary>Lo que la lógica de las líneas lee de la pantalla que las dibuja (sus parámetros de ese momento) y lo que le pide.</summary>
public interface IPantallaDeLineas
{
    List<LineaDeComprobanteModelo> Lineas { get; }
    IReadOnlyList<ErrorDeLineaDto> Errores { get; }
    IReadOnlyList<ItemDeCatalogo> Sucursales { get; }
    IReadOnlyList<ItemDeCatalogo> Centros { get; }
    IReadOnlyList<TipoCruceDto> TiposDeCruce { get; }
    bool SoloLectura { get; }
    bool BuscaEnVentana { get; }
    Guid? SucursalPropuesta { get; }

    /// <summary>El detalle se digita en la línea; si no, con un botón que abre su ventana (2026-12-21).</summary>
    bool DetalleEnLaLinea => true;

    /// <summary>Algo cambió: quien usa la grilla revalida y guarda.</summary>
    Task AvisarCambioAsync();

    void Redibujar();
}

/// <summary>
/// La lógica de las líneas de un comprobante: lo que cada cambio arrastra, los comandos de la barra y los errores por celda. La pantalla
/// (<c>LineasDeComprobante.razor</c>) sólo dibuja (feature 036, etapa 4, T435: «partir sin cambiar nada»). Sus piezas: <see cref="Seleccion"/>,
/// <see cref="Foco"/>, <see cref="Busqueda"/> (F2 y F4) y <see cref="Saldos"/> (F7 y F8).
/// </summary>
public sealed class EstadoDeLasLineas
{
    private static readonly string[] CamposConCelda = ["Account", "Person", "CrossDocument", "CostCenter", "Branch", "Debit", "Credit", "Amount", "TaxBase", "Detail"];

    private readonly IPantallaDeLineas pantalla;
    private readonly PersonasClient personas;
    private int _lineaDelTercero;

    public EstadoDeLasLineas(IPantallaDeLineas pantalla, PersonasClient personas, INotificationService notification, IJSRuntime js)
    {
        (this.pantalla, this.personas) = (pantalla, personas);
        Foco = new FocoDeLasLineas(pantalla, js);
        Seleccion = new SeleccionDeLineas(pantalla, Foco);
        Busqueda = new BusquedaEnLasLineas(this, pantalla, notification);
        Saldos = new SaldosDeLasLineas(this, pantalla, notification);
    }

    public SeleccionDeLineas Seleccion { get; }
    public FocoDeLasLineas Foco { get; }
    public BusquedaEnLasLineas Busqueda { get; }
    public SaldosDeLasLineas Saldos { get; }

    /// <summary>El campo donde está el cursor (Account, Person, CrossDocument, CostCenter, Branch, Amount, TaxBase, Detail).</summary>
    public string Campo { get; set; } = "Account";

    private List<LineaDeComprobanteModelo> Lineas => pantalla.Lineas;

    // --------------------------------------------------------------------------------- ir a una línea --

    public void IrALinea(int numero)
    {
        if (numero < 1 || numero > Lineas.Count) return;
        Seleccion.Marcar(numero - 1);
        Foco.ALaLinea(numero - 1);
    }

    /// <summary>Al campo de un aviso; si no tiene celda propia o no se digita, al primer campo de su línea.</summary>
    public void IrAlCampo(int numero, string campo)
    {
        if (numero < 1 || numero > Lineas.Count) return;
        Seleccion.Marcar(numero - 1);
        campo = campo == "Amount" ? "Debit" : campo;
        if (CamposConCelda.Contains(campo) && (campo != "Detail" || pantalla.DetalleEnLaLinea)) Foco.AlCampo(numero - 1, campo);
        else Foco.ALaLinea(numero - 1);
    }

    // ------------------------------------------------------------------------- el detalle en su ventana --

    public bool VerDetalle { get; set; }
    private int _lineaDelDetalle;
    public int NumeroDelDetalle => _lineaDelDetalle + 1;
    public string? TextoDelDetalle => _lineaDelDetalle < Lineas.Count ? Lineas[_lineaDelDetalle].Detalle : null;

    /// <summary>El detalle de la línea: en su campo si está en la línea; si no, en la ventana.</summary>
    public void AbrirDetalle(int i)
    {
        if (pantalla.SoloLectura || i < 0 || i >= Lineas.Count) return;
        Seleccion.Marcar(i);
        if (pantalla.DetalleEnLaLinea) Foco.AlCampo(i, "Detail");
        else { _lineaDelDetalle = i; VerDetalle = true; }
        pantalla.Redibujar();
    }

    public Task DetalleEscritoAsync(string? texto) =>
        _lineaDelDetalle < Lineas.Count ? CambiarAsync(() => Lineas[_lineaDelDetalle].Detalle = texto) : Task.CompletedTask;

    /// <summary>Al cerrar la ventana el cursor vuelve a la línea, al valor: de ahí Enter sigue a la siguiente.</summary>
    public void DetalleCerrado()
    {
        VerDetalle = false;
        if (_lineaDelDetalle < Lineas.Count) Foco.AlCampo(_lineaDelDetalle, Lineas[_lineaDelDetalle].Debito > 0 ? "Debit" : "Credit");
    }

    /// <summary>El último campo que se digita en la línea cuando el detalle no está en ella: su Enter lleva a la línea siguiente.</summary>
    public bool EsElUltimo(LineaDeComprobanteModelo l, string campo) =>
        !pantalla.DetalleEnLaLinea && campo == (l.Cuenta is { RequiresTaxBase: true } ? "TaxBase" : "Credit");

    /// <summary>Lleva el cursor a la primera línea (la crea si no hay).</summary>
    public async Task EnfocarPrimeraAsync()
    {
        if (Lineas.Count == 0) { await NuevaAsync(); return; }
        IrALinea(1);
        pantalla.Redibujar();
    }

    // ------------------------------------------------------------------------------------- cambios --

    public Task CambiarAsync(Action aplicar)
    {
        aplicar();
        return pantalla.AvisarCambioAsync();
    }

    public async Task CuentaElegidaAsync(int i, CuentaBuscadaDto? cuenta)
    {
        if (i >= Lineas.Count) return;
        var l = Lineas[i];
        l.Cuenta = cuenta;
        if (cuenta is { RequiresThirdParty: false }) l.Tercero = null;
        if (cuenta is { RequiresCrossDocument: false }) { l.TipoCruce = null; l.NumeroCruce = null; }
        if (cuenta is { RequiresCostCenter: false }) l.CentroPublicId = null;
        if (cuenta is { RequiresTaxBase: false }) l.Base = null;
        // Lo que tiene una sola opción no se elige: se pone (pedido del dueño del 2026-11-16).
        if (cuenta is { RequiresCostCenter: true } && l.CentroPublicId is null && pantalla.Centros.Count == 1) l.CentroPublicId = pantalla.Centros[0].PublicId;
        if (cuenta is { RequiresCrossDocument: true } && string.IsNullOrEmpty(l.TipoCruce) && pantalla.TiposDeCruce.Count == 1) l.TipoCruce = pantalla.TiposDeCruce[0].Code;
        if (l.SucursalPublicId is null) l.SucursalPublicId = SucursalInicial(null);
        if (cuenta is not null) Foco.DespuesDe(i, "Account");
        await pantalla.AvisarCambioAsync();
    }

    public async Task TerceroElegidoAsync(int i, PersonSearchPicker.PersonSearchItem? persona)
    {
        if (i >= Lineas.Count) return;
        Lineas[i].Tercero = persona;
        if (persona is not null) Foco.DespuesDe(i, "Person");
        await pantalla.AvisarCambioAsync();
    }

    private Guid? SucursalInicial(LineaDeComprobanteModelo? anterior) =>
        anterior?.SucursalPublicId ?? pantalla.SucursalPropuesta ?? (pantalla.Sucursales.Count == 1 ? pantalla.Sucursales[0].PublicId : null);

    // ------------------------------------------------------------------- el tercero que no existe --

    public bool MostrarAlta { get; set; }
    public string? DocumentoDelAlta { get; private set; }

    public void AbrirAlta(int i, string termino)
    {
        _lineaDelTercero = i;
        DocumentoDelAlta = termino.All(char.IsDigit) ? termino : null;
        MostrarAlta = true;
    }

    /// <summary>La persona recién creada queda como tercero de la línea desde la que se pidió.</summary>
    public async Task TerceroCreadoAsync(Guid publicId)
    {
        MostrarAlta = false;
        var r = await personas.ObtenerAsync(publicId);
        if (r.IsSuccess && r.Value is { } p && _lineaDelTercero < Lineas.Count)
            await TerceroElegidoAsync(_lineaDelTercero, new PersonSearchPicker.PersonSearchItem { PublicId = p.PublicId, IdentificationNumber = p.TaxId, FullName = p.NombreVisible });
    }

    // ------------------------------------------------------------------------- comandos de la barra --

    /// <summary>F3: línea nueva debajo de la activa (o al final), que repite tercero, centro, sucursal y detalle de la anterior.</summary>
    public async Task NuevaAsync()
    {
        if (pantalla.SoloLectura) return;
        await AgregarAsync(Seleccion.HayActiva ? Seleccion.Indice : null);
    }

    private async Task AgregarAsync(int? despuesDe)
    {
        var anterior = Lineas.Count == 0 ? null : Lineas[Math.Clamp(despuesDe ?? Lineas.Count - 1, 0, Lineas.Count - 1)];
        var nueva = anterior?.Siguiente() ?? new LineaDeComprobanteModelo();
        nueva.SucursalPublicId ??= SucursalInicial(anterior);
        var posicion = despuesDe is { } d ? d + 1 : Lineas.Count;
        Lineas.Insert(posicion, nueva);
        Seleccion.Marcar(posicion);
        Foco.ALaCuenta(posicion);
        await pantalla.AvisarCambioAsync();
    }

    /// <summary>Ctrl+D: duplica la línea (todo menos los importes): el cursor va al débito.</summary>
    public async Task DuplicarAsync(int i)
    {
        Lineas.Insert(i + 1, Lineas[i].Duplicar());
        Seleccion.Marcar(i + 1);
        Foco.AlCampo(i + 1, "Debit");
        await pantalla.AvisarCambioAsync();
    }

    /// <summary>F6: pone en la línea el importe que falta para cuadrar el comprobante.</summary>
    public async Task BalancearAsync(int i)
    {
        var l = Lineas[i];
        var diferencia = Lineas.Where((_, k) => k != i).Sum(x => x.Debito - x.Credito);
        if (diferencia > 0) { l.Credito = diferencia; l.Debito = 0; }
        else if (diferencia < 0) { l.Debito = -diferencia; l.Credito = 0; }
        await pantalla.AvisarCambioAsync();
    }

    public bool ConfirmarQuitar { get; set; }
    public List<Guid> PorQuitar { get; private set; } = [];

    /// <summary>Ctrl+Supr: quita las líneas seleccionadas (con confirmación si son varias) o la activa.</summary>
    public async Task QuitarSeleccionAsync()
    {
        if (pantalla.SoloLectura) return;
        var claves = Seleccion.Claves;
        if (claves.Count == 0 && Seleccion.Activa is { } activa) claves = [activa.Clave];
        if (claves.Count == 0) return;
        if (claves.Count > 1) { PorQuitar = claves; ConfirmarQuitar = true; pantalla.Redibujar(); return; }
        await QuitarAsync(claves);
    }

    public async Task QuitarAsync(IReadOnlyCollection<Guid> claves)
    {
        var primera = Lineas.FindIndex(l => claves.Contains(l.Clave));
        Lineas.RemoveAll(l => claves.Contains(l.Clave));
        Foco.Olvidar(claves);
        PorQuitar = [];
        ConfirmarQuitar = false;
        Seleccion.Vaciar();
        if (Lineas.Count > 0) IrALinea(Math.Clamp(primera, 0, Lineas.Count - 1) + 1);
        await pantalla.AvisarCambioAsync();
    }

    /// <summary>Enter en un valor cuando es lo último que se digita en la línea; si no lo es, no hace nada y Enter avanza solo.</summary>
    public Task EnterEnElValorAsync(KeyboardEventArgs e, int i, string campo) =>
        i < Lineas.Count && EsElUltimo(Lineas[i], campo) ? UltimaCeldaAsync(e, i) : Task.CompletedTask;

    /// <summary>Enter en el último campo («Detalle», o el valor si el detalle va aparte): a la línea siguiente o, en la última, una línea nueva que repite tercero, centro y sucursal.</summary>
    public async Task UltimaCeldaAsync(KeyboardEventArgs e, int i)
    {
        if (e.Key != "Enter" || e.ShiftKey || e.CtrlKey || e.AltKey) return;
        if (i < Lineas.Count - 1) { Seleccion.Marcar(i + 1); Foco.ALaCuenta(i + 1); pantalla.Redibujar(); return; }
        await AgregarAsync(i);
    }

    // ------------------------------------------------------------------------------------ errores por celda --

    public ErrorDeLineaDto? Error(int n, string campo) =>
        pantalla.Errores.FirstOrDefault(x => x.LineNumber == n && string.Equals(x.Field, campo, StringComparison.OrdinalIgnoreCase));

    public string Clase(int n, params string[] campos) =>
        campos.Select(c => Error(n, c)).Where(e => e is not null).ToList() switch { [] => "", var hay when hay.Any(e => e!.Bloquea) => "celda-error", _ => "celda-aviso" };

    /// <summary>Los errores y avisos de la línea en un solo texto, para saber si cambiaron (la línea del kit, que sólo se redibuja si cambió).</summary>
    public string ErroresDe(int n) => string.Join('|', pantalla.Errores.Where(x => x.LineNumber == n).Select(x => $"{x.Field}:{x.Bloquea}:{x.Message}"));

    /// <summary>Por qué está señalada la celda (al pasar el ratón); la franja de avisos lo dice completo.</summary>
    public string? Motivo(int n, params string[] campos) =>
        campos.Select(c => Error(n, c)?.Message).Where(m => m is not null).ToList() is { Count: > 0 } motivos ? string.Join(" ", motivos) : null;

    /// <summary>Lo de la línea que no tiene una celda propia: se señala en su número.</summary>
    public ErrorDeLineaDto? Suelto(int n) =>
        pantalla.Errores.FirstOrDefault(x => x.LineNumber == n && !CamposConCelda.Contains(x.Field, StringComparer.OrdinalIgnoreCase));

    public string ClaseDelNumero(int n) => Suelto(n) switch { null => "", { Bloquea: true } => "celda-error", _ => "celda-aviso" };
}
