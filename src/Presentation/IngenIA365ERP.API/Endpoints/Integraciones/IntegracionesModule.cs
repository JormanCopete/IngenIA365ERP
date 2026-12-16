using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Carter;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Security.Integraciones;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Integration.Inbound;
using IngenIA365ERP.Domain.Platform;
using MediatR;

namespace IngenIA365ERP.API.Endpoints.Integraciones;

/// <summary>
/// Feature 033 (contracts/api-integraciones.md): la API de los integradores. <c>/token</c> es anónimo y entrega el token de 15 minutos;
/// lo demás exige ese token (<see cref="PeticionDeIntegracion.Politica"/>), el módulo <c>INT</c> encendido y el límite por cliente. El
/// cliente sale siempre del token, nunca del cuerpo ni de la ruta.
/// </summary>
public sealed class IntegracionesModule : ICarterModule
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost(PeticionDeIntegracion.RutaDelToken, EmitirTokenAsync)
            .AllowAnonymous()
            .DisableAntiforgery()
            .WithTags("Integraciones de entrada")
            .WithName("Integraciones_Token");

        var g = app.MapGroup(PeticionDeIntegracion.Prefijo)
            .WithTags("Integraciones de entrada")
            .RequireAuthorization(PeticionDeIntegracion.Politica)
            .RequireModulo(ModulosHabilitables.IntegracionesEntrada)
            .AddEndpointFilter(async (ctx, next) =>
            {
                var limitador = ctx.HttpContext.RequestServices.GetRequiredService<LimitadorDeIntegraciones>();
                return limitador.Admite(ctx.HttpContext)
                    ? await next(ctx)
                    : Results.Json(new { code = "Integracion.Limite", message = "Superó las peticiones por minuto de este cliente.", traceId = ctx.HttpContext.TraceIdentifier },
                        statusCode: StatusCodes.Status429TooManyRequests);
            })
            .AddEndpointFilter<ErrorEnvelopeFilter>();

        g.MapPost("/pagos-de-servicio", RegistrarPagoAsync).WithName("Integraciones_PagosDeServicio");

        g.MapGet("/transacciones/{transactionId}", async (string transactionId, HttpContext http, ISender s, CancellationToken ct) =>
                Sin(http, Alcances.ConsultarTransacciones)
                ?? (object)await s.Send(new GetInboundTransactionQuery(PeticionDeIntegracion.ClienteDe(http.User), transactionId), ct))
            .WithName("Integraciones_Transacciones_Get");

        g.MapGet("/transacciones", async (DateTime? desde, DateTime? hasta, string? estado, int? pagina, int? tamano, HttpContext http, ISender s,
                CancellationToken ct) =>
                Sin(http, Alcances.ConsultarTransacciones)
                ?? (object)await s.Send(new ListInboundTransactionsQuery(PeticionDeIntegracion.ClienteDe(http.User), desde, hasta, estado, null,
                    pagina ?? 1, tamano ?? 100), ct))
            .WithName("Integraciones_Transacciones_List");
    }

    /// <summary>403 si el token no trae el permiso; nulo si lo trae.</summary>
    private static IResult? Sin(HttpContext http, string alcance) =>
        PeticionDeIntegracion.Tiene(http.User, alcance)
            ? null
            : Results.Json(new { code = "Integracion.Alcance.Forbidden", message = $"El token no trae el permiso {alcance}.", traceId = http.TraceIdentifier },
                statusCode: StatusCodes.Status403Forbidden);

    private static async Task<object> RegistrarPagoAsync(HttpContext http, ISender s, CancellationToken ct)
    {
        if (Sin(http, Alcances.RegistrarPagos) is { } prohibido) return prohibido;
        if (PeticionDeIntegracion.ClienteDe(http.User) is not Guid cliente) return Results.Unauthorized();

        var leido = await LeerCuerpoAsync(http, ct);
        if (leido.Error is { } error) return error;
        var r = await s.Send(new RegisterInboundServicePaymentCommand(cliente, leido.Pago!, leido.Crudo!,
            new OrigenDeLaPeticion(PeticionDeIntegracion.Ip(http)?.ToString(), Recortar(http.Request.Headers.UserAgent.ToString(), 300), http.TraceIdentifier)), ct);
        if (r.IsFailure) return r;
        return r.Value.Nueva ? Results.Accepted(r.Value.Consulta, r.Value) : Results.Ok(r.Value);
    }

    /// <summary>
    /// El cuerpo crudo (se guarda tal cual) y su lectura. Más de 64 KB: 413. JSON ilegible: 400 <c>Request.BodyInvalid</c> con el motivo.
    /// </summary>
    internal static async Task<(string? Crudo, PagoDeServicioDto? Pago, IResult? Error)> LeerCuerpoAsync(HttpContext http, CancellationToken ct)
    {
        const int maximo = RegisterInboundServicePaymentCommandValidator.CuerpoMaximo;
        if (http.Request.ContentLength > maximo) return (null, null, Demasiado(http));
        if (await LeerConTopeAsync(http.Request.Body, maximo, ct) is not { } crudo) return (null, null, Demasiado(http));
        try
        {
            var pago = JsonSerializer.Deserialize<PagoDeServicioDto>(crudo, Json);
            if (pago is null) throw new JsonException("El cuerpo está vacío.");
            return (crudo, pago, null);
        }
        catch (JsonException ex)
        {
            return (null, null, Results.Json(new { code = "Request.BodyInvalid", message = $"El cuerpo no es un pago legible: {Recortar(ex.Message, 200)}", traceId = http.TraceIdentifier },
                statusCode: StatusCodes.Status400BadRequest));
        }
    }

    private const int CuerpoMaximoDelToken = 4 * 1024;

    /// <summary>Lee el cuerpo como UTF-8 hasta <paramref name="maximo"/> bytes; si pasa, <c>null</c> (sin leer el resto).</summary>
    private static async Task<string?> LeerConTopeAsync(Stream cuerpo, int maximo, CancellationToken ct)
    {
        var buffer = new byte[maximo + 1];
        var leidos = 0;
        int n;
        while (leidos < buffer.Length && (n = await cuerpo.ReadAsync(buffer.AsMemory(leidos, buffer.Length - leidos), ct)) > 0) leidos += n;
        return leidos > maximo ? null : Encoding.UTF8.GetString(buffer, 0, leidos);
    }

    private static IResult Demasiado(HttpContext http) =>
        Results.Json(new { code = "Request.BodyTooLarge", message = "El cuerpo pasa de 64 KB.", traceId = http.TraceIdentifier },
            statusCode: StatusCodes.Status413PayloadTooLarge);

    /// <summary>
    /// <c>POST /token</c> (RFC 6749 §4.4): <c>grant_type=client_credentials</c> con <c>client_id</c> y <c>client_secret</c> en el formulario o
    /// en <c>Authorization: Basic</c>. Las respuestas tienen la forma de OAuth, no el sobre del ERP.
    /// </summary>
    private static async Task<IResult> EmitirTokenAsync(HttpContext http, AutenticacionDeClientes auth, LlavesDeIntegracion llaves,
        LimitadorDeIntegraciones limitador, IDateTimeService reloj, ILogger<IntegracionesModule> logger, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (llaves.Firma is null)
            return Results.Json(new { error = "temporarily_unavailable", error_description = "Integracion.NoConfigurada" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        // Sólo urlencoded (nada de multipart) y con tope: este cuerpo trae tres o cuatro campos cortos.
        if (!MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var tipo)
            || !string.Equals(tipo.MediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
            return OAuth("invalid_request", "Se espera application/x-www-form-urlencoded.");
        if (http.Request.ContentLength > CuerpoMaximoDelToken)
            return OAuth("invalid_request", "La petición es demasiado grande.");

        var crudo = await LeerConTopeAsync(http.Request.Body, CuerpoMaximoDelToken, ct);
        if (crudo is null) return OAuth("invalid_request", "La petición es demasiado grande.");
        var form = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(crudo);
        // El diccionario lanza si falta la clave: sin esto, un token sin scope, o con las credenciales sólo en Basic, respondía 500.
        string Campo(string nombre) => form.TryGetValue(nombre, out var v) ? v.ToString() : string.Empty;
        if (Campo("grant_type") != "client_credentials") return OAuth("unsupported_grant_type", "Sólo client_credentials.");

        string? clientId = Campo("client_id");
        string? secreto = Campo("client_secret");
        if (AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var basic) && basic.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase)
            && basic.Parameter is { } p)
        {
            try
            {
                var partes = Encoding.UTF8.GetString(Convert.FromBase64String(p)).Split(':', 2);
                if (partes.Length == 2) (clientId, secreto) = (Uri.UnescapeDataString(partes[0]), Uri.UnescapeDataString(partes[1]));
            }
            catch (FormatException)
            {
                return OAuth("invalid_request", "La cabecera Basic no es legible.");
            }
        }

        var ip = PeticionDeIntegracion.Ip(http);
        var clave = $"{Recortar(clientId, 40)}|{ip}";
        if (!limitador.PuedeIntentar(clave))
            return Results.Json(new { error = "slow_down", error_description = "Demasiados intentos fallidos; espere unos minutos." }, statusCode: StatusCodes.Status429TooManyRequests);

        var r = await auth.AutenticarAsync(clientId, secreto, ip, ct);
        if (r.IsFailure)
        {
            limitador.RegistrarFallo(clave);
            logger.LogWarning("[Integraciones.TokenRechazado] client_id {ClientId} desde {Ip}.", Recortar(clientId, 40), ip);
            http.Response.Headers.WWWAuthenticate = "Basic realm=\"integraciones\"";
            return Results.Json(new { error = "invalid_client" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        if (AutenticacionDeClientes.Recortar(r.Value.Scopes, Campo("scope")) is not { } alcances)
            return OAuth("invalid_scope", "Ninguno de los permisos pedidos es de este cliente.");

        var token = llaves.Emitir(r.Value, reloj, alcances);
        logger.LogInformation("[Integraciones.TokenEmitido] {ClientId} de la cooperativa {Cooperativa}.", r.Value.ClientId, r.Value.TenantId);
        return Results.Json(new
        {
            access_token = token,
            token_type = "Bearer",
            expires_in = (int)PeticionDeIntegracion.Vida.TotalSeconds,
            scope = string.Join(' ', AutenticacionDeClientes.NombresDe(alcances)),
        });
    }

    private static IResult OAuth(string error, string descripcion) =>
        Results.Json(new { error, error_description = descripcion }, statusCode: StatusCodes.Status400BadRequest);

    private static string? Recortar(string? texto, int largo) => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];
}
