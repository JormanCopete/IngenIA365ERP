using System.Net.Http.Headers;
using System.Net.Http.Json;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// Feature 039: las facturas anteriores del proveedor (digitarlas, corregirlas y descartarlas), cómo va la nota de las devoluciones y la lectura del XML de
/// una nota crédito. La devolución y la nota contra una factura anterior van por el ciclo común, con <c>priorInvoiceLinePublicId</c> en sus líneas. (nuevo)
/// </summary>
public sealed partial class ComprasClient
{
    private const string Anteriores = Base + "/prior-invoices";

    public Task<ResultadoDeInventario<PaginaDeInventarioDto<ResumenDeFacturaAnteriorDto>>> ListarFacturasAnterioresAsync(Guid proveedor, CancellationToken ct = default) =>
        EnviarAsync<PaginaDeInventarioDto<ResumenDeFacturaAnteriorDto>>(HttpMethod.Get,
            InventarioClient.ConQuery(Anteriores, InventarioClient.Query(("supplierPersonPublicId", proveedor.ToString()), ("page", "1"), ("pageSize", "100"))), null, null, ct);

    public Task<ResultadoDeInventario<FacturaAnteriorDto>> ObtenerFacturaAnteriorAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<FacturaAnteriorDto>(HttpMethod.Get, $"{Anteriores}/{id}", null, null, ct);

    public Task<ResultadoDeInventario<TarifasDeFacturaAnteriorDto>> TarifasDeFacturaAnteriorAsync(DateOnly? emision, CancellationToken ct = default) =>
        EnviarAsync<TarifasDeFacturaAnteriorDto>(HttpMethod.Get,
            InventarioClient.ConQuery($"{Anteriores}/tax-options", InventarioClient.Query(("issueDate", emision?.ToString("yyyy-MM-dd")))), null, null, ct);

    public Task<ResultadoDeInventario<FacturaAnteriorDto>> GuardarFacturaAnteriorAsync(Guid? id, FacturaAnteriorRequest request, ClaveDeOperacion clave, CancellationToken ct = default) =>
        id is { } existente
            ? EnviarAsync<FacturaAnteriorDto>(HttpMethod.Put, $"{Anteriores}/{existente}", request, clave, ct)
            : EnviarAsync<FacturaAnteriorDto>(HttpMethod.Post, Anteriores, request, clave, ct);

    public Task<ResultadoDeInventario<EmptyResponse>> DescartarFacturaAnteriorAsync(Guid id, string motivo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnviarAsync<EmptyResponse>(HttpMethod.Post, $"{Anteriores}/{id}/discard", new MotivoDeInventarioRequest(motivo), clave, ct);

    /// <summary>A cuáles de estas devoluciones les falta la nota (una página de la lista).</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<EstadoDeLaNotaDeDevolucionDto>>> EstadoDeLasNotasAsync(IEnumerable<Guid> devoluciones, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<EstadoDeLaNotaDeDevolucionDto>>(HttpMethod.Get,
            InventarioClient.ConQuery($"{Rutas.Devoluciones}/credit-status", InventarioClient.Query(("ids", string.Join(',', devoluciones)))), null, null, ct);

    /// <summary>Lee la nota crédito del XML del proveedor. Es una consulta: el archivo no se guarda.</summary>
    public Task<ResultadoDeInventario<PrellenadoDeNotaDto>> PrellenarNotaAsync(string nombre, byte[] contenido, CancellationToken ct = default) =>
        LeerArchivoAsync<PrellenadoDeNotaDto>($"{Rutas.Notas}/prefill", nombre, contenido, ct);
}
