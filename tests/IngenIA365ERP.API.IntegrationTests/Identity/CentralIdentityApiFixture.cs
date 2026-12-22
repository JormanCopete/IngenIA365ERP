using IngenIA365ERP.Application.Tests.ElectronicInvoicing.Canales.Conecta;
using System.Data.Common;
using IngenIA365ERP.Application.Common.Interfaces.Notifications;
using IngenIA365ERP.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DotNet.Testcontainers.Containers;
using Testcontainers.MongoDb;
using Testcontainers.MsSql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

namespace IngenIA365ERP.API.IntegrationTests.Identity;

/// <summary>
/// Fixture de integración de Identidad Central, PARAMETRIZADA POR PROVEEDOR
/// desde el feature 004 (T052, D-11): la variable <c>DB_PROVIDER</c>
/// (PostgreSql | SqlServer; default PostgreSql — clarificación #5) decide el
/// contenedor. El esquema YA NO sale de los DDL congelados: lo aprovisiona el
/// propio <c>DatabaseInitializerHostedService</c> de la aplicación con las
/// migraciones EF del proveedor (la fuente única de verdad) + seed paramétrico
/// — con lo cual cada corrida de la suite valida también el arranque real.
///
/// <para>
/// Feature 011: una subclase puede levantar algo más antes del host (<see cref="AntesDeArrancarAsync"/>)
/// y ajustar el host (<see cref="ConfigurarHost"/>). Así existe <c>ApiConAlmacenS3Fixture</c>, el mismo
/// host con los adjuntos en MinIO en vez del disco.
/// </para>
/// </summary>
public class CentralIdentityApiFixture : IAsyncLifetime
{
    public const string MasterEmail = "master@integration.test";
    public const string MasterPassword = "Master-Integration-2026!";

    public static readonly string ProviderKey =
        (Environment.GetEnvironmentVariable("DB_PROVIDER") ?? "PostgreSql")
            .Equals("SqlServer", StringComparison.OrdinalIgnoreCase)
        ? "SqlServer"
        : "PostgreSQL";

    private readonly IDatabaseContainer _db = ProviderKey == "SqlServer"
        ? new MsSqlBuilder()
            .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
            .WithPassword("IngenIA365_Test2026!")
            .Build()
        : new PostgreSqlBuilder()
            .WithImage("postgres:17")
            .WithUsername("ingenia")
            .WithPassword("IngenIA365_Test2026!")
            .WithDatabase("ingenia365erp_test")
            // Una base por cooperativa y un pool por base: con las cooperativas aisladas de «Inventario e2e» (feature 012) las
            // 100 conexiones por defecto se agotaban («53300: sorry, too many clients already») a mitad de la suite.
            .WithCommand("-c", "max_connections=1000")
            .Build();

    private readonly MongoDbContainer _mongo = new MongoDbBuilder()
        .WithImage("mongo:7")
        .Build();

    // Una ranura de Redis por cooperativa (TenantCacheSlotAllocator): con las 16 bases por defecto
    // caben 15, y la colección «Inventario e2e» (feature 012) crea una cooperativa aislada por caso;
    // pasada la decimoquinta, el aprovisionamiento fallaba con Cache.TenantSlotsExhausted y la
    // cooperativa no llegaba a Ready. 256 bases sobran para todas las colecciones de un host.
    private readonly RedisContainer _redis = new RedisBuilder()
        .WithImage("redis:7-alpine")
        .WithCommand("--databases", "256")
        .Build();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>
    /// El directorio de credenciales de facturación electrónica de este host (<c>ElectronicInvoicing:CredentialsPath</c>, feature 012, I4):
    /// temporal, uno por fixture; se borra al cerrar.
    /// </summary>
    public string DirectorioDeCredenciales { get; } =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ingenia-fe-cred-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>
    /// El directorio de credenciales de los canales externos de Cartera y de la plataforma (<c>ExternalChannels:CredentialsPath</c>,
    /// feature 013, T0013): temporal, uno por fixture; se borra al cerrar. Los canales <c>SIMULADO</c> y <c>CARGA-PROPIA</c> no
    /// piden archivo; la prueba de credenciales escribe aquí.
    /// </summary>
    public string DirectorioDeCredencialesDeCanales { get; } =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ingenia-canales-cred-" + Guid.NewGuid().ToString("N"))).FullName;
    public CapturingEmailSender Emails { get; } = new();

    /// <summary>Feature 021 (T152): la llave ES256 del canal digital de esta corrida, para firmar tokens de servicio en las pruebas.</summary>
    public CanalDigital.CanalSateliteDePruebas CanalSatelite { get; } = new();

    public System.Security.Cryptography.ECDsa LlaveDelCanal { get; } = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

    public const string KidDelCanal = "canal-pruebas";

    /// <summary>Lo que una subclase necesita levantado antes que el host (un almacén, por ejemplo).</summary>
    protected virtual Task AntesDeArrancarAsync() => Task.CompletedTask;

    /// <summary>El último ajuste del host, después de los de esta fixture.</summary>
    protected virtual void ConfigurarHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) { }

    /// <summary>Lo que una subclase tiene que cerrar después del host.</summary>
    protected virtual Task DespuesDeCerrarAsync() => Task.CompletedTask;

    /// <summary>
    /// Arranca el host. Por defecto en memoria (TestServer), que es lo que usan las pruebas por HTTP. Las pruebas de navegador
    /// (feature 036) necesitan un puerto de verdad y lo arrancan con Kestrel (<c>UseKestrel</c> y <c>StartServer</c>).
    /// </summary>
    protected virtual void ArrancarHost(WebApplicationFactory<Program> fabrica) => _ = fabrica.Server;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            ((DotNet.Testcontainers.Containers.IContainer)_db).StartAsync(),
            _mongo.StartAsync(),
            _redis.StartAsync(),
            AntesDeArrancarAsync());

        var operationalConnection = _db.GetConnectionString();
        var adminConnection = WithDatabaseName(operationalConnection,
            ProviderKey == "SqlServer" ? "IngenIA365ERP_AdminTest" : "ingenia365erp_admin_test");

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Feature 004: la seccion Database gobierna el motor. AutoMigrate
            // aprovisiona el esquema al arrancar el host de test (fuente de
            // verdad = migraciones EF del proveedor).
            builder.UseSetting("Database:Provider", ProviderKey);
            builder.UseSetting($"Database:ConnectionStrings:{ProviderKey}", operationalConnection);
            builder.UseSetting($"Database:AdminConnectionStrings:{ProviderKey}", adminConnection);
            builder.UseSetting("Database:AutoMigrate", "true");
            builder.UseSetting("Database:Seed:RunParametricSeed", "true");
            builder.UseSetting("Database:Seed:RunTestSeed", "false");

            // Claves legacy que otras piezas (health, herramientas Fase 0) aun leen.
            builder.UseSetting("ConnectionStrings:DefaultConnection", operationalConnection);
            builder.UseSetting("ConnectionStrings:TenantConnection", adminConnection);
            builder.UseSetting("ConnectionStrings:SqlServer", operationalConnection);
            builder.UseSetting("ConnectionStrings:SqlServerAdmin", adminConnection);
            builder.UseSetting("MongoDb:ConnectionString", _mongo.GetConnectionString());
            builder.UseSetting("MongoDb:DatabaseName", "IngenIA365ERP_Audit_Test");
            builder.UseSetting("ConnectionStrings:MongoDB", _mongo.GetConnectionString());
            builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
            builder.UseSetting("Redis:ConnectionString", _redis.GetConnectionString());
            // Pwned check apagado: los tests no deben depender de un servicio externo.
            builder.UseSetting("PwnedPassword:Enabled", "false");

            // Correo saliente «configurado» a ojos de IOutboundEmailStatus (feature 005): el
            // envío de comprobantes se niega antes de intentar si la sección Smtp no declara
            // host, puerto y remitente. El transporte real está sustituido por
            // CapturingEmailSender, así que nada sale de la máquina.
            builder.UseSetting("Smtp:Host", "smtp.integration.test");
            builder.UseSetting("Smtp:Port", "25");
            builder.UseSetting("Smtp:FromAddress", "noresponder@integration.test");

            // La suite no depende de nada que git ignore (2026-09-23): hasta esa fecha
            // el host sólo arrancaba con appsettings.Development.json (WebAuthn), las
            // credenciales del maestro de appsettings.Development.local.json y las
            // llaves de Keys/, los tres locales de cada máquina. En un clon limpio o en
            // un worktree todas las pruebas caían en ObjectDisposedException.
            //
            // Llaves RS256 propias de esta corrida, en una carpeta temporal: la API las
            // carga por ruta y, si no existen, sólo genera una efímera fuera de
            // Production según ASPNETCORE_ENVIRONMENT del PROCESO, que aquí no está.
            var (privada, publica) = CrearLlavesJwt();
            builder.UseSetting("JwtSettings:PrivateKeyPath", privada);
            builder.UseSetting("JwtSettings:PublicKeyPath", publica);

            // WebAuthn no tiene valor por defecto a propósito (cambiarlo invalida las
            // llaves inscritas): el host no arranca sin él.
            builder.UseSetting("WebAuthn:RelyingPartyId", "localhost");
            builder.UseSetting("WebAuthn:RelyingPartyName", "IngenIA365ERP (pruebas)");
            builder.UseSetting("WebAuthn:OrigenesPermitidos:0", "https://localhost:7200");

            // Feature 021 (T152): la llave pública del canal de esta corrida; las pruebas firman con LlaveDelCanal.
            builder.UseSetting($"CanalServicio:LlavesPublicas:{KidDelCanal}", LlaveDelCanal.ExportSubjectPublicKeyInfoPem());

            // El maestro que siembra el host es el mismo que usa la fixture: sin
            // credenciales, el sembrador se niega a arrancar una instalación sin gobierno.
            builder.UseSetting("MasterAdmin:Email", MasterEmail);
            builder.UseSetting("MasterAdmin:Password", MasterPassword);

            // Feature 012 (T008; decisiones-transversales T10, T47): los trabajos de fondo nuevos
            // de la plataforma arrancan APAGADOS en las pruebas. Un despachador, un reenviador o un
            // programador corriendo por su cuenta harían que una e2e viera efectos a destiempo; las
            // pruebas conducen cada pasada a mano. Las enlaza
            // IntegrationOptions (T049) y las consultan el despachador (I2), AuditOutboxForwarder
            // (T065), ProgramadorDeTareas (T050) y el despachador de correo (T47).
            builder.UseSetting("Integration:Dispatcher:Enabled", "false");
            builder.UseSetting("Integration:AuditForwarder:Enabled", "false");
            builder.UseSetting("Integration:ScheduledTasks:Enabled", "false");
            builder.UseSetting("Integration:EmailDispatcher:Enabled", "false");
            // Feature 012, I4 (T749): el procesador de documentos electrónicos también queda registrado sin arrancar; las pruebas conducen
            // sus pasadas a mano.
            builder.UseSetting("ElectronicInvoicing:Processor:Enabled", "false");
            // Feature 023: sin servidor de métricas (decenas de hosts en paralelo chocarían en el puerto) y con la cola en proceso SIN consumidor:
            // como el procesador está apagado, las pruebas conducen cada intento a mano (pasadas o «Reintentar ahora»). ApiConMensajeriaFixture
            // usa RabbitMQ y consume, como en los ambientes.
            builder.UseSetting("Metricas:Puerto", "0");
            builder.UseSetting("Mensajeria:Proveedor", "EnProceso");
            builder.UseSetting("Mensajeria:Consumir", "false");
            // Las credenciales de los canales (contracts/dian.md §11): un directorio temporal por fixture en lugar del Secret montado.
            // Las e2e de I4 escriben ahí {tenantPublicId}.{canal}.json (T685).
            builder.UseSetting("ElectronicInvoicing:CredentialsPath", DirectorioDeCredenciales);
            // Feature 013 (T0013; decisiones-transversales T5, T20): el ProcesadorDeCartera queda registrado sin arrancar (las
            // pruebas corren cada tanda a mano) y los canales externos leen sus credenciales de un directorio temporal. Feature 015:
            // Recaudo y Tesorería reales los activa RecaudoYTesoreriaE2E.RegistrarYActivarAsync; los dobles de prueba y su bandera
            // Lending:TestDoubles:Enabled se retiraron (T0307).
            builder.UseSetting("Lending:Process:Enabled", "false");
            // Feature 033: el barrido de las integraciones de entrada no corre; las e2e procesan y entregan cada transacción a mano.
            builder.UseSetting("Integraciones:Procesador:Habilitado", "false");
            builder.UseSetting("ExternalChannels:CredentialsPath", DirectorioDeCredencialesDeCanales);

            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IEmailSender>(Emails));
                // Feature 021, fase 18: el satélite de pruebas (configurado, sin intentos; los reversos quedan anotados).
                services.Replace(ServiceDescriptor.Singleton<IngenIA365ERP.Application.Channel.Common.ICanalSatelite>(CanalSatelite));

                // En PostgreSQL cada cooperativa nace copiando una base plantilla ya migrada en vez de migrar desde cero
                // (2026-11-15): la suite completa bajó de 1 h 30 a 1 h 05 min sobre la base consolidada. El aprovisionador real sigue
                // corriendo después de la copia. SQL Server queda como estaba.
                if (ProviderKey == "PostgreSQL")
                    Infrastructure.AprovisionadorDesdePlantilla.Registrar(services);

                // Feature 015, T0299/T0300 (FR-224): el arnés de las e2e del contrato, que llama a los contratos de Cartera como Recaudo real (REC).
                services.AddSingleton<Carter.ICarterModule, Receipts.RecaudoEnsayoDelContrato>();

                // Feature 012, I2 (T471, T472): el reloj de la suite (desfase cero = el real) y los dobles de la
                // integración contable, que sólo muerden en la cooperativa que una prueba marca.
                services.AddSingleton<IngenIA365ERP.API.Services.DateTimeService>();
                services.RemoveAll<IngenIA365ERP.Application.Common.Interfaces.IDateTimeService>();
                services.AddSingleton<IngenIA365ERP.Application.Common.Interfaces.IDateTimeService>(sp =>
                    new Integration.RelojDeLaSuite(sp.GetRequiredService<IngenIA365ERP.API.Services.DateTimeService>()));
                services.AddSingleton(Dobles);
                services.AddScoped<IngenIA365ERP.Application.Accounting.Inventory.ContabilidadParaInventario>();
                services.RemoveAll<IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaInventario>();
                services.AddScoped<IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaInventario, Integration.ContabilidadParaInventarioConDoble>();
                // Feature 013, US2 (T0384): el patrimonio técnico que marca una prueba de Cartera; desde US7 (bloque C) el doble envuelve al
                // adaptador real (ContabilidadParaCartera) y además «no responde» a la validación previa en la cooperativa marcada.
                services.AddScoped<IngenIA365ERP.Application.Accounting.Lending.ContabilidadParaCartera>();
                services.RemoveAll<IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaCartera>();
                services.AddScoped<IngenIA365ERP.Application.Common.Integration.Accounting.IContabilidadParaCartera, Integration.ContabilidadParaCarteraConDoble>();
                services.AddScoped<IngenIA365ERP.Application.Accounting.Integration.DestinoContabilidad>();
                var destinos = services.Where(d => d.ServiceType == typeof(IngenIA365ERP.Application.Common.Integration.IDestinoDeMensajes)
                    && d.ImplementationType == typeof(IngenIA365ERP.Application.Accounting.Integration.DestinoContabilidad)).ToList();
                foreach (var d in destinos) services.Remove(d);
                services.AddScoped<IngenIA365ERP.Application.Common.Integration.IDestinoDeMensajes, Integration.DestinoContabilidadConDoble>();

                // Feature 012, I4 (T687): un segundo canal, PRUEBA, para ensayar el cambio de canal con vigencia sobre el simulado.
                services.AddSingleton<IngenIA365ERP.Application.ElectronicInvoicing.Channels.ICanalDeEmisionElectronica>(sp =>
                    new ElectronicInvoicing.CanalDePruebaE2E(sp.GetRequiredService<IngenIA365ERP.ElectronicInvoicing.Channels.Simulado.CanalSimulado>()));

                // Feature 028 (T050): el canal CONECTA-PRUEBAS contra un IngenIA Conecta falso en memoria. Se construye aquí con sus propias
                // opciones (la configuración del host no trae extremos de Conecta, así la raíz de composición no registra otro).
                services.AddSingleton<ConectaStubHandler>();
                services.AddSingleton<IngenIA365ERP.Application.ElectronicInvoicing.Channels.ICanalDeEmisionElectronica>(sp =>
                    new IngenIA365ERP.ElectronicInvoicing.Channels.Conecta.CanalConecta(
                        IngenIA365ERP.Application.ElectronicInvoicing.Canonical.EsquemaDelCanonico.CanalConectaPruebas,
                        new FabricaDeClientesDePrueba(sp.GetRequiredService<ConectaStubHandler>()),
                        Microsoft.Extensions.Options.Options.Create(ElectronicInvoicing.CanalConectaE2E.Opciones()),
                        new IngenIA365ERP.ElectronicInvoicing.Channels.Conecta.TokensDeConecta(),
                        sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IngenIA365ERP.ElectronicInvoicing.Channels.Conecta.CanalConecta>>()));
            });

            ConfigurarHost(builder);
        });

        // Forzar arranque del host (dispara el DatabaseInitializerHostedService:
        // espera BD → lock → migra admin + operativa → seed parametrico).
        ArrancarHost(Factory);

        // Antes de la primera escritura: que el host hable con NUESTRO contenedor.
        Infrastructure.InfraestructuraDeLaSuite.ExigirQueElHostHableConElContenedor(
            Factory.Services, operationalConnection);

        await SeedMasterAdminAsync();
    }

    public HttpClient CreateClient() => Factory.CreateClient();

    /// <summary>Los dobles de la integración contable (T472), inertes salvo en la cooperativa que una prueba marca.</summary>
    public Integration.DoblesDeIntegracion Dobles { get; } = new();

    /// <summary>El conductor del despachador de mensajes (T471): pasadas a mano, comandos como el proceso y el reloj.</summary>
    public Integration.ConductorDelDespachador Despachador => new(this);

    /// <summary>
    /// Una pasada del <see cref="IngenIA365ERP.Audit.Services.AuditOutboxForwarder"/> sobre la cooperativa
    /// indicada (feature 012, T008, T065): toma su arrendamiento <c>audit.forward</c>, sella lo pendiente de
    /// <c>COR_AuditOutbox</c> en la cadena, lo lleva a Mongo y ancla. El reenviador está apagado en las
    /// pruebas (<c>Integration:AuditForwarder:Enabled = false</c>), así que la auditoría de los módulos
    /// encadenados sólo llega a Mongo cuando una prueba lo pide. Devuelve cuántos eventos llevó.
    /// </summary>
    public Task<int> ReenviarAuditoriaAsync(Guid tenantPublicId, CancellationToken ct = default) =>
        Factory.Services.GetRequiredService<IngenIA365ERP.Audit.Services.AuditOutboxForwarder>()
            .ReenviarUnaPasadaAsync(tenantPublicId, ct);

    /// <summary>
    /// Una pasada del <see cref="IngenIA365ERP.API.Integration.ProgramadorDeTareas"/> sobre la cooperativa
    /// indicada (feature 012, T008, T050): toma su arrendamiento <c>scheduled.tasks</c>, corre las
    /// <see cref="IngenIA365ERP.Application.Common.Execution.ITareaProgramada"/> a las que les toca y lo suelta.
    /// El programador está apagado en las pruebas (<c>Integration:ScheduledTasks:Enabled = false</c>), así que
    /// sólo corre cuando una prueba lo pide.
    /// </summary>
    public Task CorrerTareasProgramadasAsync(Guid tenantPublicId, CancellationToken ct = default) =>
        Factory.Services.GetRequiredService<IngenIA365ERP.API.Integration.ProgramadorDeTareas>()
            .CorrerUnaPasadaAsync(tenantPublicId, ct);

    /// <summary>
    /// Corre <b>una</b> tarea programada por su nombre en la cooperativa, ahora y sin mirar su horario (<c>DebeCorrer</c>) ni si
    /// ya corrió hoy: el «disparo manual» de las e2e del comercio (feature 012, T443). <see cref="CorrerTareasProgramadasAsync"/>
    /// respeta el horario de cada tarea (la revisión de eventos RADIAN corre desde las 6:00 de Colombia), así que una prueba
    /// que corre de madrugada no la vería correr.
    /// </summary>
    public async Task CorrerTareaAsync(Guid tenantPublicId, string nombreDeLaTarea, CancellationToken ct = default)
    {
        var tarea = Factory.Services.GetServices<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>()
            .Single(t => t.Nombre == nombreDeLaTarea);
        IngenIA365ERP.Application.Common.Interfaces.TenantDirectoryEntry cooperativa;
        using (var alcance = Factory.Services.CreateScope())
        {
            cooperativa = (await alcance.ServiceProvider.GetRequiredService<IngenIA365ERP.Application.Common.Interfaces.ITenantDirectory>()
                .ListActiveAsync(ct)).Single(c => c.PublicId == tenantPublicId);
        }
        var origen = IngenIA365ERP.Application.Common.Execution.Actor.OrigenDeTarea(tarea.Nombre);
        await Factory.Services.GetRequiredService<IngenIA365ERP.Application.Common.Execution.IEjecutorEnCooperativa>().EjecutarAsync(
            cooperativa, IngenIA365ERP.Application.Common.Execution.Actor.ProcesoDeIntegracion(origen), origen,
            (servicios, c) => tarea.EjecutarAsync(servicios, c), ct);
    }

    /// <summary>
    /// Feature 015 (T0008; decisiones-transversales §2.5): corre, en orden de nombre, <b>todas</b> las tareas programadas cuyo nombre empieza por
    /// <paramref name="prefijo"/> (<c>recaudo.</c>, <c>tesoreria.</c>) con <see cref="CorrerTareaAsync"/>: el lote del día, el cuadre diario,
    /// las sesiones olvidadas, la antigüedad y la vigilancia, como si hubiera pasado la hora de corte. El programador, el despachador y el
    /// reenvío de auditoría siguen apagados: las e2e los conducen a mano. Devuelve los nombres de las tareas que corrió.
    /// </summary>
    public async Task<IReadOnlyList<string>> CorrerTareasDelModuloAsync(Guid tenantPublicId, string prefijo, CancellationToken ct = default)
    {
        var nombres = Factory.Services.GetServices<IngenIA365ERP.Application.Common.Execution.ITareaProgramada>()
            .Select(t => t.Nombre)
            .Where(n => n.StartsWith(prefijo, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var nombre in nombres)
            await CorrerTareaAsync(tenantPublicId, nombre, ct);
        return nombres;
    }

    /// <summary>Secreto TOTP del maestro, una vez inscrito. Lo usa <see cref="IniciarSesionMaestroAsync"/>.</summary>
    private string? _secretoMaestro;

    /// <summary>El mismo secreto para los recorridos de navegador, que entran como el maestro por la pantalla. Nulo antes de su primer ingreso.</summary>
    public string? SecretoDelMaestro => _secretoMaestro;

    /// <summary>
    /// Inicia sesión como maestro y devuelve su access token, recorriendo el
    /// segundo factor de verdad.
    ///
    /// <para>
    /// El maestro ya no entra con sólo contraseña: era la cuenta con más poder
    /// del sistema —crear cooperativas, apagar la política de MFA de una
    /// cooperativa ajena, borrar el segundo factor de cualquiera— y la única que
    /// no tenía segundo factor. Este método hace lo que hará una persona: si no
    /// está inscrito, se inscribe; después verifica.
    /// </para>
    ///
    /// <para>
    /// Vive en la fixture y no en cada prueba a propósito: media suite necesita
    /// un token de maestro, y si cada una improvisa el flujo, cambiar la política
    /// de MFA obligaría a tocar quince archivos.
    /// </para>
    /// </summary>
    public async Task<string> IniciarSesionMaestroAsync(HttpClient http) =>
        (await SesionMaestroAsync(http)).GetProperty("accessToken").GetString()
        ?? throw new InvalidOperationException("mfa/verify no devolvió accessToken para el maestro.");

    /// <summary>
    /// La sesión completa del maestro, no sólo su access token: quien pruebe el
    /// refresh o el cierre de sesión necesita el resto del cuerpo.
    /// </summary>
    public async Task<System.Text.Json.JsonElement> SesionMaestroAsync(HttpClient http)
    {
        var login = await PostAsync(http, "/api/auth/login",
            new { email = MasterEmail, password = MasterPassword });
        var cuerpo = await LeerAsync(login);
        var reto = cuerpo.GetProperty("challenge").GetString();

        if (reto == "MfaEnrollmentRequired")
        {
            await InscribirMfaAsync(http, cuerpo.GetProperty("challengeToken").GetString()!);

            login = await PostAsync(http, "/api/auth/login",
                new { email = MasterEmail, password = MasterPassword });
            cuerpo = await LeerAsync(login);
            reto = cuerpo.GetProperty("challenge").GetString();
        }

        if (reto != "MfaRequired")
        {
            throw new InvalidOperationException(
                $"El login del maestro devolvió challenge='{reto}'. Se esperaba MfaRequired: " +
                "si el maestro vuelve a entrar sin segundo factor, el arreglo se revirtió.");
        }

        var verify = await PostAsync(http, "/api/auth/mfa/verify", new
        {
            code = CodigoTotp(_secretoMaestro!),
            useRecoveryCode = false,
        }, cuerpo.GetProperty("challengeToken").GetString());

        return await LeerAsync(verify);
    }

    private async Task InscribirMfaAsync(HttpClient http, string tokenDeInscripcion)
    {
        var inicio = await PostAsync(http, "/api/profile/mfa/enroll", new { }, tokenDeInscripcion);
        _secretoMaestro = (await LeerAsync(inicio)).GetProperty("secretBase32").GetString();

        var confirmar = await PostAsync(http, "/api/profile/mfa/confirm",
            new { code = CodigoTotp(_secretoMaestro!) }, tokenDeInscripcion);

        if (!confirmar.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"No se pudo inscribir el MFA del maestro: {(int)confirmar.StatusCode} " +
                await confirmar.Content.ReadAsStringAsync());
        }
    }

    /// <summary>Código TOTP válido ahora mismo, con el mismo algoritmo que valida el servidor.</summary>
    private static string CodigoTotp(string secretoBase32) =>
        new OtpNet.Totp(OtpNet.Base32Encoding.ToBytes(secretoBase32)).ComputeTotp();

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient http, string url, object cuerpo, string? bearer = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = System.Net.Http.Json.JsonContent.Create(cuerpo),
        };
        if (bearer is not null) req.Headers.Authorization = new("Bearer", bearer);

        var resp = await http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"POST {url} respondió {(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
        }
        return resp;
    }

    private static async Task<System.Text.Json.JsonElement> LeerAsync(HttpResponseMessage resp) =>
        System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
            await resp.Content.ReadAsStringAsync(),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

    private static string WithDatabaseName(string connectionString, string database)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var key = builder.ContainsKey("Database") ? "Database"
                : builder.ContainsKey("Initial Catalog") ? "Initial Catalog" : "Database";
        builder[key] = database;
        return builder.ConnectionString;
    }

    private async Task SeedMasterAdminAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<CentralUserIdentity>>();

        if (await userManager.FindByEmailAsync(MasterEmail) is not null) return;

        var master = new CentralUserIdentity
        {
            Id = Guid.NewGuid(),
            UserName = MasterEmail,
            Email = MasterEmail,
            EmailConfirmed = true,
            IsGlobalMasterAdmin = true,
        };
        var created = await userManager.CreateAsync(master, MasterPassword);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                "No se pudo sembrar el master admin: " +
                string.Join("; ", created.Errors.Select(e => $"{e.Code}: {e.Description}")));
        }
    }

    private string? _carpetaDeLlaves;

    /// <summary>Un par RS256 nuevo para esta corrida; se borra al cerrar la fixture.</summary>
    private (string Privada, string Publica) CrearLlavesJwt()
    {
        _carpetaDeLlaves = Path.Combine(Path.GetTempPath(), "ingenia-jwt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_carpetaDeLlaves);
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var privada = Path.Combine(_carpetaDeLlaves, "privada.pem");
        var publica = Path.Combine(_carpetaDeLlaves, "publica.pem");
        File.WriteAllText(privada, rsa.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(publica, rsa.ExportSubjectPublicKeyInfoPem());
        return (privada, publica);
    }

    public async Task DisposeAsync()
    {
        Factory?.Dispose();
        try { if (_carpetaDeLlaves is not null && Directory.Exists(_carpetaDeLlaves)) Directory.Delete(_carpetaDeLlaves, recursive: true); }
        catch (IOException) { /* el SO puede tener el archivo abierto un instante más: queda en la carpeta temporal */ }
        try { if (Directory.Exists(DirectorioDeCredenciales)) Directory.Delete(DirectorioDeCredenciales, recursive: true); }
        catch (IOException) { /* queda en la carpeta temporal */ }
        try { if (Directory.Exists(DirectorioDeCredencialesDeCanales)) Directory.Delete(DirectorioDeCredencialesDeCanales, recursive: true); }
        catch (IOException) { /* queda en la carpeta temporal */ }
        await Task.WhenAll(
            ((DotNet.Testcontainers.Containers.IContainer)_db).DisposeAsync().AsTask(),
            _mongo.DisposeAsync().AsTask(),
            _redis.DisposeAsync().AsTask(),
            DespuesDeCerrarAsync());
    }
}

/// <summary>
/// <see cref="IEmailSender"/> de prueba: captura los mensajes en memoria para
/// que los tests extraigan tokens de invitación / reset sin servidor SMTP.
/// </summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get { lock (_sent) return _sent.ToList(); }
    }

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        lock (_sent) _sent.Add(message);
        return Task.CompletedTask;
    }
}
