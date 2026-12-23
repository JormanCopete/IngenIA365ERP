using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Mock;
using IngenIA365ERP.Shared.Configuration;
using IngenIA365ERP.Web.Client.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Syncfusion.Blazor;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// Register SyncFusion license
Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("Ngo9BigBOggjHTQxAR8/V1JHaF5cWWdCf1FpRmJGdld5fUVHYVZUTXxaS00DNHVRdkdlWXted3VSRGhZWENzWEZWYEo=");

// Add SyncFusion Blazor services
builder.Services.AddSyncfusionBlazor();

// Feature 036 (T300): formato colombiano y textos de Syncfusion en español para todos, sin importar el idioma del navegador.
builder.Services.AddCulturaDelProducto();
// Feature 036 (T323): el ambiente que el servidor le pasa al cliente al arrancar (el mismo del servidor).
builder.Services.AddAmbienteDelProducto(builder.HostEnvironment.Environment);

// Read AppMode from wwwroot/appsettings(.{Environment}).json
//
// El origen va como segundo argumento porque la base puede venir RELATIVA ("/"),
// y resolverla es responsabilidad de AppMode: asi lo que circula por la
// aplicacion —incluido AppSettings.GetApiBaseUrl(), que concatenan 19
// pantallas— ya es absoluto. Ver AppMode.ResolverBase.
AppMode.Configure(builder.Configuration, builder.HostEnvironment.BaseAddress);

// Add device-specific services used by the IngenIA365ERP.Shared project.
// SecureStorage + TenantService are Singletons because IHttpClientFactory creates
// its own DI scope when resolving DelegatingHandlers; if these were Scoped the
// handlers would see a different in-memory Dictionary than the page does.
// In WASM there is one user per app, so Singleton is safe.
builder.Services.AddSingleton<IFormFactor, FormFactor>();
// Feature 003 (US4, FR-113): sessionStorage-backed — la sesión sobrevive a F5
// con alcance solo-pestaña. Reemplaza el diccionario en memoria (WebAssemblySecureStorage).
builder.Services.AddSingleton<ISecureStorage, BrowserSessionSecureStorage>();
builder.Services.AddSingleton<ITenantService, TenantService>();

// HTTP message handlers — every request gets X-Tenant-Id and Authorization Bearer.
// Renovación silenciosa (RenovadorDeSesion): singleton por la misma razón que
// ISecureStorage —el handler y las pantallas tienen que ver la misma sesión— y
// su handler va PRIMERO en la cadena, para que AuthBearerHandler encuentre la
// cabecera ya puesta con un token que no está por vencer.
// Una pestaña duplicada comparte la sesión con su gemela: turno de canje y buzón de sucesores (pestanas.js, 2026-11-14).
builder.Services.AddSingleton<IngenIA365ERP.Shared.Services.Security.ICoordinacionEntrePestanas, IngenIA365ERP.Web.Client.Services.CoordinacionEntrePestanasDelNavegador>();
builder.Services.AddSingleton<IngenIA365ERP.Shared.Services.Security.RenovadorDeSesion>();
builder.Services.AddTransient<RenovacionDeSesionHandler>();
// Feature 012 (T36): X-Canal para la auditoria; va despues de la renovacion y no toca Authorization.
builder.Services.AddTransient(_ => new IngenIA365ERP.Shared.Services.Http.CanalDeOrigenHandler(IngenIA365ERP.Shared.Services.Http.CanalDeOrigenHandler.Web));
builder.Services.AddTransient<AuthBearerHandler>();
builder.Services.AddTransient<TenantDelegatingHandler>();
// Catálogos en memoria unos minutos (2026-11-24): va último, con el token ya puesto. Sólo aquí y en MAUI,
// nunca en el servidor Web (ver CatalogosEnCacheHandler).
// Feature 041: que informe tiene la pantalla, para poder explicarlo.
IngenIA365ERP.Shared.Services.Asistente.RegistroDelAsistente.AddContextoDePantallaUnico(builder.Services);
builder.Services.AddSingleton<IngenIA365ERP.Shared.Services.Http.CacheDeCatalogos>();
builder.Services.AddTransient<IngenIA365ERP.Shared.Services.Http.CatalogosEnCacheHandler>();

// Named HttpClient used by all pages/services. Pages get this via the default
// HttpClient injection below.
//
// AppMode.ApiBaseUrl YA viene resuelto y absoluto: la resolución vive allí y no
// aquí, porque no es sólo este HttpClient quien la necesita —19 pantallas
// concatenan AppSettings.GetApiBaseUrl()— y tener dos copias de esa lógica fue
// justamente el defecto: una se arregló y la otra siguió rota.
var apiBaseUrl = AppMode.UseMock ? builder.HostEnvironment.BaseAddress : AppMode.ApiBaseUrl;
builder.Services.AddHttpClient("api", c => c.BaseAddress = new Uri(apiBaseUrl))
    .AddHttpMessageHandler<RenovacionDeSesionHandler>()
    .AddHttpMessageHandler<IngenIA365ERP.Shared.Services.Http.CanalDeOrigenHandler>()
    .AddHttpMessageHandler<AuthBearerHandler>()
    .AddHttpMessageHandler<TenantDelegatingHandler>()
    .AddHttpMessageHandler<IngenIA365ERP.Shared.Services.Http.CatalogosEnCacheHandler>()
    .AddHttpMessageHandler<IngenIA365ERP.Shared.Services.Asistente.ConsultasDeInformeHandler>();
builder.Services.AddScoped(sp =>
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("api"));

// Add authentication services
if (AppMode.UseMock)
    builder.Services.AddScoped<IAuthService, MockAuthService>();
else
    builder.Services.AddScoped<IAuthService, AuthService>();
Console.WriteLine($"{AppMode.Tag} AuthService listo · ApiBaseUrl={apiBaseUrl}");

builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<ILoadingService, LoadingService>();

// Feature 003 (US1) — estado de formularios sucios para la guardia del
// TenantSwitcher (FR-103).
builder.Services.AddScoped<IFormDirtyStateService, InMemoryFormDirtyStateService>();

// Feature 002 (US1) — cliente del módulo de invitaciones consumido por
// AcceptInvitation.razor. Usa el HttpClient 'api' configurado arriba.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.InvitationClient>();
// Feature 002 (US2) — cliente del flujo de autenticación central
// consumido por Login.razor + MfaChallenge.razor + SelectTenant.razor.
// Scoped para mantener tokens en memoria por sesión WASM.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.CentralAuthClient>();
// Phase 4b — cliente del módulo de perfil y recuperación (MFA enrollment,
// change password, forgot/reset). Reusa CentralAuthClient para resolver
// qué token enviar (access full o challenge mfa-enroll).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.ProfileClient>();
// Puente con navigator.credentials (passkeys). Va en los dos hosts porque el
// prerender del servidor instancia las mismas pantallas; ahí devuelve
// «no disponible» y el botón aparece recién en el primer render interactivo.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.WebAuthnInterop>();
// Feature 003 (US6) — cliente Fase 0 per-tenant que usa la consola de
// aprobaciones de MFA reset (request/approve/list). Nunca estuvo registrado
// y la página crasheaba el runtime WASM al inyectarlo.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.MfaResetClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.PreferenciasClient>();
// Feature 036 (T400): si una ventana del piloto abre con la versión nueva (cooperativa o usuario); apagado no cambia nada.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Interfaz.InterruptorDeVentanas>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.PromocionesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.ParametrosClient>();
// Feature 005 — cliente tipado del módulo de nómina (planes, períodos, novedades, liquidación).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Nomina.NominaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Nomina.DescargaDeArchivos>();
// Feature 008 — cliente tipado del maestro de personas (Personas, Empleados y Asociados).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.PersonasClient>();
// Feature 012 (T170): catalogo tributario de Core (impuestos, tarifas, conceptos de retencion).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.ImpuestosClient>();
// Feature 012 (T183): cliente tipado de Inventario (documentos, tipos, plantillas, informes; cada historia suma su parcial).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Inventario.InventarioClient>();
// 2026-11-12: el modo de búsqueda de productos de la cooperativa (Comercial.BusquedaDeProductos), pedido una vez y recordado.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Inventario.BusquedaDeProductosDeLaCooperativa>();
// Feature 012, T429: la verificación de integridad de la auditoría (pestaña «Integridad» de la consola).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Auditoria.IntegridadDeAuditoriaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Compras.ComprasClient>();
// Feature 012, I3 (T633, T634): Ventas (POS, caja, precios, documentos), medios de pago de Core e impresión de la tirilla con pos.js.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Ventas.VentasClient>();
// Feature 012, I4 (T752): facturación electrónica (configuración, resoluciones, documentos, contingencias).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.FacturacionElectronica.FacturacionElectronicaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.MediosDePagoClient>();
// Feature 013, fase 2 (T0094): plataforma de Cartera (valores nacionales, perfil regulatorio, canales, participantes, cumplimiento).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.ValoresNacionalesClient>();
// Feature 020: los clientes de Transporte, módulos por cooperativa y conectores.
IngenIA365ERP.Shared.Services.Transporte.RegistroDeClientesDeTransporte.AddClientesDeTransporte(builder.Services);
IngenIA365ERP.Shared.Services.Asistente.RegistroDelAsistente.AddClientesDelAsistente(builder.Services);
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.PerfilRegulatorioClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.CanalesExternosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.ParticipantesDeIntegracionClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.MensajesMuertosClient>(); // feature 023
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.CorreosRetenidosClient>(); // modo de prueba del correo (2026-11-17)
// Feature 015 (T0032): las cuentas bancarias de la persona.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.CuentasBancariasDePersonaClient>();
// Feature 015 (T0063, T0077): el alcance y la configuración de Recaudo.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.AlcanceDeRecaudoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.ConfiguracionDeRecaudoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Contabilidad.FacturasDeServiciosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.SesionesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.CuentasBancariasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.OrdenesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.LotesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ResultadosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.AnulacionesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.BancosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.ConveniosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ConciliacionCompletaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.CuentasPorPagarClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.EgresoDirectoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.PagoDeLoCausadoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.LiquidezClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.AdquirentesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.PagaduriasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.ChequesRecibidosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ChequesYRemesasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ComprobantesDePagoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.OrdenesManualesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.TrasladosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ConciliacionClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.PuestaEnMarchaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.ActivacionDeModuloClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Core.GoNoGoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.CumplimientoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.InformesDeRecaudoYTesoreriaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Contabilidad.MatricesDeRecaudoYTesoreriaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tesoreria.ExtractosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Recaudo.CajaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Compliance.ListasRestrictivasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Compliance.SolicitudesDelTitularClient>();
// Feature 013, fase 4 (T0315, T0310): gobierno, configuración y mensajes al deudor de Cartera.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.GobiernoDeCarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.ConfiguracionDeCarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.LineasDeCreditoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.MensajesAlDeudorClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.OriginacionClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CuposClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.DesembolsosClient>();
// 2026-11-27 (feature 028, T018): los productos para recoger con el desembolso de un crédito nuevo.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.RecogidasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.GarantiasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.DocumentosParaFirmaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.ArchivosDeDesembolsoClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Tablero.TableroClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.LibranzaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CreditosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.EstadoDeCuentaDeLaPersonaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CorridasDeCarteraClient>();
// Feature 013, US6 (T0601): los recibos de lo que llega a Cartera (bandeja de mensajes).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.MensajesRecibidosClient>();
// Feature 013, US5 (T0561): pagos por pantalla (simular, reversar, preferencia del deudor).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.PagosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.NovedadesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CobranzaClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CastigosClient>();
// Feature 024, fase 3 (2026-11-16): el proceso de causación.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.ProcesosDeCausacionClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CargosMasivosClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CorridasDeAportesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.NotasDeAjusteClient>();
// Feature 014 (T057): captaciones y aportes.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CaptacionesClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.IImpresionDeDocumentos, IngenIA365ERP.Shared.Services.ImpresionEnElNavegador>();
// Feature 009: cliente tipado de contabilidad (mismo molde que NominaClient).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Contabilidad.ContabilidadClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Implantacion.CotejoClient>();
// Feature 012, US7 (T532): el lado contable de la integración con Inventario (matriz, tipos de comprobante, completitud, lotes).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Contabilidad.IntegracionContableClient>();
// Feature 013, US7 (T0663): el lado contable de la integración con Cartera (matriz, tipos de comprobante, completitud, lotes, indicadores)
// y, desde Cartera, los hechos contables, la conciliación y la bandeja de mensajes emitidos.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Contabilidad.IntegracionContableDeCarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.ConciliacionContableClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.CarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.RiesgoClient>();
// Feature 013, US15 (T0799): el centro de informes de Cartera.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.InformesDeCarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.TableroDeCarteraClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Cartera.RegulatorioDeCarteraClient>();
// Feature 011: adjuntos (subida y descarga directas al almacén; el archivo no pasa por .NET).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Adjuntos.AdjuntosClient>();
// Feature 008 — permisos efectivos del usuario en la cooperativa activa (PermissionGate).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.PermisosDelUsuario>();
// Feature 009 (FR-051): el ingreso a cada opción queda en la auditoría (cola con reintentos; nunca frena la pantalla).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Auditoria.RegistroDeAccesos>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.CooperativasClient>();
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.IdentidadesClient>();
// US3 — cliente del módulo de sesiones (active-tenants, switch, default).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.TenantSessionClient>();
// US4 — cliente de gestión de membresías y política MFA.
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.MembershipsClient>();
// US5 — cliente master admin (register tenant + admin, force MFA reset).
builder.Services.AddScoped<IngenIA365ERP.Shared.Services.Security.SaasAdminClient>();

builder.Services.AddScoped<AuthenticationStateProvider, CustomAuthStateProvider>();
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();

await builder.Build().RunAsync();
