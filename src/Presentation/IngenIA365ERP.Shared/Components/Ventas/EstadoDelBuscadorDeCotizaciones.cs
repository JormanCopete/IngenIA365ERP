using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>
/// La lógica de «Cargar cotización» (la factura de oficina y el punto de venta): los filtros, la página y la marcada. Feature 036 (T446): la usan la versión
/// de hoy (<c>BuscadorDeCotizaciones</c>) y la del kit (<c>CotizacionesParaCargar</c>).
/// </summary>
public sealed class EstadoDelBuscadorDeCotizaciones(VentasClient ventas, INotificationService notification, System.Action redibujar)
{
    public const int TamanoDePagina = 10;

    /// <summary>Sólo se cargan las confirmadas: el buscador no ofrece borradores ni anuladas.</summary>
    public static readonly IReadOnlyList<(string Valor, string Texto)> Estados =
    [
        (FiltroDeCotizaciones.Confirmada, "Vigentes y vencidas"),
        (FiltroDeCotizaciones.Vigente, "Sólo vigentes"),
        (FiltroDeCotizaciones.Vencida, "Sólo vencidas"),
    ];

    public EstadoDeCarga Carga { get; } = new();
    public FiltroDeCotizaciones Filtro { get; } = new(FiltroDeCotizaciones.Confirmada);
    public List<ResumenDeVentaDto> Halladas { get; private set; } = [];
    public int Pagina { get; private set; } = 1;
    public long Total { get; private set; }
    public Guid? Marcada { get; set; }

    /// <summary>El cliente de la venta (su persona); la casilla decide si sólo se buscan las suyas.</summary>
    public Guid? Cliente { get; set; }

    public bool SoloElCliente { get; set; } = true;

    public bool SoloElClienteActivo => Cliente is not null && SoloElCliente;

    public Task BuscarDesdeElInicioAsync()
    {
        Pagina = 1;
        return BuscarAsync();
    }

    public Task IrAPaginaAsync(int pagina)
    {
        Pagina = Math.Max(1, pagina);
        return BuscarAsync();
    }

    public async Task BuscarAsync()
    {
        using var carga = Carga.Iniciar();
        // Con número se busca en todas las del cliente o no: el número manda.
        var persona = SoloElClienteActivo && Filtro.Numero is null ? Cliente : null;
        var r = await ventas.ListarDocumentosAsync(Filtro.ParaLaApi(Pagina, TamanoDePagina, persona));
        Halladas = r.IsSuccess ? [.. r.Value!.Items] : [];
        Total = r.IsSuccess ? r.Value!.TotalCount : 0;
        Marcada = Halladas.Count == 1 ? Halladas[0].DocumentPublicId : Marcada;
        if (!r.IsSuccess) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las cotizaciones.");
        redibujar();
    }

    /// <summary>Marca la que se va a cargar; falso si no se puede (la pantalla está ocupada o no está confirmada).</summary>
    public bool SePuedeCargar(ResumenDeVentaDto cotizacion, bool ocupado)
    {
        if (ocupado || cotizacion.Status != TextosDeVentas.EstadoConfirmado) return false;
        Marcada = cotizacion.DocumentPublicId;
        return true;
    }

    public static bool EstaVencida(ResumenDeVentaDto c, DateOnly? fecha) => c.ValidUntil is { } v && v < (fecha ?? DateOnly.FromDateTime(DateTime.Today));

    /// <summary>Si sigue vigente a la fecha de la venta.</summary>
    public static string Vigencia(ResumenDeVentaDto c, DateOnly? fecha) =>
        c.Status != TextosDeVentas.EstadoConfirmado ? TextosDeVentas.EstadoDeCotizacion(c.Status, c.ValidUntil, fecha ?? DateOnly.FromDateTime(DateTime.Today))
        : c.ValidUntil is { } hasta ? (EstaVencida(c, fecha) ? $"Vencida el {hasta:dd/MM/yyyy} (precios de hoy)" : $"Vigente hasta {hasta:dd/MM/yyyy}") : "—";
}
