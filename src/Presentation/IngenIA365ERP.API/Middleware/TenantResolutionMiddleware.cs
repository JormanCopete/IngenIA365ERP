using System.Security.Claims;
using IngenIA365ERP.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.API.Middleware;

/// <summary>
/// Resuelve el tenant activo de la solicitud a partir del JWT central
/// (claim <c>active_tenant_id</c>, T044 — Feature 002).
///
/// <para>
/// Cambio mayor respecto a Fase 0: ya NO se aceptan los headers
/// <c>X-Tenant-Id</c>, el subdominio ni el query <c>?tenant=</c>. El JWT
/// emitido por <c>CentralJwtIssuer</c> es la única fuente de verdad — si
/// el claim no está presente el request está en el estado intermedio
/// post-login pre-select-tenant y solo puede consumir los endpoints de
/// sesión / auth / invitaciones.
/// </para>
///
/// <para>
/// Rutas exentas (NO requieren claim):
/// <list type="bullet">
///   <item><c>/api/auth/*</c> — login, refresh, logout, mfa/verify, me</item>
///   <item><c>/api/sessions/*</c> — select-tenant, switch-tenant, set-default</item>
///   <item><c>/api/invitations/*</c> — preview, accept (público pre-auth)</item>
///   <item><c>/api/saas/*</c> — superficie master admin (no scoped a tenant)</item>
///   <item><c>/api/admin/*</c> — legado master admin (carve-out Fase 0)</item>
///   <item><c>/api/profile/mfa/enroll</c> y <c>/confirm</c> — el enrollment
///     forzado (FR-003b) llega con challenge token <c>purpose=mfa-enroll</c>
///     que por definición no porta tenant; ambos endpoints solo tocan
///     <c>ADM_*</c> y quedan custodiados por <c>RequirePurpose</c></item>
///   <item><c>/api/health</c>, <c>/swagger</c>, <c>/_framework</c>, <c>/_vs</c>, <c>/hubs/*</c></item>
/// </list>
/// </para>
///
/// <para>
/// Respaldo master (FR-039 / FR-040a): el master global no tiene membresías y
/// por lo tanto nunca porta <c>active_tenant_id</c>. Para rutas
/// <c>/api/tenants/{tenantPublicId}/...</c> con JWT master autenticado, el
/// tenant se resuelve desde el segmento de la ruta; la autorización sigue a
/// cargo de <c>RequireTenantAdmin</c>/<c>RequireMasterAdmin</c> en el endpoint.
/// </para>
/// </summary>
public class TenantResolutionMiddleware
{
    private const string ActiveTenantIdClaim = "active_tenant_id";

    private static readonly string[] ExemptPrefixes =
    [
        "/api/auth/",
        "/api/sessions/",
        "/api/invitations/",
        "/api/saas/",
        // Sólo lo de /api/admin que vive en la base ADMINISTRATIVA. Antes estaba
        // el prefijo "/api/admin" entero, y eso eximía también a roles, users,
        // permissions y parametros, que leen la base DE LA COOPERATIVA: pasaban
        // el portero sin cooperativa y reventaban en la guardia de datos con un
        // 500 genérico, en vez del 401 Session.TenantNotSelected que este mismo
        // middleware sabe dar. Se vio en QA entrando como maestro, que no tiene
        // cooperativa por diseño. La guardia estaba bien; la exención no.
        "/api/admin/branches",
        "/api/admin/promociones",
        // TODO el subárbol del segundo factor, y no dos rutas sueltas.
        //
        // Estaban enumeradas /enroll y /confirm, que eran las únicas que existían.
        // Desde entonces se añadieron el alta de passkey (/webauthn/begin y
        // /confirm) y la gestión de credenciales, y ninguna entró en la lista: con
        // un token de inscripción —que por definición no tiene cooperativa
        // elegida— este middleware las cortaba con 401 antes de llegar al handler.
        // El síntoma era «Session.TenantNotSelected» en la pantalla que te obliga
        // a inscribir un segundo factor, que no menciona ninguna cooperativa.
        //
        // El subárbol entero es exento con razón: cada uno de esos endpoints opera
        // sobre la identidad del token y sobre la base administrativa, nunca sobre
        // datos de una cooperativa. Y el administrador maestro, que no tiene
        // ninguna, tampoco podía listar sus propias credenciales.
        "/api/profile/mfa",
        "/api/health",
        // Contenido que se sirve ANTES de iniciar sesión, en la propia pantalla
        // de entrada. Por definición no hay empresa seleccionada todavía: sin
        // esta exención el panel promocional del login nunca carga, porque el
        // middleware corta con Session.TenantNotSelected antes de llegar al
        // endpoint, aunque el endpoint esté marcado AllowAnonymous.
        "/api/publico/",
        // Las rutas que imitan a S3 en desarrollo (feature 011, LocalBlobEndpoints). Son anónimas como
        // una URL prefirmada —la autorización es el token, que sólo acuña el servidor— y no tocan datos
        // de ninguna cooperativa: escriben y leen el disco local. Sólo se registran con el proveedor
        // Local y fuera de Production; en producción esta exención no alcanza ninguna ruta.
        "/api/attachments/local-blob/",
        "/health",     // /health/live y /health/ready (T031 — sin tenant)
        "/swagger",
        "/_framework",
        "/_vs",
        "/hubs/",
        // Feature 021: la API de servicio del canal digital. No es anónima: la autentica el esquema CanalServicio, y la
        // cooperativa sale de la ruta /api/canal/v1/tenants/{guid}/… validada contra el sub del token (abajo). Las rutas de
        // plataforma (/api/canal/v1/tenants a secas) no tienen cooperativa.
        "/api/canal/v1/",
        // Feature 033: el token de las integraciones de entrada. Es anónimo (lo autentica el client_id y el secreto contra la base
        // administrativa) y no toca datos de una cooperativa; el token que emite lleva active_tenant_id, así que las demás rutas
        // de /api/integraciones/v1 se resuelven por el claim como cualquier otra.
        "/api/integraciones/v1/token",
    ];

    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value?.ToLowerInvariant() ?? string.Empty;

        // Resolver y EXIGIR son dos cosas distintas, y antes eran una sola.
        //
        // Las rutas exentas cortocircuitaban sin escribir nada en Items. Daba igual
        // mientras la cooperativa no llegara a la capa de datos; desde que llega,
        // significa que /api/admin/roles —exenta— abriria el esquema equivocado, o
        // reventaria contra la fabrica de ErpTenantInfo, que se niega a caer a dbo
        // dentro de una peticion.
        //
        // Ahora se resuelve SIEMPRE que se pueda, y solo se EXIGE en las rutas no
        // exentas. Una ruta exenta sin cooperativa sigue pasando de largo.
        //
        // (El prefijo "/api/admin" SÍ salió de la lista, después: eximía rutas de
        // cooperativa y el 500 descrito arriba dejó de ser hipotético. Ver la
        // nota junto a "/api/admin/branches".)
        var exenta = IsExempt(path);

        // Feature 021: un token del canal para una cooperativa sólo sirve para esa cooperativa.
        if (CanalServicioDeOtraCooperativa(context, path))
        {
            await WriteCanalTenantMismatchAsync(context);
            return;
        }

        if (exenta && !TieneCooperativaResoluble(context))
        {
            await _next(context);
            return;
        }

        // T044: única fuente de verdad — claim active_tenant_id del JWT validado.
        // Sin autenticación o sin claim → respuesta tipada Session.TenantNotSelected.
        // Excepción única (FR-039/FR-040a): master global sin claim opera
        // /api/tenants/{id}/... resolviendo el tenant desde la ruta.
        var claimValue = context.User?.FindFirst(ActiveTenantIdClaim)?.Value;
        if ((string.IsNullOrWhiteSpace(claimValue) ||
             !Guid.TryParse(claimValue, out var activeTenantId)) &&
            !(IsMasterAdmin(context.User) && TryGetTenantIdFromPath(path, out activeTenantId)) &&
            !TryGetCanalTenantId(context, path, out activeTenantId))
        {
            if (exenta)
            {
                await _next(context);
                return;
            }

            // Dos motivos distintos para no tener cooperativa, y hasta el 2026-09-11
            // los dos recibian el mismo texto: «seleccionar una empresa». Un token
            // VENCIDO no tiene claims —la autenticacion fallo antes— y aqui parecia
            // alguien sin cooperativa. En QA se vio exactamente eso: una pestana con
            // la sesion caducada mostraba «Se requiere seleccionar una empresa» en
            // vez de decir que la sesion habia expirado. Se distinguen por si hay
            // identidad autenticada o no.
            if (context.User?.Identity?.IsAuthenticated != true)
            {
                await WriteUnauthenticatedAsync(context);
                return;
            }

            await WriteTenantNotSelectedAsync(context);
            return;
        }

        // Resolución: CentralJwtIssuer (T037) emite el claim con el PublicId (Guid)
        // del tenant — el Id interno (int) nunca sale de la BD. IsDeleted está
        // cubierto por HasQueryFilter en TenantConfiguration.
        var adminDb = context.RequestServices.GetRequiredService<AdminDbContext>();
        var tenant = await adminDb.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.PublicId == activeTenantId && t.IsActive);

        if (tenant is null)
        {
            if (exenta)
            {
                await _next(context);
                return;
            }

            await WriteTenantNotFoundAsync(context, activeTenantId);
            return;
        }

        context.Items["TenantInfo"] = tenant;
        // Con base por cooperativa, esto es lo que decide contra que datos opera la
        // peticion. TenantSchema se conserva mientras convivan los dos modelos.
        context.Items["TenantDatabase"] = tenant.DatabaseName;
        context.Items["TenantConnectionOverride"] = tenant.ConnectionString;
        context.Items["TenantId"] = tenant.Id;
        context.Items["TenantPublicId"] = tenant.PublicId;
        context.Items["TenantSchema"] = tenant.SchemaName;

        await _next(context);
    }

    /// <summary>
    /// Hay algo con lo que intentar resolver la cooperativa. Solo mira los claims y
    /// la ruta: no toca la base. Sirve para decidir si a una ruta exenta le merece
    /// la pena resolver, sin convertir la ausencia de cooperativa en un error.
    /// </summary>
    private static bool TieneCooperativaResoluble(HttpContext context)
    {
        var claim = context.User?.FindFirst(ActiveTenantIdClaim)?.Value;
        if (!string.IsNullOrWhiteSpace(claim) && Guid.TryParse(claim, out _)) return true;

        var path = context.Request.Path.Value?.ToLowerInvariant() ?? string.Empty;
        return (IsMasterAdmin(context.User) && TryGetTenantIdFromPath(path, out _)) || TryGetCanalTenantId(context, path, out _);
    }

    /// <summary>
    /// Feature 021: la cooperativa de una petición del canal es la de la ruta, y sólo si coincide con el <c>sub</c> del token de
    /// servicio (que el canal firma por cooperativa).
    /// </summary>
    private static bool TryGetCanalTenantId(HttpContext context, string path, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        if (!IngenIA365ERP.API.Security.CanalServicio.PeticionDelCanal.EsPeticionDelCanal(context)) return false;
        if (!IngenIA365ERP.API.Security.CanalServicio.PeticionDelCanal.IntentarCooperativaDeLaRuta(path, out var deLaRuta)) return false;
        var sub = context.User.FindFirst("sub")?.Value;
        if (!Guid.TryParse(sub, out var delToken) || delToken != deLaRuta) return false;
        tenantId = deLaRuta;
        return true;
    }

    /// <summary>Una petición del canal cuya ruta nombra una cooperativa distinta de la del token.</summary>
    private static bool CanalServicioDeOtraCooperativa(HttpContext context, string path) =>
        IngenIA365ERP.API.Security.CanalServicio.PeticionDelCanal.EsPeticionDelCanal(context)
        && IngenIA365ERP.API.Security.CanalServicio.PeticionDelCanal.IntentarCooperativaDeLaRuta(path, out var deLaRuta)
        && !(Guid.TryParse(context.User.FindFirst("sub")?.Value, out var delToken) && delToken == deLaRuta);

    private static async Task WriteCanalTenantMismatchAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            code = "Channel.Service.TenantMismatch",
            errorCode = "Channel.Service.TenantMismatch",
            message = "El token de servicio del canal no es de esta cooperativa.",
            traceId = context.TraceIdentifier,
        });
    }

    private static bool IsMasterAdmin(ClaimsPrincipal? user) =>
        bool.TryParse(user?.FindFirst("is_global_master_admin")?.Value, out var isMaster) && isMaster;

    private static bool TryGetTenantIdFromPath(string path, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        const string prefix = "/api/tenants/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var rest = path[prefix.Length..];
        var slash = rest.IndexOf('/');
        var segment = slash < 0 ? rest : rest[..slash];
        return Guid.TryParse(segment, out tenantId);
    }

    /// <summary>
    /// internal en vez de private para poder probar la lista de exencion sin
    /// levantar el servidor completo. Un endpoint anonimo que no figure aca
    /// responde 401 (Identity.Unauthenticated sin token, Session.TenantNotSelected
    /// con sesion pero sin cooperativa) aunque este marcado AllowAnonymous: el
    /// middleware corta antes de llegar al endpoint.
    /// </summary>
    internal static bool IsExempt(string path)
    {
        foreach (var prefix in ExemptPrefixes)
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// Sin identidad autenticada: no hay token, no valida, o vencio. Se dice cual
    /// cuando se sabe (el fallo de JwtBearer viaja en la feature de autenticacion),
    /// porque «token vencido» es lo que el cliente renueva y reintenta solo, y
    /// «sin token» es un defecto de la pantalla que hay que ver.
    /// </summary>
    private static async Task WriteUnauthenticatedAsync(HttpContext context)
    {
        // AuthenticationMiddleware sólo publica IAuthenticateResultFeature cuando la
        // autenticación tuvo éxito; el fallo lo deja el evento OnAuthenticationFailed
        // de JwtBearer en Items (ver Identity/DependencyInjection).
        var fallo = context.Items[IngenIA365ERP.Identity.DependencyInjection.ClaveDelFalloDeAutenticacion] as Exception;
        var (code, message) = fallo switch
        {
            Microsoft.IdentityModel.Tokens.SecurityTokenExpiredException =>
                ("Identity.TokenExpired", "La sesión expiró. Volvé a iniciar sesión."),
            not null =>
                ("Identity.TokenInvalid", "El token de sesión no es válido. Volvé a iniciar sesión."),
            _ =>
                ("Identity.Unauthenticated", "Se requiere iniciar sesión para consumir este recurso."),
        };

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            code,
            errorCode = code,   // compatibilidad con quien leia errorCode
            message,
            traceId = context.TraceIdentifier,
        });
    }

    private static async Task WriteTenantNotSelectedAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            code = "Session.TenantNotSelected",
            errorCode = "Session.TenantNotSelected",
            message = "Se requiere seleccionar una empresa antes de consumir este recurso.",
            traceId = context.TraceIdentifier,
        });
    }

    private static async Task WriteTenantNotFoundAsync(HttpContext context, Guid tenantId)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            code = "Tenant.NotFound",
            errorCode = "Tenant.NotFound",
            message = $"La empresa indicada (Id={tenantId}) no existe o está inactiva.",
            traceId = context.TraceIdentifier,
        });
    }
}

public static class TenantResolutionMiddlewareExtensions
{
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app)
        => app.UseMiddleware<TenantResolutionMiddleware>();
}
