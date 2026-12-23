using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Persistence.DbContext;
using IngenIA365ERP.Persistence.Interceptors;
using IngenIA365ERP.Persistence.MultiTenancy;
using IngenIA365ERP.Persistence.Providers;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IngenIA365ERP.Persistence;

public static class DependencyInjection
{
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        // ---- Feature 004: seccion "Database" con fail-fast (FR-003) ----
        var section = configuration.GetSection(DatabaseOptions.SectionName);

        services.AddOptions<DatabaseOptions>()
            .Bind(section)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();

        if (!section.Exists())
        {
            // Compatibilidad con hosts previos al feature 004 (fixtures/tools
            // que solo definen ConnectionStrings clasicas): se asume SqlServer.
            services.PostConfigure<DatabaseOptions>(o =>
            {
                o.Provider = "SqlServer";
                o.ConnectionStrings["SqlServer"] =
                    configuration.GetConnectionString("DefaultConnection")
                    ?? configuration.GetConnectionString("SqlServer") ?? string.Empty;
                o.AdminConnectionStrings["SqlServer"] =
                    configuration.GetConnectionString("TenantConnection")
                    ?? configuration.GetConnectionString("SqlServerAdmin") ?? string.Empty;
            });
        }

        // Resolucion en tiempo de registro (las AddDbContext necesitan decidir
        // proveedor ya). La validacion formal ocurre igual via ValidateOnStart.
        var dbOptions = section.Exists()
            ? section.Get<DatabaseOptions>() ?? new DatabaseOptions()
            : new DatabaseOptions
            {
                Provider = "SqlServer",
                ConnectionStrings = new(StringComparer.OrdinalIgnoreCase)
                {
                    ["SqlServer"] = configuration.GetConnectionString("DefaultConnection")
                        ?? configuration.GetConnectionString("SqlServer") ?? string.Empty
                },
                AdminConnectionStrings = new(StringComparer.OrdinalIgnoreCase)
                {
                    ["SqlServer"] = configuration.GetConnectionString("TenantConnection")
                        ?? configuration.GetConnectionString("SqlServerAdmin") ?? string.Empty
                }
            };

        IDbProviderConfigurator providerConfigurator =
            DatabaseProviderParser.TryParse(dbOptions.Provider, out var provider) && provider == DatabaseProvider.PostgreSql
                ? new PostgreSqlProviderConfigurator()
                : new SqlServerProviderConfigurator();
        services.AddSingleton(providerConfigurator);

        var operationalConnectionString = dbOptions.ConnectionStrings.GetValueOrDefault(
            providerConfigurator.Provider == DatabaseProvider.PostgreSql ? "PostgreSQL" : "SqlServer") ?? string.Empty;
        string adminConnectionString;
        try
        {
            adminConnectionString = dbOptions.GetActiveAdminConnectionString();
        }
        catch (InvalidOperationException)
        {
            // La validacion ValidateOnStart reportara el problema real con el
            // codigo Database.* correspondiente; aqui evitamos enmascararla.
            adminConnectionString = string.Empty;
        }

        services.AddScoped<ISaveChangesInterceptor, AuditableEntityInterceptor>();
        services.AddScoped<ISaveChangesInterceptor, SoftDeleteInterceptor>();
        services.AddScoped<ISaveChangesInterceptor, RowVersionInterceptor>();

        // Admin/Tenant management DbContext (BD IngenIA365ERP_Admin). Comparte
        // base con AdminDbContext; su esquema lo gobiernan las migraciones Admin,
        // por eso NUNCA migra (MigrationsTarget.None).
        services.AddDbContext<TenantDbContext>(options =>
            providerConfigurator.Configure(options, adminConnectionString, MigrationsTarget.None));

        // AdminDbContext — expuesto a Application como IAdminDbContext.
        services.AddDbContext<AdminDbContext>(options =>
            providerConfigurator.Configure(options, adminConnectionString, MigrationsTarget.Admin));
        services.AddScoped<IAdminDbContext>(sp => sp.GetRequiredService<AdminDbContext>());

        // Directorio de credenciales de segundo factor. Es el unico sitio que
        // escribe ADM_MfaCredentials y, con el, TwoFactorEnabled.
        services.AddScoped<
            Application.Common.Interfaces.Identity.IMfaDirectory,
            Identity.MfaDirectory>();
        services.AddScoped<Application.Common.Interfaces.Identity.IFusionDeIdentidades, Identity.FusionDeIdentidades>();

        // Main application DbContext (tenant-scoped)
        // La cadena sale de la cooperativa del ambito, no de la configuracion.
        //
        // Esta lambda se evalua UNA VEZ POR AMBITO —medido, no supuesto— asi que
        // cada peticion construye sus opciones con la conexion de SU cooperativa.
        // Si se evaluara una sola vez por proceso, la cadena quedaria congelada en
        // la primera cooperativa que entrase y todas las demas leerian sus datos.
        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.AddInterceptors(sp.GetServices<ISaveChangesInterceptor>());
            var cooperativa = sp.GetRequiredService<ErpTenantInfo>();
            providerConfigurator.Configure(
                options, cooperativa.ConnectionString!, MigrationsTarget.Application);
        });

        // ---- El cable del aislamiento entre cooperativas ----
        //
        // ApplicationDbContext ya sabia elegir esquema: OnModelCreating hace
        // `_tenantInfo?.Schema ?? "dbo"`. Lo que faltaba es que alguien pusiera ese
        // ErpTenantInfo en el contenedor. Nadie lo hacia, en todo el repositorio, asi
        // que el operador `??` degradaba a dbo en cada peticion, en silencio: todas
        // las cooperativas compartiendo un unico esquema, sin excepcion ni log.
        //
        // No hace falta tocar la firma del constructor: ApplicationDbContext ya
        // declara (DbContextOptions, ErpTenantInfo? = null, ICurrentUserService? = null)
        // y el contenedor elige el constructor de mas parametros que pueda satisfacer.
        // Se registra el TIPO CONCRETO porque la anotacion de nulabilidad no la honra.
        services.AddScoped<TenantConnectionResolver>();

        // La fabrica decide contra que base habla la operativa: la de la peticion, la del
        // trabajo de fondo (ContextoAmbiental, feature 012) o, sin ninguna de las dos, la
        // plantilla. Vive en MultiTenancy/CooperativaDelAmbito para poder probarla.
        services.AddScoped(CooperativaDelAmbito.Crear);

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        // Feature 012 (T15, T138): el cerrojo pesimista de la confirmacion, con el SQL de cada motor sobre el propio contexto.
        services.AddScoped<Application.Inventory.Common.ICerrojoDeInventario, Inventory.CerrojoDeInventario>();
        // Feature 013 (T0206, T34): el cerrojo de Cartera (LND_Setup → deudores → créditos → numeración).
        services.AddScoped<Application.Lending.Common.ICerrojoDeCartera, Lending.CerrojoDeCartera>();
        // Feature 015 (T0038, T0048): los cerrojos de Recaudo y Tesorería, que comparten el OrdenDeCerrojos del ámbito.
        services.AddScoped<Application.Receipts.Common.ICerrojoDeRecaudo, Receipts.CerrojoDeRecaudo>();
        services.AddScoped<Application.Treasury.Common.ICerrojoDeTesoreria, Treasury.CerrojoDeTesoreria>();
        // Feature 012 (I3, T597): el candado por clave (ambito de una lista de precios, rol de un tope) dentro de la transaccion.
        services.AddScoped<Application.Inventory.Common.ICerrojoPorClave, Inventory.CerrojoPorClave>();
        // Feature 012 (I3, T606): el toque de la sesion de caja antes del cerrojo del cobro (UPDATE ... WHERE Status = Open).
        services.AddScoped<Application.Inventory.Common.IToqueDeSesionDeCaja, Inventory.ToqueDeSesionDeCaja>();
        // Feature 012 (I4, T712): el arrendamiento por fila de COR_ElectronicDocuments (UPDATE ... WHERE LeaseUntil < ahora AND NextAttemptAt <= ahora).
        services.AddScoped<Application.ElectronicInvoicing.Documents.IArrendamientoDeDocumentoElectronico, ElectronicInvoicing.ArrendamientoDeDocumentosElectronicos>();
        // Feature 033 (I2): el arrendamiento por fila de COR_InboundTransactions.
        services.AddScoped<Application.Integration.Inbound.IArrendamientoDeEntrada, Integration.ArrendamientoDeEntradas>();
        services.AddScoped<Application.Integration.Inbound.IArrendamientoDeWebhook, Integration.ArrendamientoDeWebhooks>();
        // Feature 009 (FR-011): donde esta parametrizada una cuenta, recorriendo las tablas de siete modulos.
        services.AddScoped<Application.Accounting.Accounts.IAccountReferenceFinder, Services.AccountReferenceFinder>();
        services.AddScoped<TenantSchemaService>();

        // Aprovisionador por BASE. Convive con el de esquema y todavia no lo llama
        // nadie: se registra para poder probarlo contra PostgreSQL real antes de que
        // nada dependa de el.
        services.AddScoped<ITenantDatabaseProvisioner, TenantDatabaseProvisioner>();

        // Para los handlers que escriben en una cooperativa que no es la de la
        // peticion: aceptar una invitacion, aprovisionar un esquema.
        services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();

        // Ranura de Redis por cooperativa: se lee de ADM_Tenants, no se deriva.
        services.AddScoped<ITenantCacheSlots, TenantCacheSlots>();
        services.AddScoped<ITenantCacheSlotAllocator, TenantCacheSlotAllocator>();

        // Directorio de tenants (BD IngenIA365ERP_Admin) accesible desde Application
        // sin acoplar a EF/Persistence.
        services.AddScoped<ITenantDirectory, TenantDirectory>();

        // Feature 020 (R1): qué módulos habilitables tiene encendidos cada cooperativa (ADM_TenantModules, caché de 60 s).
        services.AddMemoryCache();
        services.AddScoped<Application.Platform.Modules.IModulosHabilitados, Platform.ModulosHabilitadosDesdeAdmin>();

        // ---- Feature 004: inicializador de BD + seeding (US2/US3) ----
        services.AddSingleton<Initialization.DatabaseReadiness>();
        services.AddScoped<Initialization.PendingMigrationsGuard>();
        services.AddSingleton<Seeding.SeedOrchestrator>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.SystemParametersSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.CurrenciesSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.DocumentTypesSeeder>();
        // Nomina (feature 005): plan por defecto, conceptos estandar, parametros legales
        // del ano, las cinco clases de riesgo ARL y tipo de comprobante NM. Idempotentes
        // por clave natural.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.PayrollPlansSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.PayrollConceptDefinitionsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.PayrollLegalParametersSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.WorkRiskClassesSeeder>();
        // Feature 010: motivos de retiro y políticas por empresa (T017). Los festivos de la Ley 51 los siembra desde la
        // feature 013 la central (PlatformNationalValuesSeeder, Order 6) y los proyecta la réplica (Order 88): HolidaysSeeder se retiró (T93).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.TerminationReasonsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.CompanyPoliciesSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.BankFileFormatsSeeder>();
        // Contabilidad (feature 009): tipos de comprobante (reemplaza al NM de nomina) y tipos de documento cruce, desde JSON incrustado.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.AccountCatalogsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.FinancialStatementItemsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.VoucherTypesSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.CrossDocumentTypesSeeder>();
        // Feature 012 (T39, T094): los tipos de alerta del catalogo cerrado con sus destinatarios por defecto (Order 83).
        // La tabla COR_AlertTypes llega con PlataformaParaInventario (T186).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.AlertTypesSeeder>();
        // Feature 012 (T152): un tipo de documento por clase operable con su consecutivo, y la política del saldo inicial
        // (Order 80). No hace nada hasta que la base tenga InventarioComercialNucleo (T440), que crea sus tablas.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.InventoryDocumentTypesSeeder>();
        // Feature 012 (T210, T211): unidades de medida (Order 77, JSON con version), tipos de bodega (78) y causas de ajuste
        // (79). Esperan, como la de arriba, a que la base tenga InventarioComercialNucleo (T440).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.InventoryUnitsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.WarehouseTypesSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.AdjustmentCausesSeeder>();
        // Feature 012 (T177): codigos DIVIPOLA en COR_Cities.DaneCode (Order 82); la columna llega con PlataformaParaInventario (T186).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.DivipolaSeeder>();
        // Feature 012 (T168): catalogo tributario inicial, pendiente de validar por la contadora (Order 81).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.TaxCatalogSeeder>();
        // Feature 012, entrega I2 (T485): el tipo de comprobante y el cruce por defecto de cada operación de Inventario (Order 84).
        // No hace nada hasta que la base tenga IntegracionContableDeInventario (T486), que crea su tabla.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.InventoryVoucherMappingsSeeder>();
        // Feature 012, entrega I3 (T587): billetes y monedas (Order 85), el medio EFECTIVO (86) y la persona «Consumidor final» (87).
        // No hacen nada hasta que la base tenga VentasYPuntoDeVenta (T586).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.CashDenominationsSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.DefaultPaymentMeansSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.ConsumidorFinalSeeder>();
        // Feature 013 (T0055, T0059; DT §2.21): el registro central de valores nacionales (Admin, Order 6) y su copia en cada
        // cooperativa (Tenant, Order 88). No hacen nada hasta que las bases tengan ValoresNacionales y PlataformaParaCartera.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.PlatformNationalValuesSeeder>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.NationalValuesReplicaSeeder>();
        // Feature 041: la tarifa inicial del modelo del asistente (Admin, Order 7).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.AssistantModelRatesSeeder>();
        // Feature 013 (T0085; T76): las nueve plantillas de mensaje de Cartera «pendiente de validar» (Tenant, Order 91). No hace nada
        // hasta que la base tenga PlataformaParaCartera, que agrega las columnas de versión a COR_NotificationTemplates.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.LendingMessageTemplatesSeeder>();
        // Feature 013, K4 (T0941): las cuatro etapas de cobranza por defecto «pendiente de validar» (Tenant, Order 92). No hace nada hasta que la
        // base tenga CarteraCobranza ni si la cooperativa ya tiene etapas.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.CollectionStagesSeeder>();
        // Feature 013 (T0223; C110, C117): los 35 tipos de hecho de Cartera con su código corto (Tenant, Order 90). No hace nada hasta
        // que la base tenga CarteraNucleo, que crea LND_FactTypes.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.LendingFactTypesSeeder>();
        // Feature 013, US7 (T0637; T54, C79): el tipo de comprobante y el cruce por defecto de cada hecho de Cartera (Tenant, Order 89),
        // «pendiente de validar». No hace nada hasta que la base tenga IntegracionContableDeCartera, que crea su tabla.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.LendingVoucherMappingsSeeder>();
        // Feature 015, US8 (T0264): el tipo de comprobante por defecto de los hechos de Recaudo y Tesorería, sin cuentas.
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.ReceiptsTreasuryVoucherMappingsSeeder>();
        // Feature 022 (T013): llena el texto de búsqueda de las personas anteriores a la feature (idempotente, por lotes).
        services.AddScoped<Seeding.IDataSeeder, Seeding.Parametric.PeopleSearchTextSeeder>();
        // La lectura de la central que sólo usa el replicador (T0057).
        services.AddScoped<Application.Common.NationalValues.IRegistroCentralDeValoresNacionales, Services.RegistroCentralDeValoresNacionales>();
        services.AddScoped<Seeding.IDataSeeder, Seeding.Demo.DemoDataSeeder>();
        services.AddScoped<Application.Common.Interfaces.Database.IDataSeedRunner, Seeding.DataSeedRunner>();
        // Feature 005: reaplicar la semilla de nomina sobre la cooperativa activa desde la pantalla de conceptos.
        services.AddScoped<Application.Payroll.Concepts.IPayrollSeedApplier, Seeding.PayrollSeedApplier>();
        services.AddScoped<Application.Common.Interfaces.Database.IDatabaseStatusReader, Initialization.DatabaseStatusReader>();
        services.AddHostedService<Initialization.DatabaseInitializerHostedService>();

        return services;
    }
}
