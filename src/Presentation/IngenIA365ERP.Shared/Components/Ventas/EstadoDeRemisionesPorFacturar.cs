using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>
/// La lógica de «Remisiones por facturar» (F8 de la factura de oficina): las que faltan, cuáles se eligieron y por qué no van juntas. Feature 036 (T446): la
/// usan la versión de hoy (<c>RemisionesPorFacturar</c>) y la del kit (<c>RemisionesParaTraer</c>).
/// </summary>
public sealed class EstadoDeRemisionesPorFacturar(VentasClient ventas, INotificationService notification)
{
    private readonly HashSet<Guid> _elegidas = [];

    public EstadoDeCarga Carga { get; } = new();
    public List<ResumenDeVentaDto> Remisiones { get; private set; } = [];
    public int Cuantas => _elegidas.Count;

    public IReadOnlyCollection<ResumenDeVentaDto> Elegidas => Remisiones.Where(r => _elegidas.Contains(r.DocumentPublicId)).ToList();

    /// <summary>Por qué las elegidas no se pueden traer, o nulo.</summary>
    public string? Motivo => FormularioDelCiclo.NoSePuedenFacturarJuntas(Elegidas);

    public bool EstaElegida(ResumenDeVentaDto remision) => _elegidas.Contains(remision.DocumentPublicId);

    public async Task BuscarAsync(Guid? cliente)
    {
        using var carga = Carga.Iniciar();
        var r = await ventas.ListarDocumentosAsync(new FiltroDeVentas
        {
            Class = TextosDeVentas.ClaseRemision, Invoicing = TextosDeVentas.FacturacionPorFacturar, Person = cliente, PageSize = 100,
        });
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las remisiones."); return; }
        Remisiones = [.. r.Value!.Items.Where(x => x.Status == TextosDeVentas.EstadoConfirmado && x.InvoicingState != "Invoiced")];
        if (Remisiones.Count == 1) _elegidas.Add(Remisiones[0].DocumentPublicId);
    }

    public void Alternar(ResumenDeVentaDto remision) => Elegir(remision, !EstaElegida(remision));

    public void Elegir(ResumenDeVentaDto remision, bool elegida)
    {
        if (elegida) _elegidas.Add(remision.DocumentPublicId);
        else _elegidas.Remove(remision.DocumentPublicId);
    }
}
