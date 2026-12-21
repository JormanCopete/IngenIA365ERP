using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;
using static IngenIA365ERP.Shared.Services.Ventas.EnvioDeVentas;

namespace IngenIA365ERP.Shared.Services.Cartera;

/// <summary>
/// Cliente tipado de las notas de ajuste de cartera (2026-12-04, feature 035), en <c>/api/lending/adjustments</c>: la nota, sus motivos, las cuentas que puede
/// usar, lo que la grilla ofrece de una persona y la guía del plano. Consultas sin clave; escrituras con su <see cref="ClaveDeOperacion"/>. Sin
/// <c>Authorization</c> a mano. (nuevo)
/// </summary>
public sealed class NotasDeAjusteClient(HttpClient http, CentralAuthClient auth)
{
    public const string Ruta = GobiernoDeCarteraClient.Base + "/adjustments";

    /// <summary>La ruta base del plano para <c>ImportarPlantilla</c>.</summary>
    public const string RutaDelPlano = Ruta + "/plano";

    /// <summary>
    /// 2026-12-09 (entrega E): los saldos para digitar las líneas contables, los mismos del comprobante con el permiso de las notas; las ventanas de
    /// Contabilidad los leen con <c>ContabilidadClient.FuenteEn(RutaDeSaldos)</c>.
    /// </summary>
    public const string RutaDeSaldos = Ruta + "/accounting/entry-balances";

    /// <summary>El código del 409 cuando la nota cambió entre lo revisado y lo que se envía o aprueba.</summary>
    public const string VistaCambiada = "Lending.Adjustment.PreviewChanged";

    public Task<ResultadoDeInventario<List<NotaDeAjusteEnListaDto>>> ListarAsync(string? estado = null, DateOnly? desde = null, DateOnly? hasta = null,
        string? buscar = null, CancellationToken ct = default) =>
        Enviar<List<NotaDeAjusteEnListaDto>>(HttpMethod.Get, ConQuery(Ruta, Query(("status", estado), ("from", desde?.ToString("yyyy-MM-dd")),
            ("to", hasta?.ToString("yyyy-MM-dd")), ("search", buscar))), null, null, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> NotaAsync(Guid nota, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Get, $"{Ruta}/{nota}", null, null, ct);

    public Task<ResultadoDeInventario<OpcionesDePersonaEnAjusteDto>> OpcionesDePersonaAsync(Guid persona, CancellationToken ct = default) =>
        Enviar<OpcionesDePersonaEnAjusteDto>(HttpMethod.Get, $"{Ruta}/persons/{persona}/options", null, null, ct);

    /// <summary>2026-12-09 (entrega E): los tipos de documento cruce activos de Contabilidad, para el cruce de las líneas contables.</summary>
    public Task<ResultadoDeInventario<List<Contabilidad.TipoCruceDto>>> TiposDeCruceAsync(CancellationToken ct = default) =>
        Enviar<List<Contabilidad.TipoCruceDto>>(HttpMethod.Get, $"{Ruta}/accounting/cross-types", null, null, ct);

    /// <summary>2026-12-20: <paramref name="fecha"/> es la fecha valor de la nota (Ajustes.CualquierCuentaDelPlan se lee a esa fecha); sin ella, hoy.</summary>
    public Task<ResultadoDeInventario<List<CuentaDeAjusteDto>>> CuentasAsync(string? buscar, int cuantas = 50, CancellationToken ct = default, DateOnly? fecha = null) =>
        Enviar<List<CuentaDeAjusteDto>>(HttpMethod.Get, ConQuery($"{Ruta}/accounts", Query(("search", buscar), ("take", Texto(cuantas)),
            ("date", fecha?.ToString("yyyy-MM-dd")))), null, null, ct);

    /// <summary>2026-12-08 (entrega D): el detalle de un crédito de la persona (saldos por concepto y cuotas), para la ventana de estado de cuenta.</summary>
    public Task<ResultadoDeInventario<DetalleDeObligacionDto>> DetalleDeCreditoAsync(Guid persona, Guid credito, CancellationToken ct = default) =>
        Enviar<DetalleDeObligacionDto>(HttpMethod.Get, $"{Ruta}/persons/{persona}/loans/{credito}", null, null, ct);

    /// <summary>2026-12-08 (entrega D): revisa una línea sin guardar (las reglas de la cuenta, como en Comprobantes); vacío = está bien.</summary>
    public Task<ResultadoDeInventario<List<ProblemaDeNotaDeAjusteDto>>> ValidarLineaAsync(Guid nota, LineaDeNotaDeAjusteRequest linea, CancellationToken ct = default) =>
        Enviar<List<ProblemaDeNotaDeAjusteDto>>(HttpMethod.Post, $"{Ruta}/{nota}/lines/validate", linea, null, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> CrearAsync(EncabezadoDeNotaDeAjusteRequest pedido, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, Ruta, pedido, clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> CambiarEncabezadoAsync(Guid nota, EncabezadoDeNotaDeAjusteRequest pedido, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Put, $"{Ruta}/{nota}", pedido, clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> GuardarLineasAsync(Guid nota, IReadOnlyList<LineaDeNotaDeAjusteRequest> lineas, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Put, $"{Ruta}/{nota}/lines", new LineasDeNotaDeAjusteRequest(lineas), clave, ct);

    public Task<ResultadoDeInventario<RevisionDeNotaDeAjusteDto>> RevisarAsync(Guid nota, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<RevisionDeNotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/review", null, clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> EnviarAAprobarAsync(Guid nota, string huella, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/submit", new HuellaDeNotaDeAjusteRequest(huella), clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> AprobarAsync(Guid nota, string huella, string? motivo, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/approve", new HuellaDeNotaDeAjusteRequest(huella, motivo), clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> RechazarAsync(Guid nota, string huella, string motivo, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/reject", new HuellaDeNotaDeAjusteRequest(huella, motivo), clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> RetirarAsync(Guid nota, string motivo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/withdraw", new MotivoDeNotaDeAjusteRequest(motivo), clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> AnularAsync(Guid nota, string motivo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/void", new MotivoDeNotaDeAjusteRequest(motivo), clave, ct);

    public Task<ResultadoDeInventario<NotaDeAjusteDto>> DescartarAsync(Guid nota, string motivo, ClaveDeOperacion clave, CancellationToken ct = default) =>
        Enviar<NotaDeAjusteDto>(HttpMethod.Post, $"{Ruta}/{nota}/discard", new MotivoDeNotaDeAjusteRequest(motivo), clave, ct);

    public Task<ResultadoDeInventario<List<MotivoDeAjusteDto>>> MotivosAsync(bool incluirInactivos = false, CancellationToken ct = default) =>
        Enviar<List<MotivoDeAjusteDto>>(HttpMethod.Get, ConQuery($"{Ruta}/reasons", Query(("includeInactive", incluirInactivos ? "true" : null))), null, null,
            ct);

    public Task<ResultadoDeInventario<MotivoDeAjusteDto>> GuardarMotivoAsync(Guid? motivo, MotivoDeAjusteRequest pedido, ClaveDeOperacion clave,
        CancellationToken ct = default) =>
        motivo is { } id
            ? Enviar<MotivoDeAjusteDto>(HttpMethod.Put, $"{Ruta}/reasons/{id}", pedido, clave, ct)
            : Enviar<MotivoDeAjusteDto>(HttpMethod.Post, $"{Ruta}/reasons", pedido, clave, ct);

    /// <summary>La guía del plano: los pasos y las columnas, para mostrarlos en la ventana.</summary>
    public Task<ResultadoDeInventario<GuiaDePlantillaDto>> GuiaDelPlanoAsync(CancellationToken ct = default) =>
        Enviar<GuiaDePlantillaDto>(HttpMethod.Get, $"{RutaDelPlano}/guide", null, null, ct);

    /// <summary>La guía del plano en PDF (la pantalla la guarda con <c>DescargaDeArchivos</c>).</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> GuiaDelPlanoEnPdfAsync(CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{RutaDelPlano}/guide.pdf?download=true", "guia-notas-de-ajuste.pdf", ct);

    /// <summary>2026-12-10 (pedido del dueño): la nota impresa en PDF, en cualquier estado (la pantalla la guarda con <c>DescargaDeArchivos</c>).</summary>
    public Task<InvitationApiResult<ArchivoDescargado>> ImprimirAsync(Guid nota, string numero, CancellationToken ct = default) =>
        EnvioDeVentas.DescargarAsync(http, auth, $"{Ruta}/{nota}/print", $"nota-de-ajuste-{numero}.pdf", ct);

    private Task<ResultadoDeInventario<T>> Enviar<T>(HttpMethod metodo, string url, object? cuerpo, ClaveDeOperacion? clave, CancellationToken ct) =>
        EnvioDeVentas.EnviarAsync<T>(http, auth, metodo, url, cuerpo, clave, ct);
}
