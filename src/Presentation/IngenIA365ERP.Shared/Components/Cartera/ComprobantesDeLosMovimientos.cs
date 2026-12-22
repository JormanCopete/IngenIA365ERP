using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>Lo que dice la columna «Comprobante» de un movimiento y los comprobantes que se pueden abrir desde ella.</summary>
public sealed record TextoDelComprobante(string Texto, string? Ayuda, IReadOnlyList<ComprobanteContableDelMovimientoDto> Abribles);

/// <summary>
/// Feature 039 (B2): el comprobante contable de los movimientos del estado de cuenta (F8) y la ventana con sus líneas. Cartera no conoce
/// Contabilidad: los movimientos traen el mensaje que los llevó y aquí se pregunta a Contabilidad por todos de una vez. El producto y la
/// persona que se miran los dice la pantalla.
/// </summary>
public sealed class ComprobantesDeLosMovimientos(
    Func<ProductoDelEstadoDeCuentaDto?> elegido,
    Func<Guid?> persona,
    IntegracionContableDeCarteraClient contabilidad,
    PermisosDelUsuario permisos,
    INotificationService notification)
{
    private readonly Dictionary<Guid, ComprobanteContableDelMovimientoDto> _porMensaje = [];
    private bool _leidos;
    private int _consulta;

    // ------------------------------------------------------------------------------------------------- la columna --

    /// <summary>Lee los comprobantes de los mensajes que falten; los de otro producto se olvidan con <see cref="Olvidar"/>.</summary>
    public async Task CargarAsync(IEnumerable<Guid> mensajes)
    {
        _leidos = false;
        // Sin memoria entre consultas: lo pendiente pudo contabilizarse desde la vez anterior.
        _porMensaje.Clear();
        foreach (var grupo in mensajes.Distinct().Chunk(IntegracionContableDeCarteraClient.MaximoDeMensajes))
        {
            var r = await contabilidad.ComprobantesDeMovimientosAsync(grupo);
            if (!r.IsSuccess || r.Value is null)
            {
                await notification.WarningAsync(r.ErrorMessage ?? "No se pudieron leer los comprobantes de los movimientos.");
                return;
            }
            foreach (var c in r.Value) _porMensaje[c.MessagePublicId] = c;
        }
        _leidos = true;
    }

    public void Olvidar()
    {
        _porMensaje.Clear();
        _leidos = false;
        Cerrar();
    }

    public TextoDelComprobante De(Guid? mensaje) => De(mensaje is { } m ? [m] : []);

    public TextoDelComprobante De(IReadOnlyList<Guid>? mensajes) => _leidos
        ? Texto(mensajes ?? [], _porMensaje)
        : new TextoDelComprobante("—", "No se pudo consultar el comprobante.", []);

    /// <summary>
    /// Un movimiento puede tener varios comprobantes (lo causado de un mes, uno por día): se dice el primero y cuántos más. Lo que todavía no
    /// tiene es «Pendiente»; lo que no lleva, «No aplica» con su motivo.
    /// </summary>
    public static TextoDelComprobante Texto(IReadOnlyList<Guid> mensajes, IReadOnlyDictionary<Guid, ComprobanteContableDelMovimientoDto> porMensaje)
    {
        if (mensajes.Count == 0) return new("No aplica", "No pasó a Contabilidad como movimiento: lo cargado del sistema anterior va en los saldos de apertura.", []);
        var suyos = mensajes.Select(m => porMensaje.GetValueOrDefault(m)).OfType<ComprobanteContableDelMovimientoDto>().ToList();
        var pendientes = suyos.Where(c => c.State == ComprobanteContableDelMovimientoDto.Pendiente).ToList();
        var comprobantes = suyos.Where(c => c.State == ComprobanteContableDelMovimientoDto.EnComprobante && c.DocumentPublicId is not null)
            .DistinctBy(c => c.DocumentPublicId).OrderBy(c => c.Date).ThenBy(c => c.Number, StringComparer.Ordinal).ToList();
        if (comprobantes.Count > 0)
        {
            var primero = comprobantes[0];
            var texto = primero.Number + (primero.Anulado ? " (anulado)" : "")
                + (comprobantes.Count > 1 ? $" y {comprobantes.Count - 1} más" : "") + (pendientes.Count > 0 ? " · falta contabilizar" : "");
            var ayuda = comprobantes.Count == 1
                ? $"Comprobante {primero.Number} del {primero.Date:dd/MM/yyyy}{(primero.Anulado ? ", anulado" : "")}"
                : $"{comprobantes.Count} comprobantes, del {primero.Date:dd/MM/yyyy} al {comprobantes[^1].Date:dd/MM/yyyy}";
            return new(texto, ayuda, comprobantes.Where(c => c.CanOpen).ToList());
        }
        if (pendientes.Count > 0)
            return new("Pendiente", pendientes.Exists(c => c.Reason == "Rejected")
                ? "Contabilidad lo rechazó: falta corregirlo y volver a enviarlo."
                : "Contabilidad todavía no lo ha registrado.", []);
        return new("No aplica", suyos.FirstOrDefault()?.Reason switch
        {
            "Informational" => "Es informativo: no mueve cuentas o las movió otro módulo.",
            "ZeroValue" => "Sin valor: no hay qué contabilizar.",
            "SameAccounts" => "Entra y sale de las mismas cuentas: no cambia la contabilidad.",
            _ => "Este movimiento no pasa a Contabilidad.",
        }, []);
    }

    // ------------------------------------------------------------------------------------------------- la ventana --

    public EstadoDeCarga Carga { get; } = new();

    /// <summary>Los comprobantes del movimiento que se abrió (más de uno: se elige).</summary>
    public IReadOnlyList<ComprobanteContableDelMovimientoDto> Opciones { get; private set; } = [];

    /// <summary>El que se está viendo; nulo, ventana cerrada.</summary>
    public Guid? Abierto { get; private set; }

    public DetalleDeComprobanteDeMovimientoDto? Detalle { get; private set; }
    public string? Error { get; private set; }
    public bool PuedeAbrirSuPantalla { get; private set; }
    public int Pagina { get; private set; } = 1;
    public int Tamano { get; private set; } = MedidasDelKit.TamanoDePagina;

    public string Titulo => Detalle is { } d ? $"Comprobante {d.Number} · {d.Date:dd/MM/yyyy}{(d.Status == 3 ? " · anulado" : "")}" : "Comprobante";

    /// <summary>De qué son las líneas marcadas, y por qué puede no haber ninguna.</summary>
    public string? Nota => Detalle switch
    {
        null => null,
        { OwnBy: "Product" } d => $"{d.OwnLines} de {d.AllLines} líneas son de {Producto}.",
        { OwnBy: "Person" } d => $"{d.OwnLines} de {d.AllLines} líneas son de la persona consultada; la cuenta no pide el número de {Producto}.",
        _ => $"Ninguna línea lleva el número de {Producto} ni a la persona: el comprobante suma varios en la misma línea.",
    };

    private string Producto => elegido() is { } p ? $"{(p.EsCredito ? "el crédito" : "la cuenta")} {p.Numero}" : "lo consultado";

    public async Task AbrirAsync(IReadOnlyList<ComprobanteContableDelMovimientoDto> comprobantes)
    {
        if (comprobantes.Count == 0 || comprobantes[0].DocumentPublicId is not { } id) return;
        Opciones = comprobantes;
        PuedeAbrirSuPantalla = await permisos.TieneAsync("Accounting.Vouchers.View");
        await VerAsync(id);
    }

    public Task VerAsync(Guid id)
    {
        Abierto = id;
        Detalle = null;
        Pagina = 1;
        return LeerAsync(soloSuyas: null);
    }

    public Task MostrarSoloSuyasAsync(bool solo)
    {
        Pagina = 1;
        return LeerAsync(solo);
    }

    public Task IrAPaginaAsync(int pagina)
    {
        Pagina = pagina;
        return LeerAsync(Detalle?.OnlyOwn);
    }

    public Task CambiarTamanoAsync(int tamano)
    {
        if (tamano == Tamano) return Task.CompletedTask;
        Tamano = tamano;
        Pagina = 1;
        return Abierto is null ? Task.CompletedTask : LeerAsync(Detalle?.OnlyOwn);
    }

    private async Task LeerAsync(bool? soloSuyas)
    {
        if (Abierto is not { } id) return;
        var consulta = ++_consulta;
        using var carga = Carga.Iniciar();
        var r = await contabilidad.DetalleDelComprobanteAsync(id, elegido()?.Numero, persona(), soloSuyas, Pagina, Tamano);
        if (consulta != _consulta) return; // Se cerró o se pidió otra cosa mientras llegaba.
        Error = r.IsSuccess ? null : r.ErrorMessage ?? "No se pudo abrir el comprobante.";
        if (r.IsSuccess) Detalle = r.Value;
    }

    public void Cerrar()
    {
        _consulta++;
        Abierto = null;
        Detalle = null;
        Error = null;
        Opciones = [];
    }
}
