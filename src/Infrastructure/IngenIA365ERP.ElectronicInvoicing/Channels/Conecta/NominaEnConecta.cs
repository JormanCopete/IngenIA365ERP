using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using IngenIA365ERP.Application.ElectronicInvoicing.Canonical;
using IngenIA365ERP.Application.ElectronicInvoicing.Channels;
using IngenIA365ERP.Application.Payroll.ElectronicPayroll;
using IngenIA365ERP.Domain.Enums.Dian;
using Microsoft.Extensions.Logging;

namespace IngenIA365ERP.ElectronicInvoicing.Channels.Conecta;

/// <summary>
/// La nómina electrónica por IngenIA Conecta. Usa lo que ya tiene el canal de facturación —la lista blanca de extremos, la credencial de la
/// cooperativa y los clientes HTTP de <c>CONECTA</c> y <c>CONECTA-PRUEBAS</c>— sin tocar su emisión. La entrega va por el cliente sin
/// reintentos: quien reintenta es la cola del ERP, siempre con la misma <c>Idempotency-Key</c>. Antes de entregar comprueba que la cooperativa
/// esté en Conecta en el mismo ambiente: pruebas y producción no se mezclan.
/// </summary>
public sealed class NominaEnConecta(
    ICanalesDeEmision canales, ICredencialesDeCanal credenciales, IHttpClientFactory http, TokensDeConecta tokens, ILogger<NominaEnConecta> logger)
    : IElectronicPayrollGateway
{
    private sealed record Sesion(string Canal, Uri Extremo, Guid Tenant, string ClientId, string ClientSecret);

    private static string CodigoDe(DianEnvironment ambiente) =>
        ambiente == DianEnvironment.Production ? EsquemaDelCanonico.CanalConecta : EsquemaDelCanonico.CanalConectaPruebas;

    private CanalConecta? CanalDe(DianEnvironment ambiente)
    {
        var codigo = CodigoDe(ambiente);
        return canales.Codigos.Contains(codigo, StringComparer.OrdinalIgnoreCase) ? canales.Resolver(codigo) as CanalConecta : null;
    }

    public IReadOnlyList<string> Endpoints(DianEnvironment environment) => CanalDe(environment)?.Extremos ?? [];

    public async Task<PayrollGatewayResult> IssueAsync(PayrollGatewayTarget target, bool adjustment, string bodyJson, string idempotencyKey, CancellationToken ct)
    {
        var (sesion, problema) = await PrepararAsync(target, ct);
        if (sesion is null) return NoDisponible(problema!);

        // Nada ha salido todavía: una falla aquí no deja dudas.
        var tenant = await LeerAsync<TenantConecta>(sesion, $"/v1/tenants/{sesion.Tenant:D}", ct);
        if (tenant.Falla is { } falla) return falla;
        if (!TraductorDeResultadosConecta.MismoAmbiente(target.Environment, tenant.Valor!.Environment))
            return new PayrollGatewayResult(PayrollGatewayOutcome.Correctable, Messages:
                [$"La cooperativa en Conecta está en {tenant.Valor.Environment} y el documento es de {TraductorDeResultadosConecta.Ambiente(target.Environment)}: no se envió."]);

        HttpResponseMessage? respuesta;
        string? sinToken;
        try
        {
            (respuesta, sinToken) = await EnviarAsync(sesion, emision: true, () =>
            {
                var m = new HttpRequestMessage(HttpMethod.Post, new Uri(sesion.Extremo, adjustment ? "/v1/payroll-adjustments" : "/v1/payrolls"))
                {
                    Content = new StringContent(bodyJson, Encoding.UTF8, "application/json"),
                };
                m.Headers.Add("Idempotency-Key", idempotencyKey);
                return m;
            }, ct);
        }
        catch (Exception ex) when (DeTransporte(ex, ct))
        {
            Registrar("entregar", null, ex);
            return NoDisponible("No se recibió respuesta de Conecta al entregar el documento; se reintenta con la misma clave.", pudoLlegar: !NoSalio(ex));
        }
        if (sinToken is not null) return NoDisponible(sinToken);

        using (respuesta)
        {
            Registrar("entregar", (int)respuesta!.StatusCode);
            if (!respuesta.IsSuccessStatusCode) return await DeErrorAsync(respuesta, entrega: true, ct);
            var emitida = await LeerCuerpoAsync<EmisionDeNominaConecta>(respuesta, ct);
            if (emitida is null || emitida.Id == Guid.Empty || string.IsNullOrWhiteSpace(emitida.DocumentNumber))
                return NoDisponible("Conecta recibió el documento pero respondió algo ilegible; se reintenta con la misma clave.", pudoLlegar: true, (int)respuesta.StatusCode);
            return new PayrollGatewayResult(PayrollGatewayOutcome.Ok, (int)respuesta.StatusCode, new PayrollServiceDocument(
                emitida.Id, emitida.DocumentNumber.Trim(), emitida.Cune, emitida.QrUrl, Estado(emitida.Status), emitida.Status, Ambiente(emitida.Environment),
                TotalAccrued: emitida.TotalEarnings, TotalDeductions: emitida.TotalDeductions));
        }
    }

    public async Task<PayrollGatewayResult> GetAsync(PayrollGatewayTarget target, Guid documentId, CancellationToken ct)
    {
        var (sesion, problema) = await PrepararAsync(target, ct);
        if (sesion is null) return NoDisponible(problema!);
        var r = await LeerAsync<DetalleConecta>(sesion, $"/v1/documents/{documentId:D}", ct);
        if (r.Falla is { } falla) return falla.HttpStatus == 404 ? falla with { Outcome = PayrollGatewayOutcome.NotFound } : falla;
        if (r.Valor!.Document is not { } d) return NoDisponible("Conecta respondió la consulta sin el documento.", estado: r.Estado);
        DateOnly? fecha = DateOnly.TryParseExact(d.IssueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;
        return new PayrollGatewayResult(PayrollGatewayOutcome.Ok, r.Estado, new PayrollServiceDocument(
            d.Id, d.DocumentNumber.Trim(), d.UniqueCode, d.QrUrl, Estado(d.Status), d.Status, Ambiente(d.Environment), fecha, d.DianStatusCode, d.DianStatusMessage));
    }

    public async Task<PayrollFileResult> DownloadAsync(PayrollGatewayTarget target, Guid documentId, PayrollServiceFile file, CancellationToken ct)
    {
        var (sesion, _) = await PrepararAsync(target, ct);
        if (sesion is null) return new PayrollFileResult(PayrollGatewayOutcome.Unavailable);
        var ruta = file switch { PayrollServiceFile.SignedXml => "xml", PayrollServiceFile.DianResponse => "dian-response", _ => "pdf" };
        try
        {
            var (respuesta, sinToken) = await EnviarAsync(sesion, emision: false,
                () => new HttpRequestMessage(HttpMethod.Get, new Uri(sesion.Extremo, $"/v1/documents/{documentId:D}/{ruta}")), ct);
            if (sinToken is not null) return new PayrollFileResult(PayrollGatewayOutcome.Unavailable);
            using (respuesta)
            {
                if (respuesta!.StatusCode == HttpStatusCode.NotFound) return new PayrollFileResult(PayrollGatewayOutcome.NotFound);
                if (!respuesta.IsSuccessStatusCode) return new PayrollFileResult(PayrollGatewayOutcome.Unavailable);
                var bytes = await respuesta.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length == 0
                    ? new PayrollFileResult(PayrollGatewayOutcome.NotFound)
                    : new PayrollFileResult(PayrollGatewayOutcome.Ok, bytes, respuesta.Content.Headers.ContentType?.MediaType);
            }
        }
        catch (Exception ex) when (DeTransporte(ex, ct))
        {
            Registrar("descargar", null, ex);
            return new PayrollFileResult(PayrollGatewayOutcome.Unavailable);
        }
    }

    public async Task<PayrollGatewayCheck> CheckAsync(PayrollGatewayTarget target, CancellationToken ct)
    {
        var (sesion, problema) = await PrepararAsync(target, ct);
        if (sesion is null) return new PayrollGatewayCheck(false, problema!, [problema!]);
        var r = await LeerAsync<TenantConecta>(sesion, $"/v1/tenants/{sesion.Tenant:D}", ct);
        if (r.Falla is { } falla) return new PayrollGatewayCheck(false, falla.Message, falla.Messages ?? []);
        var t = r.Valor!;
        var problemas = new List<string>();
        if (!TraductorDeResultadosConecta.MismoAmbiente(target.Environment, t.Environment))
            problemas.Add($"La cooperativa en Conecta está en {t.Environment} y aquí se eligió {TraductorDeResultadosConecta.Ambiente(target.Environment)}.");
        // MissingToIssue es de las facturas, que pueden ir por otro canal: no dice si la nómina puede salir.
        if (t.MissingForPayroll is null) problemas.Add("Esta versión de Conecta no informa si la nómina electrónica está lista: hay que actualizarla.");
        else problemas.AddRange(t.MissingForPayroll.Select(m => $"Conecta dice que le falta para la nómina: {m}"));
        return new PayrollGatewayCheck(problemas.Count == 0, $"{t.LegalName} · NIT {t.Nit} · {t.Environment}", problemas);
    }

    // ------------------------------------------------------------------------------------------ transporte --

    private async Task<(Sesion?, string?)> PrepararAsync(PayrollGatewayTarget target, CancellationToken ct)
    {
        if (CanalDe(target.Environment) is not { } canal || canal.ExtremoDe(target.EndpointKey.Trim()) is not { } extremo)
            return (null, $"El servicio «{target.EndpointKey}» no está habilitado en esta instalación para el ambiente {(target.Environment == DianEnvironment.Production ? "de producción" : "de pruebas")}.");
        var credencial = await credenciales.ResolverAsync(canal.ChannelCode, ct);
        if (credencial.IsFailure) return (null, credencial.Error.Message);
        var valores = credencial.Value.Valores;
        if (!valores.TryGetValue(CanalConecta.CampoClientId, out var id) || string.IsNullOrWhiteSpace(id)
            || !valores.TryGetValue(CanalConecta.CampoClientSecret, out var secreto) || string.IsNullOrWhiteSpace(secreto))
            return (null, "Falta la credencial de Conecta (clientId y clientSecret) en el secreto de la cooperativa.");
        return (new Sesion(canal.ChannelCode, extremo, target.TenantId, id.Trim(), secreto), null);
    }

    /// <summary>Con el token; ante un 401 lo renueva una vez y repite: esa petición no fue aceptada.</summary>
    private async Task<(HttpResponseMessage?, string? SinToken)> EnviarAsync(Sesion sesion, bool emision, Func<HttpRequestMessage> crear, CancellationToken ct)
    {
        var cliente = http.CreateClient(emision ? DependencyInjection.ClienteDeEmision(sesion.Canal) : DependencyInjection.ClienteDeConsulta(sesion.Canal));
        var deAcceso = http.CreateClient(DependencyInjection.ClienteDeConsulta(sesion.Canal));
        for (var intento = 0; ; intento++)
        {
            var acceso = await tokens.ObtenerAsync(deAcceso, sesion.Extremo, sesion.ClientId, sesion.ClientSecret, renovar: intento > 0, ct);
            if (!acceso.Exito) return (null, acceso.Falla);
            using var peticion = crear();
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);
            peticion.Headers.Add("X-Tenant-Id", sesion.Tenant.ToString("D"));
            var respuesta = await cliente.SendAsync(peticion, ct);
            if (respuesta.StatusCode != HttpStatusCode.Unauthorized || intento > 0) return (respuesta, null);
            respuesta.Dispose();
        }
    }

    private async Task<(T? Valor, int? Estado, PayrollGatewayResult? Falla)> LeerAsync<T>(Sesion sesion, string ruta, CancellationToken ct) where T : class
    {
        try
        {
            var (respuesta, sinToken) = await EnviarAsync(sesion, emision: false, () => new HttpRequestMessage(HttpMethod.Get, new Uri(sesion.Extremo, ruta)), ct);
            if (sinToken is not null) return (null, null, NoDisponible(sinToken));
            using (respuesta)
            {
                var estado = (int)respuesta!.StatusCode;
                if (!respuesta.IsSuccessStatusCode) return (null, estado, await DeErrorAsync(respuesta, entrega: false, ct));
                return await LeerCuerpoAsync<T>(respuesta, ct) is { } valor ? (valor, estado, null) : (null, estado, NoDisponible("Conecta respondió algo ilegible.", estado: estado));
            }
        }
        catch (Exception ex) when (DeTransporte(ex, ct))
        {
            Registrar("consultar", null, ex);
            return (null, null, NoDisponible("No se pudo consultar a Conecta; se vuelve a intentar."));
        }
    }

    private static async Task<T?> LeerCuerpoAsync<T>(HttpResponseMessage respuesta, CancellationToken ct) where T : class
    {
        try
        {
            return await respuesta.Content.ReadFromJsonAsync<T>(JsonDeConecta.Opciones, ct);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException || DeTransporte(ex, ct))
        {
            return null;
        }
    }

    /// <summary>400, 404, 409 y 422 los corrige una persona; la credencial, el límite y las caídas se reintentan.</summary>
    private static async Task<PayrollGatewayResult> DeErrorAsync(HttpResponseMessage respuesta, bool entrega, CancellationToken ct)
    {
        var estado = (int)respuesta.StatusCode;
        string? cuerpo = null;
        try
        {
            cuerpo = await respuesta.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when (DeTransporte(ex, ct))
        {
            // El código ya dice qué pasó.
        }
        var p = ProblemaConecta.Leer(cuerpo);
        var mensajes = new List<string>();
        if (!string.IsNullOrWhiteSpace(p?.Detail)) mensajes.Add(p.Detail);
        mensajes.AddRange(p?.Errores ?? []);
        if (mensajes.Count == 0) mensajes.Add(p?.Title ?? $"Conecta respondió HTTP {estado.ToString(CultureInfo.InvariantCulture)}.");
        if (p?.RuleIds is { Count: > 0 } reglas) mensajes.Add($"Reglas: {string.Join(", ", reglas)}.");
        if (estado is 401 or 403) mensajes.Insert(0, "Conecta no aceptó la credencial de la cooperativa: avise a quien administra la plataforma.");
        var pasajero = estado is 401 or 403 or 408 or 425 or 429 or >= 500;
        return new PayrollGatewayResult(pasajero ? PayrollGatewayOutcome.Unavailable : PayrollGatewayOutcome.Correctable, estado, Messages: mensajes,
            MayHaveBeenReceived: entrega && estado is 408 or >= 500);
    }

    private static PayrollGatewayResult NoDisponible(string texto, bool pudoLlegar = false, int? estado = null) =>
        new(PayrollGatewayOutcome.Unavailable, estado, Messages: [texto], MayHaveBeenReceived: pudoLlegar);

    private static bool DeTransporte(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && ex is not (ArgumentException or InvalidOperationException);

    /// <summary>La conexión nunca se abrió: el servicio no pudo recibir nada.</summary>
    private static bool NoSalio(Exception ex) =>
        ex is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError };

    /// <summary>«Contingencia» y «DIAN no disponible» siguen en proceso: Conecta reenvía y todavía no hay decisión.</summary>
    private static PayrollServiceStatus Estado(string? estado) => TraductorDeResultadosConecta.Leer(estado) switch
    {
        LecturaDeEstadoConecta.Validado => PayrollServiceStatus.Accepted,
        LecturaDeEstadoConecta.Rechazado => PayrollServiceStatus.Rejected,
        _ => PayrollServiceStatus.InProcess,
    };

    private static DianEnvironment? Ambiente(string? deConecta) =>
        TraductorDeResultadosConecta.MismoAmbiente(DianEnvironment.Testing, deConecta) ? DianEnvironment.Testing
        : TraductorDeResultadosConecta.MismoAmbiente(DianEnvironment.Production, deConecta) ? DianEnvironment.Production : null;

    private void Registrar(string operacion, int? estado, Exception? ex = null)
    {
        if (ex is null) logger.LogInformation("[NominaElectronica.Conecta] {Operacion} HTTP {Http}", operacion, estado);
        else logger.LogWarning("[NominaElectronica.Conecta.Transporte] {Operacion} {Error}", operacion, ex.GetType().Name);
    }
}
