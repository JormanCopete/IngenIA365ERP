using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using IngenIA365ERP.Application.Integration.Inbound;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IngenIA365ERP.API.Security.Integraciones;

/// <summary>
/// Feature 033 (plan §3.2): la configuración del token de las integraciones de entrada. La llave llega por configuración del ambiente
/// (Secrets), nunca en archivos del repositorio.
/// </summary>
public sealed class IntegracionesOpciones
{
    public const string Seccion = "Integraciones";

    /// <summary>La llave privada ES256 (PEM) con que el ERP firma los tokens de integración.</summary>
    public string? LlavePrivada { get; set; }

    /// <summary>El <c>kid</c> de <see cref="LlavePrivada"/>.</summary>
    public string Kid { get; set; } = "int1";

    /// <summary>Llaves públicas anteriores por <c>kid</c>: validan los tokens aún vivos durante una rotación (15 minutos bastan).</summary>
    public Dictionary<string, string> LlavesAnteriores { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Lo común de las peticiones de las integraciones de entrada.</summary>
public static class PeticionDeIntegracion
{
    public const string Esquema = "Integraciones";
    public const string Politica = "Integraciones";
    public const string Prefijo = RutasDeEntrada.Prefijo;
    public const string RutaDelToken = Prefijo + "/token";

    public const string Emisor = "ingenia365-erp";
    public const string Audiencia = "ingenia365-integraciones";

    public static readonly TimeSpan Vida = TimeSpan.FromMinutes(15);

    /// <summary>Claims propios: el PublicId del cliente, su versión de seguridad y su límite por minuto.</summary>
    public const string ClaimCliente = "cid";
    public const string ClaimVersion = "sv";
    public const string ClaimLimite = "rl";
    public const string ClaimCooperativa = "active_tenant_id";

    /// <summary>¿La ruta es de la API de integraciones (menos el token, que es anónimo)?</summary>
    public static bool EsRutaDeIntegracion(string? ruta) =>
        ruta is not null && ruta.StartsWith(Prefijo + "/", StringComparison.OrdinalIgnoreCase)
                         && !ruta.Equals(RutaDelToken, StringComparison.OrdinalIgnoreCase);

    /// <summary>El cliente del token, o nulo si la petición no viene autenticada con este esquema.</summary>
    public static Guid? ClienteDe(ClaimsPrincipal? usuario) =>
        usuario?.Identity is { IsAuthenticated: true, AuthenticationType: Esquema }
        && Guid.TryParse(usuario.FindFirst(ClaimCliente)?.Value, out var c) ? c : null;

    /// <summary>¿El token trae ese permiso?</summary>
    public static bool Tiene(ClaimsPrincipal usuario, string alcance) =>
        (usuario.FindFirst("scope")?.Value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(alcance, StringComparer.Ordinal);

    public static IPAddress? Ip(HttpContext http) => http.Connection.RemoteIpAddress;
}

/// <summary>
/// La llave de firma (singleton). Sin llave configurada fuera de producción se genera una efímera por proceso y se avisa: sirve en una
/// sola réplica y muere con el proceso. En producción, sin llave no se emiten tokens (<c>Integracion.NoConfigurada</c>, 503).
/// </summary>
public sealed class LlavesDeIntegracion
{
    public ECDsaSecurityKey? Firma { get; }
    public IReadOnlyList<SecurityKey> Validacion { get; }

    public LlavesDeIntegracion(IOptions<IntegracionesOpciones> opciones, IHostEnvironment ambiente, ILogger<LlavesDeIntegracion> logger)
    {
        var o = opciones.Value;
        var validacion = new List<SecurityKey>();
        if (!string.IsNullOrWhiteSpace(o.LlavePrivada))
        {
            var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(o.LlavePrivada);
            Firma = new ECDsaSecurityKey(ecdsa) { KeyId = o.Kid };
        }
        else if (!ambiente.IsProduction())
        {
            Firma = new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = "efimera" };
            logger.LogWarning("[Integraciones.LlaveEfimera] Sin Integraciones:LlavePrivada: los tokens de integración se firman con una llave de este proceso.");
        }
        if (Firma is not null) validacion.Add(Firma);
        foreach (var (kid, pem) in o.LlavesAnteriores)
        {
            if (string.IsNullOrWhiteSpace(pem)) continue;
            var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pem);
            validacion.Add(new ECDsaSecurityKey(ecdsa) { KeyId = kid });
        }
        Validacion = validacion;
    }

    public string Emitir(ClienteAutenticado cliente, Application.Common.Interfaces.IDateTimeService reloj, Domain.Enums.Integration.InboundScopes alcances)
    {
        if (Firma is null) throw new InvalidOperationException("Integraciones:LlavePrivada no está configurada.");
        var ahora = reloj.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = PeticionDeIntegracion.Emisor,
            Audience = PeticionDeIntegracion.Audiencia,
            IssuedAt = ahora,
            NotBefore = ahora,
            Expires = ahora + PeticionDeIntegracion.Vida,
            SigningCredentials = new SigningCredentials(Firma, SecurityAlgorithms.EcdsaSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = cliente.ClientId,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                [PeticionDeIntegracion.ClaimCliente] = cliente.PublicId.ToString(),
                [PeticionDeIntegracion.ClaimCooperativa] = cliente.TenantId.ToString(),
                [PeticionDeIntegracion.ClaimVersion] = cliente.SecurityVersion,
                [PeticionDeIntegracion.ClaimLimite] = cliente.RateLimitPerMinute,
                ["scope"] = string.Join(' ', AutenticacionDeClientes.NombresDe(alcances)),
            },
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}

/// <summary>
/// Registra el esquema <see cref="PeticionDeIntegracion.Esquema"/>: JwtBearer ES256 con la llave del ERP. Lo elige el selector por ruta del
/// canal (<c>CanalServicioAuthentication</c>): sólo <c>/api/integraciones/v1</c> lo acepta. Cada petición confirma que el cliente siga
/// activo, con la misma versión de seguridad, desde una dirección permitida y con el módulo encendido (FR-005), con 30 s de caché.
/// </summary>
public static class IntegracionesAuthentication
{
    private static readonly TimeSpan CacheDeVigencia = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddIntegraciones(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IntegracionesOpciones>(configuration.GetSection(IntegracionesOpciones.Seccion));
        services.AddMemoryCache();
        services.AddSingleton<LlavesDeIntegracion>();
        services.AddSingleton<LimitadorDeIntegraciones>();

        services.AddAuthentication()
            .AddJwtBearer(PeticionDeIntegracion.Esquema, _ => { });
        services.AddOptions<JwtBearerOptions>(PeticionDeIntegracion.Esquema)
            .Configure<LlavesDeIntegracion>((o, llaves) =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    AuthenticationType = PeticionDeIntegracion.Esquema,
                    ValidateIssuer = true,
                    ValidIssuer = PeticionDeIntegracion.Emisor,
                    ValidateAudience = true,
                    ValidAudience = PeticionDeIntegracion.Audiencia,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    IssuerSigningKeys = llaves.Validacion,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                };
                o.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ValidarAsync,
                    OnAuthenticationFailed = ctx =>
                    {
                        ctx.HttpContext.Items[IngenIA365ERP.Identity.DependencyInjection.ClaveDelFalloDeAutenticacion] = ctx.Exception;
                        return Task.CompletedTask;
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(PeticionDeIntegracion.Politica, p => p
                .AddAuthenticationSchemes(PeticionDeIntegracion.Esquema)
                .RequireAuthenticatedUser()
                .RequireClaim(PeticionDeIntegracion.ClaimCliente)
                .RequireClaim(PeticionDeIntegracion.ClaimCooperativa));
        return services;
    }

    private static async Task ValidarAsync(TokenValidatedContext ctx)
    {
        var principal = ctx.Principal;
        if (!Guid.TryParse(principal?.FindFirst(PeticionDeIntegracion.ClaimCliente)?.Value, out var cliente)
            || !int.TryParse(principal?.FindFirst(PeticionDeIntegracion.ClaimVersion)?.Value, out var version))
        {
            ctx.Fail("Integracion.Token.Incompleto");
            return;
        }

        var ip = PeticionDeIntegracion.Ip(ctx.HttpContext);
        var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        var clave = $"integracion:vigente:{cliente:N}:{version}:{ip}";
        if (!cache.TryGetValue(clave, out bool vigente))
        {
            var auth = ctx.HttpContext.RequestServices.GetRequiredService<AutenticacionDeClientes>();
            vigente = await auth.SigueVigenteAsync(cliente, version, ip, ctx.HttpContext.RequestAborted);
            cache.Set(clave, vigente, CacheDeVigencia);
        }
        if (!vigente) ctx.Fail("Integracion.Token.Revocado: el cliente fue pausado, cambió su seguridad o la dirección no está permitida.");
    }
}

/// <summary>
/// El límite de peticiones por cliente (FR-002): ventana fija de un minuto con el permiso del token (<c>rl</c>). Convive con el límite por
/// IP de toda la API. Lo excedido recibe 429 <c>Integracion.Limite</c>.
/// </summary>
public sealed class LimitadorDeIntegraciones : IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> _limitador = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        var cliente = http.User.FindFirst(PeticionDeIntegracion.ClaimCliente)?.Value ?? "anonimo";
        var limite = int.TryParse(http.User.FindFirst(PeticionDeIntegracion.ClaimLimite)?.Value, out var l) ? Math.Clamp(l, 1, 6000) : 60;
        return RateLimitPartition.GetFixedWindowLimiter($"{cliente}:{limite}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limite, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
        });
    });

    /// <summary>Los fallos de credenciales por cliente e IP en el token: 10 en 5 minutos y se cierra la puerta un rato.</summary>
    private readonly PartitionedRateLimiter<string> _fallos = PartitionedRateLimiter.Create<string, string>(clave =>
        RateLimitPartition.GetFixedWindowLimiter(clave, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0, AutoReplenishment = true,
        }));

    public bool Admite(HttpContext http)
    {
        using var permiso = _limitador.AttemptAcquire(http);
        return permiso.IsAcquired;
    }

    /// <summary>¿Puede intentar otra vez? Se consulta antes de verificar; un fallo consume un cupo.</summary>
    public bool PuedeIntentar(string clave)
    {
        var estadistica = _fallos.GetStatistics(clave);
        return estadistica is null || estadistica.CurrentAvailablePermits > 0;
    }

    public void RegistrarFallo(string clave)
    {
        using var _ = _fallos.AttemptAcquire(clave);
    }

    public void Dispose()
    {
        _limitador.Dispose();
        _fallos.Dispose();
    }
}
