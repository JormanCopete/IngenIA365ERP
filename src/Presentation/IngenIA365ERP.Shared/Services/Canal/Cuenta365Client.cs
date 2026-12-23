using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using static IngenIA365ERP.Shared.Services.Ventas.EnvioDeVentas;

namespace IngenIA365ERP.Shared.Services.Canal;

/// <summary>
/// Cliente tipado de lo que el maestro decide de Cuenta365 (feature 039, T026; contracts/opciones.md §C): qué opciones tiene disponibles cada
/// cooperativa y qué enlaces y páginas van en las zonas pública y personal. La cabecera <c>Authorization</c> la pone el handler
/// (<c>ElTokenDeSesionLoPoneElHandler</c>).
/// </summary>
public sealed class Cuenta365Client(HttpClient http, CentralAuthClient auth)
{
    private const string Plataforma = "/api/saas/channel-platform-options";

    public Task<ResultadoDeInventario<IReadOnlyList<DisponibilidadDeOpcionDto>>> DisponibilidadAsync(Guid cooperativa, CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<DisponibilidadDeOpcionDto>>(http, auth, HttpMethod.Get, $"/api/saas/tenants/{cooperativa}/channel-options", null, null, ct);

    public Task<ResultadoDeInventario<object>> CambiarDisponibilidadAsync(Guid cooperativa, string codigo, bool disponible, string motivo, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Put, $"/api/saas/tenants/{cooperativa}/channel-options/{Uri.EscapeDataString(codigo)}",
            new { available = disponible, reason = motivo }, null, ct);

    public Task<ResultadoDeInventario<IReadOnlyList<OpcionDePlataformaDto>>> DePlataformaAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<OpcionDePlataformaDto>>(http, auth, HttpMethod.Get, Plataforma, null, null, ct);

    /// <summary>Crea o cambia: el identificador lo pone la pantalla, así repetir el envío no crea otra.</summary>
    public Task<ResultadoDeInventario<object>> GuardarDePlataformaAsync(Guid opcion, OpcionDePlataformaRequest r, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Put, $"{Plataforma}/{opcion}", r, null, ct);

    public Task<ResultadoDeInventario<object>> RetirarDePlataformaAsync(Guid opcion, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Delete, $"{Plataforma}/{opcion}", null, null, ct);
}
