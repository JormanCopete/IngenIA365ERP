using Microsoft.AspNetCore.Diagnostics;
using AspNetCoreRateLimit;
using Carter;
using IngenIA365ERP.API.Warmup;
using IngenIA365ERP.API.Filters;
using IngenIA365ERP.API.Endpoints.Attachments;
using IngenIA365ERP.API.Middleware;
using IngenIA365ERP.API.Middleware.CentralIdentity;
using IngenIA365ERP.API.Services;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application;
using IngenIA365ERP.Audit;
using IngenIA365ERP.Audit.Configuration;
using IngenIA365ERP.Caching.Services;
using IngenIA365ERP.ElectronicInvoicing;
using IngenIA365ERP.ExternalChannels;
using IngenIA365ERP.Identity;
using IngenIA365ERP.Identity.CentralIdentity;
using IngenIA365ERP.Identity.Seed;
using IngenIA365ERP.Persistence;
using IngenIA365ERP.Storage;
using IngenIA365ERP.Caching;
using IngenIA365ERP.API.Hubs;
using IngenIA365ERP.API.HealthChecks;
using Microsoft.OpenApi;  // En OpenApi 2.x los tipos se movieron de Microsoft.OpenApi.Models a la raiz Microsoft.OpenApi
using Serilog;
using IngenIA365ERP.Persistence.Configuration;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Prometheus;

// Logger de arranque: solo consola, y solo hasta que el host lea la configuracion.
// CreateBootstrapLogger deja un logger intercambiable que UseSerilog reemplaza
// abajo; lo que se escribe antes (el «Starting…», un fallo de configuracion)
// no se pierde y no queda un segundo logger con sus propios sinks abiertos.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting IngenIA365ERP API");

    QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    var builder = WebApplication.CreateBuilder(args);

    // === Infraestructura de la maquina (local / docker / wsl) ===
    // Se agregan DESPUES de CreateBuilder para que ganen sobre appsettings, y
    // se vuelven a poner las variables de entorno encima al final: en un
    // cluster la configuracion llega por variables y un archivo del
    // repositorio no puede pisarla.
    builder.Configuration.AgregarInfraestructuraDeLaMaquina(builder.Environment.EnvironmentName);
    var destinosResueltos = InfraestructuraConfiguracion.Resolver(builder.Configuration);
    if (destinosResueltos.Count > 0)
    {
        builder.Configuration.AddInMemoryCollection(destinosResueltos);
    }
    builder.Configuration.AddEnvironmentVariables();

    // Serilog: niveles desde la configuracion, sinks en codigo y asincronos.
    //
    // Hasta el 2026-09-12 esto construia el logger solo con WriteTo.Console +
    // WriteTo.File + Enrich, sin ReadFrom.Configuration. La seccion Serilog de
    // appsettings (Override Microsoft → Warning) era letra muerta, y la seccion
    // «Logging» no filtra nada cuando manda Serilog, porque UseSerilog sustituye
    // la ILoggerFactory entera. Resultado medido en produccion: cada peticion y
    // cada DbCommand de EF Core —con el SQL— salian en Information, a consola y a
    // archivo, por dos sinks sincronicos que escriben en el hilo de la peticion.
    //
    // Ahora los niveles los dice appsettings (y el del ambiente, y las variables
    // Serilog__*), los sinks se quedan aca para no tener que declarar «Using» en
    // JSON, y los envuelve WriteTo.Async: una cola y un hilo de fondo; con
    // blockWhenFull el hilo de la peticion espera en vez de perder eventos.
    // El archivo en logs/ solo tiene sentido fuera del contenedor: adentro es el
    // disco efimero del pod, que nadie lee y muere con el; ahi la consola es el
    // unico camino y la recoge la plataforma. DOTNET_RUNNING_IN_CONTAINER=true lo
    // pone el Dockerfile.
    //
    // T123 — el enricher pone central_user_id + active_tenant_id desde los claims
    // del JWT; se rehidrata desde DI para tener IHttpContextAccessor.
    var enContenedor = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.With(new IngenIA365ERP.API.Logging.CentralIdentityLogEnricher(
            services.GetRequiredService<IHttpContextAccessor>()))
        .WriteTo.Async(sinks =>
        {
            sinks.Console();
            if (!enContenedor)
            {
                sinks.File("logs/ingenia365erp-.log", rollingInterval: RollingInterval.Day);
            }
        }, blockWhenFull: true));

    // Add services to the container
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "IngenIA365ERP API",
            Version = "v1",
            Description = "API para el ERP Financiero IngenIA365ERP"
        });

        // JWT Bearer in Swagger.
        // Microsoft.OpenApi 2.x removio OpenApiSecurityScheme.Reference; ahora se usa
        // OpenApiSecuritySchemeReference y AddSecurityRequirement con delegate (document =>).
        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header. Ejemplo: 'Bearer {token}'",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            BearerFormat = "JWT",
            Scheme = "Bearer"
        });
        options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
        {
            // El value type del diccionario en OpenApi 2.x es List<string>, no string[].
            [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
        });
    });

    // Carter for Minimal API endpoints
    builder.Services.AddCarter();

    // Los enums entran por nombre o por número y salen como número (ver EnumPorNombreONumero).
    builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new IngenIA365ERP.Application.Common.Json.EnumPorNombreONumero()));
    // Un cuerpo que no se puede leer lanza (en todos los ambientes, no solo en Development) y el
    // manejador de excepciones lo devuelve como 400 con el sobre y el motivo.
    builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

    // CORS
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("AllowFrontend", policy =>
        {
            policy.WithOrigins(
                    "https://localhost:7200",
                    "http://localhost:5200",
                    "https://localhost:7052")
                .AllowAnyMethod()
                .AllowAnyHeader()
                .AllowCredentials();
        });
    });

    // HttpContext accessor for tenant resolution
    builder.Services.AddHttpContextAccessor();
    // Singleton: consumed by Singleton MongoAuditService — IHttpContextAccessor handles per-request context.
    builder.Services.AddSingleton<ICurrentTenantService, TenantContextAccessor>();

    // === Cross-cutting services consumed by Identity & Audit ===
    builder.Services.AddSingleton<ICacheService, MemoryCacheService>();
    builder.Services.AddSingleton<ICurrentUserService, CurrentUserService>();

    // Scoped: abre DbContexts. Lo consume PermissionAuthorizationFilter
    // por peticion, no en el arranque.
    builder.Services.AddScoped<IngenIA365ERP.API.Services.PermisosDeLaPeticion>();
    // Feature 002 — accessor del JWT central (sub, email, active_tenant_id,
    // tenant_admin, is_global_master_admin, purpose, mfa_verified).
    builder.Services.AddSingleton<
        IngenIA365ERP.Application.Common.Interfaces.Identity.ICurrentCentralUserContext,
        CurrentCentralUserContextAccessor>();
    // Feature 012 (T20): AhoraLocal/HoyLocal con la zona de Plataforma:ZonaHoraria.
    builder.Services.Configure<PlataformaOptions>(builder.Configuration.GetSection(PlataformaOptions.SectionName));
    // Feature 012 (T317, api.md §13.3): activar una bodega sin la comparación contable (antes de I2) sólo fuera de producción.
    builder.Services.Configure<IngenIA365ERP.Application.Inventory.GoLive.PuestaEnMarchaOptions>(o =>
        o.PermitirActivacionSinComparacion = !builder.Environment.IsProduction());
    // Feature 012 (I3, T607): fuera de produccion toda tirilla dice «SIN VALIDEZ FISCAL» (quickstart §5.13).
    builder.Services.Configure<IngenIA365ERP.Application.Inventory.Sales.TirillaOptions>(o =>
        o.AmbienteDePruebas = !builder.Environment.IsProduction());
    // Feature 013 (T0082; T73, CH20): fuera de produccion un resultado del canal SIMULADO tiene efecto legal; en produccion
    // GuardiaDeCanalesExternos se lo quita. Un solo criterio, el del despliegue: ninguna cooperativa lo cambia.
    builder.Services.Configure<IngenIA365ERP.Application.Lending.Adapters.CanalesExternosOptions>(o =>
        o.AmbienteDePruebas = !builder.Environment.IsProduction());
    // Feature 020 (R17): PermitirRedesPrivadas existe sólo para el proveedor falso de las pruebas; en producción no arranca.
    builder.Services.Configure<IngenIA365ERP.Application.Platform.Connectors.OpcionesDeConectores>(
        builder.Configuration.GetSection(IngenIA365ERP.Application.Platform.Connectors.OpcionesDeConectores.Seccion));
    if (builder.Environment.IsProduction()
        && builder.Configuration.GetValue<bool>($"{IngenIA365ERP.Application.Platform.Connectors.OpcionesDeConectores.Seccion}:PermitirRedesPrivadas"))
        throw new InvalidOperationException("Conectores:PermitirRedesPrivadas no puede valer true en Production (R17).");
    builder.Services.AddSingleton<IDateTimeService, DateTimeService>();
    // T012: acceso a la IP del cliente desde Application/handlers, sin acoplar a HttpContext.
    builder.Services.AddSingleton<IIpAddressAccessor, IpAddressAccessor>();
    // Feature 012 (T5, T6, T36): origen (IP, User-Agent, canal X-Canal, endpoint) y actor de la
    // operacion; en segundo plano, los del ContextoAmbiental que fija IEjecutorEnCooperativa.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Interfaces.IOrigenDeLaPeticion, IngenIA365ERP.API.Services.OrigenDeLaPeticion>();
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.IActorActual, IngenIA365ERP.API.Services.ActorDeLaPeticion>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.IEjecutorEnCooperativa, IngenIA365ERP.API.Integration.EjecutorEnCooperativa>();
    // Feature 012 (T13, T055, T056): estado por peticion de la idempotencia; ClaveDeOperacionFilter pone la
    // clave y lee si IdempotencyBehavior respondio con lo guardado (Idempotent-Replayed). Adelanto de T096.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Behaviors.EstadoDeLaOperacion>();
    // Feature 012 (T10, T078): la senal en proceso que despierta al despachador de mensajes (I2) cuando un guardado
    // incluyo mensajes; la avisa ApplicationDbContext desde SavedChanges. Singleton: la comparten todas las peticiones.
    // Adelanto de T096.
    builder.Services.AddSingleton<IngenIA365ERP.API.Integration.SenalDeMensajes>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Integration.ISenalDeMensajes>(
        sp => sp.GetRequiredService<IngenIA365ERP.API.Integration.SenalDeMensajes>());
    // Feature 012 (T34, T082; T33, T083-T085): montos maximos por permiso del actor, y permiso y alcance del
    // aprobador presente (el supervisor en la caja). Adelantos de T096.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.ILimitesPorPermiso, IngenIA365ERP.API.Services.LimitesPorPermiso>();
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Approvals.IAutoridadDeOtroAprobador, IngenIA365ERP.API.Services.AutoridadDeOtroAprobador>();
    // Feature 012 (T35, T087-T089): el alcance por bodega y punto de la peticion (una lectura por peticion; total en
    // segundo plano), que lee solo por los puertos de asignacion. Sus implementaciones vacias fallan cerrado hasta que
    // US1 (AsignacionesDeBodegaEnBase, T224) y US5 (AsignacionesDePuntoDeVentaEnBase, T596) registren las reales: TryAdd
    // para que su registro, hecho antes, gane. Adelanto de T096.
    Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<
        IngenIA365ERP.Application.Common.Interfaces.Security.IAsignacionesDeBodega,
        IngenIA365ERP.Application.Common.Interfaces.Security.SinAsignacionesDeBodega>(builder.Services);
    Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<
        IngenIA365ERP.Application.Common.Interfaces.Security.IAsignacionesDePuntoDeVenta,
        IngenIA365ERP.Application.Common.Interfaces.Security.SinAsignacionesDePuntoDeVenta>(builder.Services);
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.IAlcanceDeInventario, IngenIA365ERP.API.Services.AlcanceDeInventarioDeLaPeticion>();
    // Feature 013 (T62, R131, T0285): el alcance de Cartera por oficina y línea de la petición, que falla cerrado y es total en
    // segundo plano. Antes de AddApplicationServices, cuyo TryAdd deja el cerrado sólo para los anfitriones sin petición.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.IAlcanceDeCartera, IngenIA365ERP.API.Services.AlcanceDeCarteraDeLaPeticion>();
    // Feature 015 (T0058; R-30): los alcances de Recaudo (oficina, punto, caja, pagaduría) y de Tesorería (cuenta propia) de la petición, que fallan
    // cerrado y son totales en segundo plano. Antes de AddApplicationServices, cuyo TryAdd deja los cerrados para los anfitriones sin petición.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Scope.IAlcanceDeRecaudo, IngenIA365ERP.API.Services.AlcanceDeRecaudoDeLaPeticion>();
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Scope.IAlcanceDeTesoreria, IngenIA365ERP.API.Services.AlcanceDeTesoreriaDeLaPeticion>();
    // Feature 012 (T39, T092): a quien le llega una alerta (permiso y alcance; sin nadie, CompanyAdmin). Adelanto de T096.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Alerts.IDestinatariosPorPermiso, IngenIA365ERP.API.Services.DestinatariosPorPermiso>();

    // Feature 012 (T10, T47; T047–T051): trabajos de fondo por cooperativa. Se registran SOLO aqui
    // (el DbMigrator nunca los arranca), cada uno condicionado a su Integration:*:Enabled y esperando
    // DatabaseReadiness. El servicio queda registrado aunque este apagado, para que las pruebas
    // conduzcan una pasada a mano (la fixture los apaga todos).
    builder.Services
        .AddOptions<IngenIA365ERP.API.Integration.IntegrationOptions>()
        .Bind(builder.Configuration.GetSection(IngenIA365ERP.API.Integration.IntegrationOptions.SectionName))
        .Validate(o => o.Problemas().Count == 0, "La sección Integration de la configuración no es válida; ver IntegrationOptions.Problemas.")
        .ValidateOnStart();
    var integracion = builder.Configuration.GetSection(IngenIA365ERP.API.Integration.IntegrationOptions.SectionName)
        .Get<IngenIA365ERP.API.Integration.IntegrationOptions>() ?? new IngenIA365ERP.API.Integration.IntegrationOptions();
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Execution.IArrendamientos, IngenIA365ERP.Persistence.Services.ArrendamientosEnBase>();

    // Feature 015, US2 (T0095): las sesiones olvidadas y el cuadre diario de Recaudo, por cooperativa, con su hora de corte.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Receipts.Sessions.Tareas.TareaDeSesionesOlvidadas());
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Receipts.Sessions.Tareas.TareaDeCuadreDiario());
    // Feature 015, US6 (T0197): la antigüedad de Recaudo (partidas, saldos a favor, extractos sin cargar, partidas al cierre), por cooperativa; sólo alerta.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Receipts.Tareas.TareaDeAntiguedadDeRecaudo());
    // Feature 015, US8 (T0263): el lote del día de Recaudo (los recibos de caja de las sesiones cerradas), pasada la hora de corte.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Receipts.Tareas.TareaDeLoteDelDiaDeRecaudo());
    // Feature 015, US11 (T0160): la vigilancia de Tesorería (órdenes sin resultado), por cooperativa; sólo alerta.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Treasury.Tareas.TareaDeVigilanciaDeTesoreria());
    // Feature 012 (T259, US2): la verificacion nocturna del kardex (inventario.integridad) en cada cooperativa.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Inventory.Kardex.VerificacionNocturnaDeIntegridad>();
    // Feature 012 (T347, US9): la revision diaria de los eventos RADIAN de las facturas del proveedor a credito.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Inventory.Purchasing.TareaDeEventosRadian>();
    // Feature 039 (frente D): los documentos soporte semanales por confirmar y los eventos RADIAN de las facturas de servicios.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Accounting.ServiceInvoices.TareaDeFacturasDeServicios>();
    // Feature 012 (T954, US17): la revision diaria de reorden y quiebre, desde Integration:ReorderReview:StartHour.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Inventory.Replenishment.TareaDeRevisionDeReorden(new TimeOnly(Math.Clamp(integracion.ReorderReview.StartHour, 0, 23), 0)));
    // Feature 012 (T721, I4): las alertas DIAN que dependen del tiempo (sin validar, plazo de contingencia, resoluciones por agotar o vencer).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.ElectronicInvoicing.Documents.TareaDeAlertasDeFacturacionElectronica>();
    // Feature 012 (T889, I6): liberar las reservas vencidas y alertar las remisiones sin facturar (no corren antes de I6).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Inventory.Sales.Reservas.TareaDeReservasVencidas());
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Inventory.Sales.Shipments.TareaDeRemisionesSinFacturar());
    // Feature 012 (T932, I6): la alerta diaria de los lotes con existencia proximos a vencer (no corre antes de I6).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>(
        new IngenIA365ERP.Application.Inventory.Catalog.Lots.TareaDeLotesProximosAVencer());
    // Feature 013 (T0059, T39): la replica de valores nacionales en cada pasada y en cada cooperativa (tambien sin Cartera activada).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Common.NationalValues.TareaDeReplicaDeValoresNacionales>();
    // Feature 020 (R1): en cada pasada y cada cooperativa, deja listo lo que necesita cada módulo habilitable encendido (participantes de
    // la bandeja, catálogos sembrados). Así el maestro habilita desde su consola sin que una petición escriba en otra cooperativa.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Platform.Modules.TareaDeAprovisionamientoDeModulos>();
    // Feature 020 (R15, T133): en cada pasada y cada cooperativa, la copia de los conectores que el maestro le habilitó.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Platform.Connectors.TareaDeReplicaDeConectores>();
    // Feature 013 (T0088, T69 b): la revisión diaria de los plazos de las solicitudes del titular (cumplimiento.plazos-del-titular).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Compliance.DataSubjectRequests.TareaDePlazosDelTitular>();
    // Feature 013 (T0307, T75; DT §2.13): la cola de mensajes al deudor. cartera.mensajes reevalua y despacha cada minuto;
    // cartera.entregas consulta la entrega al proveedor cada cuarto de hora. Las dos salen si Cartera no esta activada.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Collections.Tareas.TareaDeMensajesAlDeudor>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Collections.Tareas.TareaDeEntregasAlDeudor>();
    // Feature 013, US2 (T0404, C90): el re-escaneo de deudores y codeudores vivos al aplicarse una carga nueva de listas restrictivas.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Origination.ReEscaneoDeListas>();
    // Feature 013, US3 (T0455; DT §2.13): las tareas del desembolso. cartera.giros-sin-resultado y cartera.garantias-por-vencer una vez al dia;
    // cartera.pagares cada hora (consulta el deposito por el canal sellado). Las tres salen si Cartera no esta activada.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Disbursements.Tareas.TareaDeGirosSinResultado>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Disbursements.Tareas.TareaDePagares>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Disbursements.Tareas.TareaDeGarantiasPorVencer>();
    // Feature 014 (respuesta 86 del dueño): los lotes de documentos al titular que cada cooperativa programa en Documentos.LotesProgramados.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Deposits.Documents.TareaDeLotesDeDocumentos>();
    // Feature 013, US6 (T0585; DT §2.13): cartera.reservas-vencidas una vez al dia (vence las reservas de numero sin usar; sale si Cartera no
    // esta activada).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Origination.Tareas.TareaDeReservasVencidas>();
    // Feature 013, US4 (T0502; DT §2.13): la vigilancia de los procesos de Cartera cada hora (ciclo de ayer, créditos sin causar, tareas diarias).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Processes.Tareas.VigilanciaDeCartera>();
    // Feature 013, US9 (T0707; pregunta E6): cartera.cierre-programado una vez al dia; sale si Cartera no esta activada o el parametro
    // Riesgo.CierreProgramado esta apagado (el defecto: el cierre es manual y la vigilancia alerta pasado el dia limite).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Risk.TareaDeCierreProgramado>();
    // Feature 013, K2 (T0845; DT §2.13): las tareas de la libranza una vez al dia. cartera.archivos-de-descuento alerta los archivos cuya
    // antelacion llego sin generar; cartera.giros-de-pagaduria alerta los giros atrasados y avisa al deudor superado el umbral. Salen sin Cartera activada.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Payroll.Tasks.TareaDeArchivosDeDescuento>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Payroll.Tasks.TareaDeGirosDePagaduria>();
    // Feature 013, K4 (T0944; C64): cartera.etapas-migradas-k4, la tarea de una sola vez del despliegue de K4: pide la corrida que registra la etapa
    // de cobranza migrada si la cooperativa está activada y todavía no la tiene; después no hace nada.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Execution.ITareaProgramada,
        IngenIA365ERP.Application.Lending.Collections.Stages.TareaDeEtapasMigradas>();
    builder.Services.AddSingleton<IngenIA365ERP.API.Integration.ProgramadorDeTareas>();
    if (integracion.ScheduledTasks.Enabled)
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.API.Integration.ProgramadorDeTareas>());

    // Feature 013 (T0225, T0226; T5, PM-13, C59): el procesador de Cartera (ciclo diario, cierre, reapertura y correccion por valor
    // nacional), con el arrendamiento lending.process por cooperativa. Queda registrado aunque este apagado (Lending:Process:Enabled),
    // para que las pruebas conduzcan una pasada a mano.
    builder.Services
        .AddOptions<IngenIA365ERP.API.Integration.OpcionesDelProcesoDeCartera>()
        .Bind(builder.Configuration.GetSection(IngenIA365ERP.API.Integration.OpcionesDelProcesoDeCartera.SectionName))
        .Validate(o => o.Problemas().Count == 0, "La sección Lending:Process de la configuración no es válida; ver OpcionesDelProcesoDeCartera.Problemas.")
        .ValidateOnStart();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Lending.Processes.PasadaDeCartera>();
    builder.Services.AddSingleton<IngenIA365ERP.API.Integration.ProcesadorDeCartera>();
    if (builder.Configuration.GetValue("Lending:Process:Enabled", true))
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.API.Integration.ProcesadorDeCartera>());

    // Feature 012, I2 (T527): el despachador de mensajes de integracion (en linea, lotes programados y ordenados) y la
    // politica de reintentos que aplica RegisterDeliveryResultCommand, desde Integration:Retries (T10).
    builder.Services.Configure<IngenIA365ERP.Application.Common.Integration.ReintentosDeIntegracion>(
        builder.Configuration.GetSection($"{IngenIA365ERP.API.Integration.IntegrationOptions.SectionName}:Retries"));
    builder.Services.AddSingleton<IngenIA365ERP.API.Integration.DespachadorDeMensajes>();
    // Feature 013 (T0076, T0078; T20, CH20): el carácter de producción del despliegue, un solo criterio (IsProduction).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Interfaces.IAmbienteDeDespliegue>(
        new IngenIA365ERP.API.Integration.AmbienteDeDespliegue(builder.Environment.IsProduction()));
    // Feature 015 (T0307; FR-223): los consumidores reales de Treasury y Receipts, siempre. Los dobles de prueba de la 013 y su bandera
    // Lending:TestDoubles:Enabled se retiraron en la fase 19.
    IngenIA365ERP.API.Integration.ConsumidoresDeRecaudoYTesoreria.Registrar(builder.Services);
    if (integracion.Dispatcher.Enabled)
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.API.Integration.DespachadorDeMensajes>());
    // Feature 033 (I2): el barrido de las transacciones entrantes. Integraciones:Procesador:Habilitado = false lo deja registrado sin
    // arrancar (las e2e conducen las pasadas a mano).
    builder.Services.AddSingleton<IngenIA365ERP.API.Integration.BarridoDeEntradas>();
    if (builder.Configuration.GetValue($"{IngenIA365ERP.API.Integration.BarridoDeEntradas.Seccion}:Habilitado", true))
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.API.Integration.BarridoDeEntradas>());

    builder.Services.AddSingleton(sp => new IngenIA365ERP.Storage.Services.NotificationEmailDispatcher(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<IngenIA365ERP.Application.Common.Execution.IEjecutorEnCooperativa>(),
        sp.GetRequiredService<ILogger<IngenIA365ERP.Storage.Services.NotificationEmailDispatcher>>(),
        () => sp.GetRequiredService<IngenIA365ERP.Persistence.Initialization.DatabaseReadiness>().IsReady,
        TimeSpan.FromSeconds(integracion.EmailDispatcher.IntervalSeconds)));
    if (integracion.EmailDispatcher.Enabled)
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.Storage.Services.NotificationEmailDispatcher>());

    // Feature 012 (T37, T38; T065): sella la auditoria de los modulos encadenados y la lleva de
    // COR_AuditOutbox a Mongo, por cooperativa y con el arrendamiento audit.forward.
    builder.Services.AddSingleton(sp => new IngenIA365ERP.Audit.Services.AuditOutboxForwarder(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<IngenIA365ERP.Application.Common.Execution.IEjecutorEnCooperativa>(),
        sp.GetRequiredService<IngenIA365ERP.Audit.Services.SelladoDeAuditoria>(),
        sp.GetRequiredService<ILogger<IngenIA365ERP.Audit.Services.AuditOutboxForwarder>>(),
        () => sp.GetRequiredService<IngenIA365ERP.Persistence.Initialization.DatabaseReadiness>().IsReady));
    if (integracion.AuditForwarder.Enabled)
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.Audit.Services.AuditOutboxForwarder>());

    // === Identity & Security ===
    // Fase 0 (legacy ApplicationUser, JwtBearer, PermissionService).
    builder.Services.AddIdentityServices(builder.Configuration);
    // Feature 021: el token de servicio del canal digital (ES256), sólo para /api/canal/v1.
    IngenIA365ERP.API.Security.CanalServicio.CanalServicioAuthentication.AddCanalServicio(builder.Services, builder.Configuration);
    // Feature 033: el token de las integraciones de entrada (esquema propio; lo elige el selector por ruta del canal).
    IngenIA365ERP.API.Security.Integraciones.IntegracionesAuthentication.AddIntegraciones(builder.Services, builder.Configuration);
    // Feature 005: los handlers preguntan por permisos por el mismo camino que la puerta del
    // endpoint (identidad central → SEC_Users → cooperativa). Va después de Identity para que
    // esta registración sea la que resuelva IPermissionChecker.
    builder.Services.AddScoped<IngenIA365ERP.Application.Payroll.Services.IPermissionChecker, IngenIA365ERP.API.Services.PermisosDelHandler>();
    // Feature 008: los mismos permisos, expuestos al cliente por GET /api/admin/permissions/mine.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.ICurrentUserPermissions, IngenIA365ERP.API.Services.PermisosDelHandler>();
    // Feature 009 (FR-035): sucursales asignadas de quien digita, para el contrato de contabilizacion.
    builder.Services.AddScoped<IngenIA365ERP.Application.Common.Interfaces.Security.IUserBranchScope, IngenIA365ERP.API.Services.UserBranchScope>();
    // T048 (Feature 002) — identidad central federada sobre AdminDbContext.
    // Registra IdentityCore<CentralUserIdentity>, BcryptPasswordHasher,
    // PwnedPasswordService, CentralJwtIssuer, ICentralIdentityProvider.
    // AdminDbContext ya queda registrado por AddPersistenceServices() abajo.
    builder.Services.AddCentralIdentity(builder.Configuration);

    builder.Services.AddSingleton<IRefreshTokenStore, InMemoryRefreshTokenStore>();
    // T075 — cache de permisos efectivos (fallback dev). En producción
    // AddCachingServices registra el RedisPermissionClaimsCache.
    builder.Services.AddSingleton<IPermissionClaimsCache, InMemoryPermissionClaimsCache>();

    // === Proxies conocidos: quien es «el cliente» detras del tunel ===
    // En produccion el trafico entra SOLO por el tunel de Cloudflare
    // (cloudflared → Traefik → API), asi que el socket siempre ve un pod de la red
    // 10.42.0.0/16 y X-Forwarded-For trae «visitante, cloudflared». Con esto,
    // UseForwardedHeaders (primer middleware) deja en Connection.RemoteIpAddress
    // la IP del visitante y en Request.Scheme el https original. ForwardLimit=2
    // son exactamente los dos saltos; un tercero (un X-Forwarded-For que el
    // cliente traiga puesto) no se consume, y solo se cree la cabecera si el
    // socket es de la red conocida —en local, loopback, que viene por defecto—.
    // KnownIPNetworks y no KnownNetworks: en .NET 10 la segunda esta obsoleta y
    // ambas son la misma lista por dentro (DualIPNetworkList).
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 2;
        o.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("10.42.0.0"), 16));
    });

    // === Rate Limiting ===
    builder.Services.AddMemoryCache();
    builder.Services.Configure<IpRateLimitOptions>(options =>
    {
        options.EnableEndpointRateLimiting = true;
        options.StackBlockedRequests = false;
        options.HttpStatusCode = 429;
        // La IP que cuenta es la del visitante, y la trae Cloudflare en
        // CF-Connecting-IP. Hecho medido: con X-Real-IP toda la tabla
        // ADM_CentralUserLoginAttempts tenia IpAddress = 10.42.0.25 —el pod de
        // cloudflared: la IP interna del ultimo salto, no la del visitante—, asi
        // que los 10 logins por minuto y las 1000 peticiones por minuto se
        // aplicaban a TODA la plataforma junta, no a cada quien. Un cliente no
        // puede falsificar esta cabecera porque el origen solo es alcanzable por
        // el tunel y Cloudflare la sobrescribe en el borde; si algun dia hubiera
        // otra entrada directa, esa condicion deja de valer y hay que revisar
        // esto. Sin la cabecera (en local) el paquete cae a
        // Connection.RemoteIpAddress.
        // Se quito ClientIdHeader = "X-Tenant-Id": el limitador por IP solo usa el
        // ClientId para la lista blanca de clientes, que no existe, y la API dejo
        // de leer esa cabecera en la Feature 002 (el tenant sale del JWT).
        options.RealIpHeader = "CF-Connecting-IP";
        options.GeneralRules =
        [
            new RateLimitRule
            {
                Endpoint = "POST:/api/auth/login",
                Period = "1m",
                Limit = 10
            },
            new RateLimitRule
            {
                Endpoint = "POST:/api/auth/refresh",
                Period = "1m",
                Limit = 20
            },
            new RateLimitRule
            {
                Endpoint = "*",
                Period = "1m",
                Limit = 1000
            }
        ];
    });
    builder.Services.AddSingleton<IIpPolicyStore, MemoryCacheIpPolicyStore>();
    builder.Services.AddSingleton<IRateLimitCounterStore, MemoryCacheRateLimitCounterStore>();
    builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();
    builder.Services.AddSingleton<IProcessingStrategy, AsyncKeyLockProcessingStrategy>();
    // Feature 011 (R13): operaciones de adjuntos simultaneas por replica; ver LimiteDeAdjuntos.
    builder.Services.AddLimiteDeAdjuntos(builder.Configuration);
    // Cargas masivas simultaneas por replica (2026-11-06); ver LimiteDeCargas.
    builder.Services.AddLimiteDeCargas(builder.Configuration);

    // === Audit (MongoDB) ===
    builder.Services.AddAuditServices(builder.Configuration);

    // Application layer DI registration (MediatR, FluentValidation, Mapster)
    builder.Services.AddApplicationServices();

    // Feature 012, I4 (T749; contracts/dian.md §2, §11; T40, T47): la facturacion electronica. UNICO sitio que conoce el ensamblado de los
    // adaptadores (ElProveedorTecnologicoSoloLoConoceSuAdaptador). Va despues de AddApplicationServices porque reemplaza sus defectos
    // (sin canales, sin credenciales, esperas del contrato) por los de la seccion ElectronicInvoicing. El procesador de fondo se arranca
    // aqui y solo aqui, esperando DatabaseReadiness; ElectronicInvoicing:Processor:Enabled = false lo deja registrado sin arrancar (la
    // fixture de pruebas conduce las pasadas a mano).
    builder.Services.AddElectronicInvoicing(builder.Configuration,
        sp => sp.GetRequiredService<IngenIA365ERP.Persistence.Initialization.DatabaseReadiness>().IsReady,
        // Feature 028: el canal CONECTA (validez legal) sólo se registra en el proceso de producción.
        procesoDeProduccion: builder.Environment.IsProduction());
    if (builder.Configuration.GetValue("ElectronicInvoicing:Processor:Enabled", true))
    {
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.ElectronicInvoicing.Processor.ProcesadorDeDocumentosElectronicos>());
        // Feature 010 (US6): la cola de la nomina electronica; solo mueve lo que la responsable pidio transmitir (FR-029).
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IngenIA365ERP.ElectronicInvoicing.Processor.ProcesadorDeNominaElectronica>());
    }

    // Feature 023 (research R2, R5; contracts/mensajeria.md): la mensajeria que despierta y reparte el trabajo de fondo. UNICO sitio que
    // conoce el ensamblado del adaptador (SoloElAdaptadorDeMensajeriaConoceAlBroker). Mensajeria:Proveedor = EnProceso (defecto) usa un canal
    // por replica; RabbitMq, colas quorum con confirmacion del broker. Sin broker la API arranca y vende: el barrido hace el trabajo.
    var opcionesDeMensajeria = IngenIA365ERP.Messaging.DependencyInjection.AddMessaging(builder.Services, builder.Configuration,
        sp => sp.GetRequiredService<IngenIA365ERP.Persistence.Initialization.DatabaseReadiness>().IsReady, HealthCheckExtensions.ReadyTag);
    // Feature 041: el asistente integrado. Unico sitio que conoce el adaptador del modelo (ElAsistenteRespetaSusLimites). Sin Asistente:Proveedor
    // no hay modelo: el panel lo dice y nada mas cambia. Las lecturas van por esta misma API con la sesion de quien pregunto.
    IngenIA365ERP.LanguageModels.DependencyInjection.AddLanguageModels(builder.Services, builder.Configuration);
    IngenIA365ERP.Application.Assistant.DependencyInjection.AddAsistente(builder.Services);
    builder.Services.AddHttpClient(IngenIA365ERP.API.Assistant.EjecutorDeLecturasDelUsuario.Cliente, c => c.Timeout = TimeSpan.FromSeconds(60));
    builder.Services.AddScoped<IngenIA365ERP.Application.Assistant.Lecturas.IEjecutorDeLecturasDelUsuario, IngenIA365ERP.API.Assistant.EjecutorDeLecturasDelUsuario>();
    // US8 (research R8): metricas Prometheus de los trabajos de fondo en un puerto aparte, que el Ingress no publica. 0 lo apaga.
    builder.Services.Replace(ServiceDescriptor.Singleton<IngenIA365ERP.Application.Common.Mensajeria.IMedidorDeTrabajos,
        IngenIA365ERP.API.Observability.MetricasDeTrabajos>());
    var puertoDeMetricas = builder.Configuration.GetValue("Metricas:Puerto", 9464);
    if (puertoDeMetricas > 0)
        builder.Services.AddMetricServer(o => o.Port = (ushort)puertoDeMetricas);
    // US7: la bandeja de integracion tambien se despierta por la cola (cualquier replica atiende) cuando hay broker.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Mensajeria.IManejadorDeAviso, IngenIA365ERP.API.Integration.ManejadorDeAvisoDeIntegracion>();
    if (opcionesDeMensajeria.EsRabbitMq && integracion.Dispatcher.Enabled)
        builder.Services.AddHostedService<IngenIA365ERP.API.Integration.AvisadorDeIntegracion>();
    foreach (var servicio in IngenIA365ERP.Messaging.DependencyInjection.ServiciosDeFondo(opcionesDeMensajeria))
        builder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(sp => (Microsoft.Extensions.Hosting.IHostedService)sp.GetRequiredService(servicio));

    // Feature 013 (T0082; T71, T72; contracts/adaptadores-y-archivos.md §2): los canales externos —mensajeria, listas restrictivas y,
    // en sus fases, deposito de valores y centrales—. UNICO sitio que conoce el ensamblado de los adaptadores
    // (LosProveedoresExternosSoloLosConoceSuAdaptador). Va despues de AddApplicationServices porque reemplaza sus defectos (credenciales
    // sin archivo, circuito que no se abre) y suma los adaptadores a sus registros. Lee la seccion ExternalChannels (tiempos por canal y
    // CredentialsPath del Secret erp-canales-externos).
    builder.Services.AddExternalChannels(builder.Configuration);

    // Feature 002 — opciones del flujo de identidad central
    // (URL base del frontend para el enlace de invitaciones, lifetime, etc.).
    builder.Services.Configure<IngenIA365ERP.Application.Common.Configuration.IdentityEmailOptions>(
        builder.Configuration.GetSection(
            IngenIA365ERP.Application.Common.Configuration.IdentityEmailOptions.SectionName));

    // Cuánto vive una sesión (inactividad y duración máxima). Se valida al arrancar:
    // un cero aquí no se descubre con la primera persona expulsada.
    builder.Services
        .AddOptions<IngenIA365ERP.Application.Common.Configuration.PoliticaDeSesionOptions>()
        .Bind(builder.Configuration.GetSection(
            IngenIA365ERP.Application.Common.Configuration.PoliticaDeSesionOptions.SectionName))
        .Validate(o => o.EsValida(out _), "La sección Sesion de la configuración no es válida; ver PoliticaDeSesionOptions.EsValida.")
        .ValidateOnStart();

    // Infrastructure layer DI registrations
    builder.Services.AddPersistenceServices(builder.Configuration);
    // Feature 002 (US2+US3+US4+Phase 4b) — los handlers de identidad central
    // requieren Redis para: IDistributedLock (single-use de invitaciones),
    // ICentralRefreshTokenStore (family rotation), IMfaPendingStore (secret
    // temporal de enrollment), ITenantMembershipReader (cache + pub/sub),
    // IMembershipChangedNotifier (invalidación distribuida), ILoginAttemptCounter
    // (lockout progresivo). El docker-compose levanta Redis en localhost:6379.
    builder.Services.AddCachingServices(builder.Configuration);

    // T030 — Email (MailKit) y T025/T030a — Storage abstractions.
    builder.Services.AddStorageServices(builder.Configuration);
    // Feature 005: el comprobante de pago se pinta con QuestPDF, que solo conoce la API.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Payroll.Services.IPayslipPdfRenderer, IngenIA365ERP.API.Reports.PayslipPdfRenderer>();
    // Feature 010 (US3): el documento de liquidación definitiva para firma, también con QuestPDF.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Payroll.Services.ISettlementDocumentRenderer, IngenIA365ERP.API.Reports.SettlementDocumentPdfRenderer>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Accounting.Documents.IVoucherPdfRenderer, IngenIA365ERP.API.Reports.VoucherPdfRenderer>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Accounting.Taxes.IWithholdingCertificatePdfRenderer, IngenIA365ERP.API.Reports.WithholdingCertificatePdfRenderer>();
    // Feature 012 (I3, T626): el comprobante no electrónico en carta y los documentos de caja (arqueo y comprobante de movimiento).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Inventory.Sales.IRepresentacionDeVentaEnPdf, IngenIA365ERP.API.Reports.SalesDocumentPdfRenderer>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Inventory.Cash.IDocumentosDeCajaEnPdf, IngenIA365ERP.API.Reports.DocumentosDeCajaPdfRenderer>();
    // Feature 015, US2 (T0096): el cierre de la sesión, el cierre del día y el acta de arqueo de Recaudo.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Receipts.Sessions.IDocumentosDeRecaudoEnPdf, IngenIA365ERP.API.Reports.DocumentosDeRecaudoPdfRenderer>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Treasury.Checkbooks.IDocumentosDeTesoreriaEnPdf, IngenIA365ERP.API.Reports.DocumentosDeTesoreriaPdfRenderer>();
    // T1 (fase 35, T0421): el comprobante de pago con el mismo renderizador.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Treasury.Results.IComprobanteDePagoEnPdf, IngenIA365ERP.API.Reports.DocumentosDeTesoreriaPdfRenderer>();
    // Feature 012 (I5, T790): la orden de compra en PDF (la descarga y el envio al proveedor).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Inventory.Purchasing.IOrdenDeCompraEnPdf, IngenIA365ERP.API.Reports.PurchaseOrderPdfRenderer>();
    // 2026-11-12 (decision del dueno): la cotizacion para el cliente en PDF (ver, imprimir y enviar por correo).
    builder.Services.AddSingleton<IngenIA365ERP.Application.Inventory.Sales.Quotes.ICotizacionEnPdf, IngenIA365ERP.API.Reports.SalesQuotePdfRenderer>();
    // Feature 012 (I4, T750): la representacion grafica de los documentos electronicos, una sola plantilla para todos los canales.
    builder.Services.AddSingleton<IngenIA365ERP.Application.ElectronicInvoicing.IRepresentacionGraficaRenderer, IngenIA365ERP.API.Reports.RepresentacionGraficaRenderer>();
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Impresos.IGeneradorDeQr, IngenIA365ERP.API.Reports.GeneradorDeQr>();
    // Feature 013 (T0297): el acta de una sesión de Cartera en PDF. Al cerrar la sesión queda como adjunto de módulo no borrable;
    // reemplaza el SinActaEnPdf que deja Application (por TryAdd) para los anfitriones sin QuestPDF.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Lending.Sessions.IRenderizadorDeActaDeSesion, IngenIA365ERP.API.Reports.ActaDeSesionPdfRenderer>();
    builder.Services.AddScoped<IngenIA365ERP.Application.Lending.Sessions.IActaDeSesionEnPdf, IngenIA365ERP.Application.Lending.Sessions.ActaDeSesionGuardada>();
    // Feature 013, US2 (T0389): la simulación de crédito en PDF (descarga y envío a la persona simulada), sin número ni código.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Lending.Origination.IRenderizadorDeSimulacion, IngenIA365ERP.API.Reports.SimulacionDeCreditoPdfRenderer>();
    // Feature 013, US13 (T0789): los documentos al deudor (plan de pagos, paz y salvo, certificado de saldo) con su código y QR; sin él la emisión no resuelve.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Lending.Documents.IDocumentoDeCarteraRenderer, IngenIA365ERP.API.Reports.DocumentoDeCarteraPdfRenderer>();
    // 2026-11-18: los documentos para firma de la solicitud (pagaré, carta de instrucciones, libranza) desde las plantillas de la cooperativa.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Lending.SignatureDocuments.IDocumentosParaFirmaRenderer, IngenIA365ERP.API.Reports.DocumentosParaFirmaPdfRenderer>();
    // Feature 009: lector de archivos tabulares (catalogo propio, apertura, extracto). ClosedXML solo lo conoce la API.
    builder.Services.AddSingleton<IngenIA365ERP.Application.Common.Interfaces.Files.ITabularFileReader, IngenIA365ERP.API.Reports.Importadores.ClosedXmlTabularFileReader>();

    // T031 — SignalR para el push de notificaciones in-app.
    builder.Services.AddSignalR();
    // T120 — Implementación SignalR de INotificationPusher (US6).
    builder.Services.AddScoped<
        IngenIA365ERP.Application.Notifications.Contracts.INotificationPusher,
        IngenIA365ERP.API.Hubs.SignalRNotificationPusher>();

    // T136 — Health checks: /health/live (proceso) y /health/ready (deps).
    builder.Services.AddIngenIaHealthChecks(builder.Configuration);
    builder.Services.AddPrecalentamiento(builder.Configuration);
    builder.Services.AddHostedService<PrecalentamientoDeLaApi>();

    var app = builder.Build();

    // Feature 013 (T0076; T15): un solo consumidor por destino de la bandeja. Dos IDestinoDeMensajes con el mismo destino hacen fallar
    // el arranque con Integration.Destination.DuplicateConsumer (antes el despachador tomaba el primero sin avisar).
    using (var ambitoDeConsumidores = app.Services.CreateScope())
    {
        IngenIA365ERP.Application.Common.Integration.ConsumidoresPorDestino.Validar(
            ambitoDeConsumidores.ServiceProvider.GetServices<IngenIA365ERP.Application.Common.Integration.IDestinoDeMensajes>());
    }

    // Feature 004 (T019/T020) — bitacora de arranque de base de datos.
    // La validacion fail-fast de la seccion Database corre via ValidateOnStart
    // al iniciar el host (Database.InvalidProvider / ConnectionStringMissing);
    // aqui solo se deja constancia del proveedor efectivo. TODA cadena citada
    // pasa por el masker (FR-006).
    {
        var dbOpts = app.Services
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<IngenIA365ERP.Persistence.Providers.DatabaseOptions>>()
            .Value;
        var providerOrigin = Environment.GetEnvironmentVariable("Database__Provider") is not null
            ? "variable de entorno"
            : "appsettings";
        Log.Information(
            "Base de datos: proveedor {Provider} (origen: {Origin}) — operativa {Conn} — admin {AdminConn} — AutoMigrate={AutoMigrate} RunParametricSeed={RunParametricSeed} RunTestSeed={RunTestSeed}",
            dbOpts.ProviderKey,
            providerOrigin,
            IngenIA365ERP.Persistence.Providers.ConnectionStringMasker.Mask(dbOpts.GetActiveConnectionString()),
            IngenIA365ERP.Persistence.Providers.ConnectionStringMasker.Mask(dbOpts.GetActiveAdminConnectionString()),
            dbOpts.AutoMigrate,
            dbOpts.Seed.RunParametricSeed,
            dbOpts.Seed.RunTestSeed?.ToString() ?? "(default por ambiente)");

        Log.Information("{Resumen}", InfraestructuraConfiguracion.Describir(app.Configuration));
    }

    // Initialize MongoDB collections and indexes
    var mongoInit = app.Services.GetRequiredService<MongoDbInitializer>();
    await mongoInit.InitializeDefaultAsync();

    // Feature 004 (T037): los seeders Phase 0 (catálogo de permisos, roles
    // built-in, SEC_Users admin) ya NO corren aquí — viven en el framework de
    // seeding (PhaseZeroSecuritySeeder) y los dispara el
    // DatabaseInitializerHostedService DESPUÉS de migrar. IdentitySeedData
    // (AspNetUsers legacy) quedó retirado: sus tablas no existen en
    // instalaciones greenfield.

    // Configure the HTTP request pipeline

    // PRIMERO: corrige RemoteIpAddress y Scheme con lo que dejaron los proxies
    // conocidos (opciones arriba, «Proxies conocidos»). Todo lo que sigue —el
    // limitador, la auditoria de ingresos, HSTS, la redireccion a https— lee
    // esos dos campos y tiene que verlos ya corregidos.
    app.UseForwardedHeaders();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
    else
    {
        // T137 — HSTS solo en prod (en dev HTTP local rompería).
        app.UseHsts();
    }

    app.UseSecurityHeaders();
    app.UseHttpsRedirection();
    // Red de seguridad de excepciones. Va lo mas arriba posible, para envolver
    // tambien lo que revienta en los middleware de abajo.
    //
    // No habia ninguna: cualquier excepcion no capturada salia como 500 crudo, sin
    // el envelope {code,message,traceId} que el resto de la API respeta, y en
    // Development con la traza entera. Dos consecuencias: la interfaz no sabia
    // pintar el error —mostraba un mensaje vacio— y quien depuraba perseguia
    // sintomas en vez de causas.
    //
    // Importa especialmente ahora: la fabrica de ErpTenantInfo lanza a proposito
    // cuando una peticion llega sin cooperativa resuelta, y eso tiene que verse como
    // un error con codigo, no como una pared de texto.
    app.UseExceptionHandler(rama => rama.Run(async contexto =>
    {
        var fallo = contexto.Features.Get<IExceptionHandlerFeature>()?.Error;

        // 2026-11-12: el cliente abandono la peticion (CancelacionDelClienteMiddleware la atrapa mas
        // adentro; esto cubre lo que cancele antes de llegar alli). No es un error ni lleva sobre.
        if (IngenIA365ERP.API.Middleware.CancelacionDelClienteMiddleware.EsDelCliente(fallo, contexto))
        {
            contexto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ExcepcionNoControlada")
                .LogInformation("{Metodo} {Ruta} cancelada por el cliente.", contexto.Request.Method, contexto.Request.Path);
            contexto.Response.StatusCode = IngenIA365ERP.API.Middleware.CancelacionDelClienteMiddleware.EstadoCanceladaPorElCliente;
            return;
        }

        // Feature 009: la carrera de edicion que ApplicationDbContext traduce a
        // ConcurrencyConflictException salia de aqui como 500 Generic.Unexpected, cuando el
        // ErrorEnvelopeFilter promete 409 para Concurrency.*. Es el usuario quien puede
        // resolverla (refrescar y reintentar), asi que se le dice.
        if (fallo is IngenIA365ERP.Domain.Exceptions.ConcurrencyConflictException conflicto)
        {
            contexto.Response.StatusCode = StatusCodes.Status409Conflict;
            contexto.Response.ContentType = "application/json";
            await contexto.Response.WriteAsJsonAsync(new
            {
                code = IngenIA365ERP.Application.Common.Models.Error.StaleRowVersion.Code,
                message = conflicto.Message,
                traceId = contexto.TraceIdentifier,
            });
            return;
        }

        // Un cuerpo que no se pudo leer (JSON malformado, un enum con un nombre que no existe…)
        // es un 400 con el motivo, no un 500: con ThrowOnBadRequest (abajo) llega aqui en todos los
        // ambientes y sale con el sobre de siempre. Antes, en Development revantaba como 500
        // «Generic.Unexpected» y en produccion salia un 400 vacio que la pantalla mostraba como
        // «Error HTTP 400» sin decir que estaba mal.
        if (fallo is BadHttpRequestException mala)
        {
            var motivo = mala.InnerException is System.Text.Json.JsonException json && !string.IsNullOrWhiteSpace(json.Message)
                ? json.Message
                : mala.Message;
            contexto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ExcepcionNoControlada")
                .LogWarning("Cuerpo invalido en {Metodo} {Ruta}: {Motivo}", contexto.Request.Method, contexto.Request.Path, motivo);
            contexto.Response.StatusCode = mala.StatusCode;
            contexto.Response.ContentType = "application/json";
            await contexto.Response.WriteAsJsonAsync(new
            {
                code = "Request.BodyInvalid",
                message = "La solicitud no tiene el formato esperado: " + motivo,
                traceId = contexto.TraceIdentifier,
            });
            return;
        }

        contexto.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("ExcepcionNoControlada")
            .LogError(fallo, "Excepcion no controlada en {Metodo} {Ruta}.",
                contexto.Request.Method, contexto.Request.Path);

        contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
        contexto.Response.ContentType = "application/json";

        // Sin detalles del fallo en el cuerpo, ni en Development: el traceId lleva
        // a la linea del registro, que si los tiene.
        await contexto.Response.WriteAsJsonAsync(new
        {
            code = "Generic.Unexpected",
            message = "Ocurrio un error inesperado al procesar la solicitud.",
            traceId = contexto.TraceIdentifier,
        });
    }));

    app.UseSerilogRequestLogging();
    // Despues del registro de la peticion: la que el cliente abandona se registra como 499 (Information), no como 500.
    app.UseCancelacionDelCliente();
    app.UseIpRateLimiting();
    app.UseCors("AllowFrontend");
    // T048: orden estricto — Authentication primero para que TenantResolution
    // pueda leer el claim active_tenant_id (T044). CentralIdentityChallenge
    // envuelve respuestas 401 vacías en el envelope JSON canónico (T045).
    app.UseAuthentication();
    app.UseCentralIdentityChallenge();
    app.UseTenantResolution();
    app.UseAuthorization();
    // Despues de autorizar: una peticion sin sesion no ocupa un cupo de adjuntos.
    app.UseRateLimiter();
    // T074 — convierte cualquier 404 bajo /api/* en el envelope canónico,
    // haciendo indistinguible "endpoint no existe" vs "no tienes permiso".
    app.UseNotFoundEnvelope();

    // Map Carter endpoints
    app.MapCarter();

    // T031 — Hub de notificaciones (autenticación JWT obligatoria por [Authorize]).
    app.MapHub<NotificationsHub>("/hubs/notifications");

    // Health check endpoint
    app.MapIngenIaHealthChecks();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// Make the implicit Program class accessible to integration tests
public partial class Program;
