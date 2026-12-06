using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using static IngenIA365ERP.Shared.Services.Ventas.EnvioDeVentas;

namespace IngenIA365ERP.Shared.Services.Integraciones;

/// <summary>
/// Cliente tipado de la administración de las integraciones de entrada (feature 033, I3; FR-060 a FR-062): <c>/api/integraciones/admin</c>.
/// Ninguna respuesta trae un secreto salvo las de generarlo, una vez; la pantalla lo muestra y lo olvida. Los enums salen del servidor como
/// número y se mandan como número (las máscaras <c>Scopes</c> y <c>WebhookEvents</c> no tienen un nombre por combinación). La cabecera
/// <c>Authorization</c> la pone el handler (<c>ElTokenDeSesionLoPoneElHandler</c>). (nuevo)
/// </summary>
public sealed class IntegracionesDeEntradaClient(HttpClient http, CentralAuthClient auth)
{
    public const string Base = "/api/integraciones/admin";

    public Task<ResultadoDeInventario<IReadOnlyList<ClienteDeIntegracionDto>>> ClientesAsync(CancellationToken ct = default) =>
        EnviarAsync<IReadOnlyList<ClienteDeIntegracionDto>>(http, auth, HttpMethod.Get, $"{Base}/clients", null, null, ct);

    public Task<ResultadoDeInventario<ClienteDeIntegracionDto>> ClienteAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<ClienteDeIntegracionDto>(http, auth, HttpMethod.Get, $"{Base}/clients/{id}", null, null, ct);

    /// <summary>Crea el cliente y devuelve su primer secreto, que se muestra una sola vez.</summary>
    public Task<ResultadoDeInventario<SecretoNuevoDto>> CrearAsync(ClienteDeIntegracionEntrada c, CancellationToken ct = default) =>
        EnviarAsync<SecretoNuevoDto>(http, auth, HttpMethod.Post, $"{Base}/clients", new
        {
            name = c.Nombre, noticePolicy = c.PoliticaDeAviso, paymentMeansPublicId = c.MedioDePago, scopes = c.Permisos,
            allowedIps = c.IpsPermitidas, rateLimitPerMinute = c.LimitePorMinuto, responsibleUserPublicId = c.Responsable,
        }, null, ct);

    public Task<ResultadoDeInventario<object>> CambiarAsync(Guid id, ClienteDeIntegracionEntrada c, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Put, $"{Base}/clients/{id}", new
        {
            name = c.Nombre, noticePolicy = c.PoliticaDeAviso, paymentMeansPublicId = c.MedioDePago, scopes = c.Permisos,
            allowedIps = c.IpsPermitidas, rateLimitPerMinute = c.LimitePorMinuto, webhookUrl = c.UrlDelWebhook, webhookEvents = c.EventosDelWebhook,
            allowedKinds = c.TiposAdmitidos, collectionPaymentMeansPublicId = c.MedioDeRecaudo, responsibleUserPublicId = c.Responsable,
        }, null, ct);

    /// <summary>
    /// Las personas de la cooperativa, para elegir la responsable del cliente (<c>GET /api/admin/users</c>, con <c>Security.Users.View</c>; sin
    /// él la lista llega vacía y la pantalla lo dice).
    /// </summary>
    public Task<ResultadoDeInventario<PaginaDeInventarioDto<PersonaDeLaCooperativaDto>>> UsuariosAsync(CancellationToken ct = default) =>
        EnviarAsync<PaginaDeInventarioDto<PersonaDeLaCooperativaDto>>(http, auth, HttpMethod.Get, "/api/admin/users?page=1&pageSize=200", null, null, ct);

    /// <param name="estado">1 activo, 2 pausado (<c>InboundClientStatus</c>).</param>
    public Task<ResultadoDeInventario<object>> CambiarEstadoAsync(Guid id, int estado, string motivo, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/clients/{id}/status", new { status = estado, reason = motivo }, null, ct);

    public Task<ResultadoDeInventario<SecretoNuevoDto>> GenerarSecretoAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<SecretoNuevoDto>(http, auth, HttpMethod.Post, $"{Base}/clients/{id}/secrets", null, null, ct);

    public Task<ResultadoDeInventario<object>> RetirarSecretoAsync(Guid id, Guid secreto, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Delete, $"{Base}/clients/{id}/secrets/{secreto}", null, null, ct);

    public Task<ResultadoDeInventario<SecretoDelWebhookDto>> GenerarSecretoDelWebhookAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<SecretoDelWebhookDto>(http, auth, HttpMethod.Post, $"{Base}/clients/{id}/webhook-secret", null, null, ct);

    public Task<ResultadoDeInventario<object>> PonerEquivalenciasAsync(Guid id, IReadOnlyList<EquivalenciaEntrada> equivalencias, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Put, $"{Base}/clients/{id}/service-mappings",
            new
            {
                mappings = equivalencias.Select(e => new
                {
                    externalCode = e.CodigoExterno, servicePublicId = e.Servicio, kind = e.Tipo, miscConceptPublicId = e.Concepto,
                }),
            }, null, ct);

    public Task<ResultadoDeInventario<PaginaDeTransaccionesDto>> TransaccionesAsync(Guid? cliente, DateOnly? desde, DateOnly? hasta, string? estado,
        string? buscar, int pagina, int tamano, CancellationToken ct = default) =>
        EnviarAsync<PaginaDeTransaccionesDto>(http, auth, HttpMethod.Get, ConQuery($"{Base}/transactions", Query(
            ("client", Texto(cliente)), ("desde", Texto(desde)), ("hasta", Texto(hasta?.AddDays(1))), ("estado", estado), ("buscar", buscar),
            ("pagina", Texto(pagina)), ("tamano", Texto(tamano)))), null, null, ct);

    public Task<ResultadoDeInventario<TransaccionEntranteDto>> TransaccionAsync(Guid id, CancellationToken ct = default) =>
        EnviarAsync<TransaccionEntranteDto>(http, auth, HttpMethod.Get, $"{Base}/transactions/{id}", null, null, ct);

    public Task<ResultadoDeInventario<ResultadoDeEntradaDto>> CorregirAsync(Guid id, string? vehiculo, string? placaExterno, string? servicio, string motivo,
        CancellationToken ct = default) =>
        EnviarAsync<ResultadoDeEntradaDto>(http, auth, HttpMethod.Post, $"{Base}/transactions/{id}/correction",
            new { vehiculoReferencia = vehiculo, placaExterno, servicio, reason = motivo }, null, ct);

    public Task<ResultadoDeInventario<ResultadoDeEntradaDto>> ReprocesarAsync(Guid id, string motivo, CancellationToken ct = default) =>
        EnviarAsync<ResultadoDeEntradaDto>(http, auth, HttpMethod.Post, $"{Base}/transactions/{id}/reprocess", new { reason = motivo }, null, ct);

    /// <summary>«Enviar prueba»: un evento <c>prueba</c> firmado al webhook del cliente, en el momento.</summary>
    public Task<ResultadoDeInventario<PruebaDeWebhookDto>> ProbarWebhookAsync(Guid cliente, CancellationToken ct = default) =>
        EnviarAsync<PruebaDeWebhookDto>(http, auth, HttpMethod.Post, $"{Base}/clients/{cliente}/webhook-test", null, null, ct);

    public Task<ResultadoDeInventario<object>> ReenviarWebhookAsync(Guid entrega, string motivo, CancellationToken ct = default) =>
        EnviarAsync<object>(http, auth, HttpMethod.Post, $"{Base}/webhooks/{entrega}/resend", new { reason = motivo }, null, ct);
}

public sealed record SecretoDeClienteDto(Guid PublicId, string Prefix, DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt);

/// <param name="Kind">1 facturación, 2 recaudo (<c>InboundTransactionKind</c>).</param>
public sealed record EquivalenciaDeServicioDto(string ExternalCode, Guid ServicePublicId, string ServiceName, int Kind = 1, Guid? MiscConceptPublicId = null);

/// <summary>Los enums llegan como número: <c>Kind</c> 1 externo, 2 canal; <c>Status</c> 1 activo, 2 pausado; <c>NoticePolicy</c> 0 nunca,
/// 1 siempre, 2 según la petición; <c>Scopes</c> y <c>WebhookEvents</c> son máscaras.</summary>
public sealed record ClienteDeIntegracionDto(
    Guid PublicId,
    string ClientId,
    string Name,
    int Kind,
    int Status,
    int Scopes,
    string? AllowedIps,
    int RateLimitPerMinute,
    int NoticePolicy,
    Guid? PaymentMeansPublicId,
    string? PaymentMeansName,
    int AllowedKinds,
    Guid? CollectionPaymentMeansPublicId,
    string? CollectionPaymentMeansName,
    string? WebhookUrl,
    bool HasWebhookSecret,
    int WebhookEvents,
    IReadOnlyList<SecretoDeClienteDto> Secrets,
    IReadOnlyList<EquivalenciaDeServicioDto> ServiceMappings,
    Guid? ResponsibleUserPublicId = null,
    string? ResponsibleUserName = null);

public sealed record SecretoNuevoDto(Guid ClientPublicId, string ClientId, Guid SecretPublicId, string Secret);

public sealed record SecretoDelWebhookDto(string Secret);

public sealed class ClienteDeIntegracionEntrada
{
    public string Nombre { get; set; } = string.Empty;
    public int PoliticaDeAviso { get; set; }
    public Guid? MedioDePago { get; set; }
    public int Permisos { get; set; } = MascarasDeIntegracion.TodosLosPermisos;
    public string? IpsPermitidas { get; set; }
    public int LimitePorMinuto { get; set; } = 120;
    public string? UrlDelWebhook { get; set; }
    public int EventosDelWebhook { get; set; }
    public int TiposAdmitidos { get; set; } = MascarasDeIntegracion.TipoFacturacion;
    public Guid? MedioDeRecaudo { get; set; }

    /// <summary>La persona a cuyo nombre se crean y confirman las facturas; sin ella lo de facturación queda en revisión.</summary>
    public Guid? Responsable { get; set; }

    public static ClienteDeIntegracionEntrada Desde(ClienteDeIntegracionDto c) => new()
    {
        Nombre = c.Name, PoliticaDeAviso = c.NoticePolicy, MedioDePago = c.PaymentMeansPublicId, Permisos = c.Scopes, IpsPermitidas = c.AllowedIps,
        LimitePorMinuto = c.RateLimitPerMinute, UrlDelWebhook = c.WebhookUrl, EventosDelWebhook = c.WebhookEvents,
        TiposAdmitidos = c.AllowedKinds, MedioDeRecaudo = c.CollectionPaymentMeansPublicId, Responsable = c.ResponsibleUserPublicId,
    };
}

/// <summary>Facturación con <see cref="Servicio"/>; recaudo (<see cref="Tipo"/> 2) con <see cref="Concepto"/>.</summary>
public sealed record EquivalenciaEntrada(string CodigoExterno, Guid Servicio, int Tipo = 1, Guid? Concepto = null);

public sealed record FacturaDeTransaccionDto(Guid PublicId, string? Numero);

public sealed record AvisoDeTransaccionDto(string Estado, string? Motivo);

public sealed record EventoDeTransaccionDto(DateTime En, string Tipo, string? De, string? A, string? Resultado, int? DuracionMs, string? Codigo,
    string? Detalle, string? Actor);

public sealed record TransaccionEntranteDto(
    Guid PublicId,
    string TransactionId,
    string ClientId,
    string ClientName,
    string Estado,
    string? MotivoCodigo,
    string? Motivo,
    DateTime RecibidoEn,
    int Intentos,
    DateTime? ProximoIntento,
    FacturaDeTransaccionDto? Factura,
    AvisoDeTransaccionDto Aviso,
    IReadOnlyList<EventoDeTransaccionDto> Eventos,
    string? Cuerpo,
    string? Correccion,
    IReadOnlyList<EntregaDeWebhookDto>? Webhooks = null,
    string Tipo = "Facturacion",
    FacturaDeTransaccionDto? Recibo = null);

public sealed record EntregaDeWebhookDto(Guid PublicId, string Evento, string Estado, int Intentos, DateTime? ProximoIntento, int? UltimoCodigo,
    DateTime? EntregadoEn, DateTime CreadoEn);

public sealed record PruebaDeWebhookDto(bool Aceptado, int Codigo, int DuracionMs, string? Error);

public sealed record TransaccionEntranteResumenDto(Guid PublicId, string TransactionId, string ClientName, string Estado, string? Motivo,
    DateTime RecibidoEn, int Intentos, string? FacturaNumero, string Aviso, string Tipo = "Facturacion");

public sealed record PaginaDeTransaccionesDto(IReadOnlyList<TransaccionEntranteResumenDto> Items, int Total, int Pagina, int Tamano);

public sealed record ResultadoDeEntradaDto(bool Intentado, string Estado, string? Codigo);

/// <summary>Los valores de las máscaras y los textos de pantalla de los estados que el servidor manda por nombre interno.</summary>
public static class MascarasDeIntegracion
{
    public const int RegistrarPagos = 1, ConsultarTransacciones = 2, TodosLosPermisos = 3;
    public const int EventoFacturado = 1, EventoEnRevision = 2, EventoDetenido = 4, EventoAvisado = 8;
    public const int TipoFacturacion = 1, TipoRecaudo = 2, TodosLosTipos = 3;

    public static string Tipo(string t) => t == "Recaudo" ? "Recaudo" : "Facturación";

    public static string Tipos(int mascara) => mascara switch
    {
        TipoRecaudo => "Recaudo",
        TodosLosTipos => "Facturación y recaudo",
        _ => "Facturación",
    };

    public static string Politica(int p) => p switch { 1 => "Siempre", 2 => "Según la petición", _ => "Nunca" };

    public static string Estado(string e) => e switch
    {
        "Recibido" => "Recibido",
        "Procesando" => "Procesando",
        "Reintentando" => "Reintentando",
        "EnRevision" => "En revisión",
        "Facturado" => "Facturado",
        "Aplicado" => "Aplicado",
        "Detenido" => "Detenido",
        _ => e,
    };

    public static string Aviso(string a) => a switch
    {
        "Pendiente" => "Pendiente",
        "Avisado" => "Avisado",
        "SinAviso" => "Sin aviso",
        "Rechazado" => "Rechazado",
        _ => a,
    };

    /// <summary>Clase CSS del estado: lo que espera a una persona se resalta.</summary>
    public static string ClaseDeEstado(string e) => e is "EnRevision" or "Detenido" ? "texto-alerta" : e is "Facturado" or "Aplicado" ? "texto-apoyo" : "";

    public static bool Reanudable(string e) => e is "EnRevision" or "Detenido";
}
