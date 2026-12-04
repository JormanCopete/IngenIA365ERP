using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Services.Tesoreria;

/// <summary>Cliente tipado de la bandeja única de órdenes de pago y su cadena de regiros (feature 015, US10, T0147; contracts/api.md §10). (nuevo)</summary>
public sealed class OrdenesClient(HttpClient http, CentralAuthClient auth)
{
    private const string Base = "/api/treasury/payment-orders";

    public Task<ResultadoDeInventario<IReadOnlyList<OrdenDePagoDto>>> OrdenesAsync(int? estado = null, int? origen = null, string? buscar = null,
        CancellationToken ct = default) =>
        Get<IReadOnlyList<OrdenDePagoDto>>(EnvioDeVentas.ConQuery(Base, EnvioDeVentas.Query(("state", EnvioDeVentas.Texto(estado)),
            ("origin", EnvioDeVentas.Texto(origen)), ("search", string.IsNullOrWhiteSpace(buscar) ? null : buscar.Trim()))), ct);

    public Task<ResultadoDeInventario<OrdenDePagoDto>> OrdenAsync(Guid orden, CancellationToken ct = default) => Get<OrdenDePagoDto>($"{Base}/{orden}", ct);

    /// <summary>Feature 034: el recorrido de la orden (lotes, archivos, resultados y comprobante) con quién hizo cada paso.</summary>
    public Task<ResultadoDeInventario<RecorridoDelPagoDto>> RecorridoAsync(Guid orden, CancellationToken ct = default) =>
        Get<RecorridoDelPagoDto>($"{Base}/{orden}/trace", ct);

    public Task<ResultadoDeInventario<IReadOnlyList<OrdenDePagoDto>>> CadenaAsync(Guid orden, CancellationToken ct = default) =>
        Get<IReadOnlyList<OrdenDePagoDto>>($"{Base}/{orden}/chain", ct);

    public Task<ResultadoDeInventario<OrdenDePagoDto>> RevalidarAsync(Guid orden, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<OrdenDePagoDto>(http, auth, HttpMethod.Post, $"{Base}/{orden}/revalidate", null, clave, ct);

    /// <summary>D-a (FR-229): completa la cuenta destino de una orden que llegó sin ella con una cuenta registrada y activa del beneficiario.</summary>
    public Task<ResultadoDeInventario<OrdenDePagoDto>> CompletarDestinoAsync(Guid orden, CompletarDestinoRequest request, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<OrdenDePagoDto>(http, auth, HttpMethod.Post, $"{Base}/{orden}/destination", request, clave, ct);

    /// <summary>D-a (FR-229): pasa a cheque una orden que llegó sin cuenta destino.</summary>
    public Task<ResultadoDeInventario<OrdenDePagoDto>> PagarConChequeAsync(Guid orden, MotivoDeOrdenRequest request, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<OrdenDePagoDto>(http, auth, HttpMethod.Post, $"{Base}/{orden}/pay-by-check", request, clave, ct);

    /// <summary>2026-11-15: cambia la fecha programada de pago de una orden recibida, pendiente o lista que no está en un lote.</summary>
    public Task<ResultadoDeInventario<OrdenDePagoDto>> ReprogramarAsync(Guid orden, ReprogramarOrdenRequest request, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<OrdenDePagoDto>(http, auth, HttpMethod.Post, $"{Base}/{orden}/reschedule", request, clave, ct);

    /// <summary>2026-11-15: agrupa órdenes de la misma persona en una sola agrupadora; devuelve la agrupadora.</summary>
    public Task<ResultadoDeInventario<OrdenDePagoDto>> AgruparAsync(AgruparOrdenesRequest request, ClaveDeOperacion clave, CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<OrdenDePagoDto>(http, auth, HttpMethod.Post, $"{Base}/group", request, clave, ct);

    /// <summary>2026-11-15: deshace una agrupación que todavía no entró a un lote; devuelve las órdenes liberadas.</summary>
    public Task<ResultadoDeInventario<IReadOnlyList<OrdenDePagoDto>>> DesagruparAsync(Guid agrupadora, MotivoDeOrdenRequest request, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        EnvioDeVentas.EnviarAsync<IReadOnlyList<OrdenDePagoDto>>(http, auth, HttpMethod.Post, $"{Base}/{agrupadora}/ungroup", request, clave, ct);

    private Task<ResultadoDeInventario<T>> Get<T>(string url, CancellationToken ct) => EnvioDeVentas.EnviarAsync<T>(http, auth, HttpMethod.Get, url, null, null, ct);
}
