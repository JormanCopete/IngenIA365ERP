using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;
using static IngenIA365ERP.Shared.Services.Ventas.EnvioDeVentas;

namespace IngenIA365ERP.Shared.Services.Cartera;

/// <summary>
/// Cliente tipado de las corridas masivas de aportes (2026-12-01, pedido del dueño): la actualización de la cuota
/// (<c>/api/lending/contribution-installment-runs</c>) y la apertura de cuentas (<c>/api/lending/contribution-opening-runs</c>), la misma forma con la
/// clase de la corrida. Consultas sin clave; escrituras con su <see cref="ClaveDeOperacion"/>. Sin <c>Authorization</c> a mano. (nuevo)
/// </summary>
public sealed class CorridasDeAportesClient(HttpClient http, CentralAuthClient auth)
{
    public const string RutaDeCuotas = GobiernoDeCarteraClient.Base + "/contribution-installment-runs";
    public const string RutaDeAperturas = GobiernoDeCarteraClient.Base + "/contribution-opening-runs";

    /// <summary>El código del 409 cuando la vista previa cambió entre lo revisado y la confirmación.</summary>
    public const string VistaPreviaCambiada = "Lending.ContributionBulk.PreviewChanged";

    public static string Ruta(int clase) => clase == TextosDeCorridasDeAportes.Apertura ? RutaDeAperturas : RutaDeCuotas;

    public Task<ResultadoDeInventario<OpcionesDeCorridaDeAportesDto>> OpcionesAsync(int clase, CancellationToken ct = default) =>
        Enviar<OpcionesDeCorridaDeAportesDto>(HttpMethod.Get, $"{Ruta(clase)}/options", null, null, ct);

    public Task<ResultadoDeInventario<List<CorridaDeAportesEnListaDto>>> ListarAsync(int clase, Guid? linea = null, string? estado = null, int pagina = 1,
        int tamano = 50, CancellationToken ct = default) =>
        Enviar<List<CorridaDeAportesEnListaDto>>(HttpMethod.Get, ConQuery(Ruta(clase), Query(("creditLinePublicId", Texto(linea)), ("status", estado),
            ("page", Texto(pagina)), ("pageSize", Texto(tamano)))), null, null, ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> CorridaAsync(int clase, Guid corrida, CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Get, $"{Ruta(clase)}/{corrida}", null, null, ct);

    public Task<ResultadoDeInventario<PaginaDeLineasDeAportesDto>> LineasAsync(int clase, Guid corrida, string? estado = null, int pagina = 1, int tamano = 100,
        CancellationToken ct = default) =>
        Enviar<PaginaDeLineasDeAportesDto>(HttpMethod.Get, ConQuery($"{Ruta(clase)}/{corrida}/lines", Query(("status", estado), ("page", Texto(pagina)),
            ("pageSize", Texto(tamano)))), null, null, ct);

    /// <summary>Las cuentas de la corrida en Excel o PDF (la pantalla las guarda con <c>DescargaDeArchivos</c>).</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> ExportarAsync(int clase, Guid corrida, string formato, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Ruta(clase)}/{corrida}/lines/export?format={formato}", $"corrida-de-aportes.{formato}", ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> CrearAsync(int clase, CorridaDeAportesRequest pedido, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Post, Ruta(clase), pedido, clave, ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> CambiarAsync(int clase, Guid corrida, CorridaDeAportesRequest pedido, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Put, $"{Ruta(clase)}/{corrida}", pedido, clave, ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> RecalcularAsync(int clase, Guid corrida, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Post, $"{Ruta(clase)}/{corrida}/preview", null, clave, ct);

    /// <summary>Descarta el borrador o, con motivo, cancela la actualización programada.</summary>
    public Task<ResultadoDeInventario<CorridaDeAportesDto>> DescartarAsync(int clase, Guid corrida, string? motivo, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Post, $"{Ruta(clase)}/{corrida}/discard", new MotivoDeCorridaDeAportesRequest(motivo), clave, ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> ConfirmarAsync(int clase, Guid corrida, string huella, string motivo, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Post, $"{Ruta(clase)}/{corrida}/confirm", new ConfirmacionDeCorridaDeAportesRequest(huella, motivo), clave, ct);

    public Task<ResultadoDeInventario<CorridaDeAportesDto>> DeshacerAsync(Guid corrida, string motivo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<CorridaDeAportesDto>(HttpMethod.Post, $"{RutaDeCuotas}/{corrida}/undo", new MotivoDeCorridaDeAportesRequest(motivo), clave, ct);

    /// <summary>Abre las cuentas de la tanda siguiente de una apertura confirmada.</summary>
    public Task<ResultadoDeInventario<TandaDeAperturaDto>> SiguienteTandaAsync(Guid corrida, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<TandaDeAperturaDto>(HttpMethod.Post, $"{RutaDeAperturas}/{corrida}/next", null, clave, ct);

    /// <summary>Cuántas cuentas de una línea de aportes siguen la cuota de la línea y cuántas tienen una propia.</summary>
    public Task<ResultadoDeInventario<ResumenDeCuotasPropiasDto>> CuotasPropiasAsync(Guid linea, CancellationToken ct = default) =>
        Enviar<ResumenDeCuotasPropiasDto>(HttpMethod.Get, ConQuery($"{RutaDeCuotas}/own-installments", Query(("line", Texto(linea)))), null, null, ct);

    private Task<ResultadoDeInventario<T>> Enviar<T>(HttpMethod metodo, string url, object? cuerpo, ClaveDeOperacion? clave, CancellationToken ct) =>
        EnvioDeVentas.EnviarAsync<T>(http, auth, metodo, url, cuerpo, clave, ct);
}
