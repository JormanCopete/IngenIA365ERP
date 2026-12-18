using IngenIA365ERP.Shared.Services.Pagos;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pagos;

/// <summary>
/// La lógica del panel único de medios de pago (feature 022): el abono, la barra de medios, el pago elegido y a dónde va el cursor después de cada paso.
/// Feature 036 (T446): la usan las dos versiones del panel, la de hoy (<c>PanelDeMediosDePago</c>) y la del kit (<c>PanelDeCobroDelKit</c>), que sólo dibujan.
/// </summary>
/// <param name="js">Para el cursor y el datáfono recordado en el equipo.</param>
/// <param name="alAgregar">Se registró un pago o cambió su medio.</param>
/// <param name="alCambiar">Cambió el cobro.</param>
public sealed class EstadoDelPanelDeMedios(IJSRuntime js, Func<PagoMultiple, Task> alAgregar, Func<Task> alCambiar)
{
    // Lo que da la pantalla en cada dibujo.
    public CobroMultiple Cobro { get; private set; } = new(0m);

    public IReadOnlyList<MedioDisponible> Medios { get; private set; } = [];

    public IReadOnlyList<decimal> Billetes { get; private set; } = [];

    private string? IdConfirmar { get; set; }

    public void Tomar(CobroMultiple cobro, IReadOnlyList<MedioDisponible> medios, IReadOnlyList<decimal> billetes, string? idConfirmar) =>
        (Cobro, Medios, Billetes, IdConfirmar) = (cobro, medios, billetes, idConfirmar);

    public string IdBarra { get; } = $"barra-de-medios-{Guid.NewGuid():N}";

    public string IdValor { get; } = $"valor-del-abono-{Guid.NewGuid():N}";

    private const string ClaveDelDatafono = "ingenia.datafono";
    /// <summary>El medio marcado en la barra: ← → lo mueven y Enter lo registra.</summary>
    public int Marcado { get; private set; }

    /// <summary>El pago elegido en la tabla; sus datos se llenan debajo.</summary>
    public PagoMultiple? Elegido { get; set; }

    public decimal? ValorDelAbono { get; set; }

    public string? Aviso { get; private set; }

    private (string Selector, bool Primero)? _enfocar;

    public string SiguienteDeLosDatos => Cobro.Falta > 0m ? "#" + IdValor : !string.IsNullOrEmpty(IdConfirmar) ? "#" + IdConfirmar : "#" + IdBarra;

    /// <summary>Lleva el foco al abono (o, completo el pago, al botón de confirmar). La pantalla lo llama al empezar a cobrar.</summary>
    public async Task EnfocarAsync()
    {
        try { await js.InvokeVoidAsync("ingeniaTeclado.enfocar", Cobro.Falta > 0m || string.IsNullOrEmpty(IdConfirmar) ? "#" + IdValor : "#" + IdConfirmar); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js el foco se pone a mano"); }
    }

    /// <summary>Después de pintar: lleva el cursor a donde quedó pendiente.</summary>
    public async Task EnfocarLoPendienteAsync()
    {
        if (_enfocar is not { } destino) return;
        _enfocar = null;
        try { await js.InvokeVoidAsync(destino.Primero ? "ingeniaTeclado.enfocarPrimero" : "ingeniaTeclado.enfocar", destino.Selector); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js el foco se pone a mano"); }
    }

    /// <summary>Alt+0 y Alt+1… sobre el pago en efectivo elegido, desde cualquier parte del panel.</summary>
    public async Task TeclaEnPanelAsync(KeyboardEventArgs e)
    {
        if (!e.AltKey || e.CtrlKey || Elegido is not { } pago || !pago.Medio.EsEfectivo || e.Key is not { Length: 1 } k || !char.IsAsciiDigit(k[0])) return;
        var n = k[0] - '0';
        if (n == 0) await FijarMontoAsync(pago, Cobro.CabeEn(pago));
        else if (n <= Billetes.Count) await FijarMontoAsync(pago, Billetes[n - 1]);
    }

    public async Task TeclaEnBarraAsync(KeyboardEventArgs e)
    {
        if (e.AltKey || e.CtrlKey || e.MetaKey) return;
        switch (e.Key)
        {
            case "ArrowRight" when Medios.Count > 0: Marcado = (Marcado + 1) % Medios.Count; return;
            case "ArrowLeft" when Medios.Count > 0: Marcado = (Marcado - 1 + Medios.Count) % Medios.Count; return;
            case "Enter" when Medios.Count > 0: await AgregarAsync(Medios[Math.Clamp(Marcado, 0, Medios.Count - 1)]); return;
            case "ArrowDown" or "ArrowUp" when Cobro.Pagos.Count > 0:
                var i = Elegido is null ? -1 : Cobro.Pagos.ToList().IndexOf(Elegido);
                Elegido = Cobro.Pagos[Math.Clamp(i + (e.Key == "ArrowDown" ? 1 : -1), 0, Cobro.Pagos.Count - 1)];
                return;
            case "Delete" when Elegido is not null: await QuitarAsync(Elegido); return;
        }
        if (e.Key is { Length: 1 } letra && Medios.FirstOrDefault(m => string.Equals(m.Tecla, letra, StringComparison.OrdinalIgnoreCase)) is { } medio)
            await AgregarAsync(medio);
    }

    public async Task AgregarAsync(MedioDisponible medio)
    {
        var pago = Cobro.Agregar(medio, ValorDelAbono, out var aviso);
        if (pago is null) return;
        Aviso = aviso;
        ValorDelAbono = null;
        if (medio.EsTarjeta && medio.DatafonoPorDefecto is null && medio.Datafonos.Count > 1)
        {
            try
            {
                var recordado = await js.InvokeAsync<string?>("ingeniaTeclado.recordado", ClaveDelDatafono);
                if (Guid.TryParse(recordado, out var d) && medio.Datafonos.Any(x => x.PublicId == d)) pago.Datafono = d;
            }
            catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento se elige a mano"); }
        }
        Elegido = pago;
        _enfocar = DestinoTrasRegistrar(pago);
        await alAgregar(pago);
        await alCambiar();
    }

    /// <summary>Tras registrar o cambiar un pago: a sus datos si le falta alguno; si no, al abono si falta dinero o a confirmar.</summary>
    private (string, bool) DestinoTrasRegistrar(PagoMultiple pago) =>
        TieneDatos(pago) && !pago.Medio.EsEfectivo && FaltaDato(pago) is not null
            ? ($"#pago-{pago.Id:N}-datos", true)
            : (SiguienteDeLosDatos, false);

    public void EditarDatos(PagoMultiple pago)
    {
        Elegido = pago;
        _enfocar = ($"#pago-{pago.Id:N}-datos", true);
    }

    public async Task FijarMontoAsync(PagoMultiple pago, decimal? valor)
    {
        Aviso = Cobro.FijarMonto(pago, valor ?? 0m);
        await alCambiar();
    }

    public async Task CambiarMedioAsync(PagoMultiple pago, string? codigo)
    {
        if (Medios.FirstOrDefault(m => m.Codigo == codigo) is not { } medio) return;
        var nuevo = Cobro.CambiarMedio(pago, medio, out var aviso);
        if (nuevo is null) return;
        Aviso = aviso;
        Elegido = nuevo;
        _enfocar = DestinoTrasRegistrar(nuevo);
        await alAgregar(nuevo);
        await alCambiar();
    }

    public async Task QuitarAsync(PagoMultiple pago)
    {
        Cobro.Quitar(pago);
        if (Elegido == pago) Elegido = null;
        Aviso = null;
        _enfocar = ("#" + IdValor, false);
        await alCambiar();
    }

    public async Task CambiarDatafonoAsync(PagoMultiple pago, string? valor)
    {
        pago.Datafono = Guid.TryParse(valor, out var g) ? g : null;
        try { await js.InvokeAsync<bool>("ingeniaTeclado.recordar", ClaveDelDatafono, pago.Datafono?.ToString()); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento no se recuerda"); }
        await alCambiar();
    }

    public Task FijarAsync(System.Action accion)
    {
        accion();
        return alCambiar();
    }

    /// <summary>Si el medio tiene datos propios que se llenan debajo de la tabla.</summary>
    public bool TieneDatos(PagoMultiple pago)
    {
        var m = pago.Medio;
        return m.EsEfectivo
            || m.EsTarjeta || m.EsBono || m.EsCheque || m.EsCredito || m.Clase is ClasesDeMedio.Transferencia or ClasesDeMedio.Consignacion || PideReferenciaSuelta(m);
    }

    public static bool PideReferenciaSuelta(MedioDisponible m) =>
        !m.EsTarjeta && !m.EsBono && !m.EsCheque && !m.EsEfectivo && !m.EsCredito
        && m.Clase is not (ClasesDeMedio.Transferencia or ClasesDeMedio.Consignacion) && m.PideReferencia;

    /// <summary>El dato obligatorio que le falta al pago, para marcarlo en la tabla; nulo si está completo.</summary>
    public string? FaltaDato(PagoMultiple p)
    {
        var m = p.Medio;
        if (m.EsTarjeta && p.Datafono is null && m.Datafonos.Count > 0) return "Falta el datáfono";
        if (m.PideCuentaPropia && p.CuentaPropia is null) return "Falta la cuenta propia";
        if (m.PideReferencia && !m.EsBono && !m.EsCheque && string.IsNullOrWhiteSpace(p.Referencia)) return "Falta la referencia";
        if (m.EsBono && string.IsNullOrWhiteSpace(p.NumeroDeBono)) return "Falta el número del bono";
        if (m.EsCheque && (p.Cheque?.Banco is null || string.IsNullOrWhiteSpace(p.Cheque.Numero) || string.IsNullOrWhiteSpace(p.Cheque.Cuenta) || p.Cheque.Fecha is null))
            return "Faltan datos del cheque";
        if (m.EsCredito && (p.Cuotas is null or <= 0 || p.PlazoDias is null or <= 0 || p.PeriodicidadDias is null or <= 0))
            return "Faltan las condiciones del crédito";
        return null;
    }

    /// <summary>Los datos del pago en una línea, para la tabla.</summary>
    public static string Resumen(PagoMultiple p)
    {
        var m = p.Medio;
        var partes = new List<string>();
        if (m.EsTarjeta)
        {
            if (m.Datafonos.FirstOrDefault(d => d.PublicId == p.Datafono) is { } d) partes.Add(d.Texto);
            if (p.Aprobacion is { } a) partes.Add($"aprob. {a}");
            if (p.Last4 is { } u) partes.Add($"•••• {u}");
        }
        if (m.CuentasPropias.FirstOrDefault(c => c.PublicId == p.CuentaPropia) is { } c) partes.Add(c.Texto);
        if (p.Referencia is { } r) partes.Add($"ref. {r}");
        if (p.NumeroDeBono is { } b) partes.Add($"bono {b}");
        if (p.Cheque is { Numero: { } n }) partes.Add($"cheque {n}");
        if (m.EsCredito && p.Cuotas is { } q) partes.Add($"{q} cuotas");
        return partes.Count > 0 ? string.Join(" · ", partes) : m.EsEfectivo ? "Efectivo" : "—";
    }
}
