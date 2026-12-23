using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Escenarios;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Informes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;
using O = IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Informes.OpcionesDeInforme;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>Feature 042, P3 y P4 en pantalla: qué se pide, a dónde lleva una fila, las vistas guardadas y el envío para aprobar.</summary>
public class InformesDelPresupuestoTests : PruebaDelKit
{
    private readonly List<(string Peticion, JsonElement Cuerpo)> _pedido = [];
    private string[] _permisos = ["Accounting.Budget.View"];
    private object _presupuesto = Presupuesto();
    private object _reglas = new { usesOwners = false, requiresOtherApprover = false, myAccounts = Array.Empty<string>() };

    public InformesDelPresupuestoTests() : base(Registrar) => Services.GetRequiredService<ServidorDeCartera>().Responder = Responder;

    private ContabilidadClient Cliente => Services.GetRequiredService<ContabilidadClient>();
    private INotificationService Avisos => Services.GetRequiredService<INotificationService>();
    private EstadoDeLosInformes Estado() => new(Cliente, Avisos) { Anio = 2026, HastaMes = 3 };

    private async Task<EstadoDelPresupuesto> ArmarAsync()
    {
        var e = new EstadoDelPresupuesto(Cliente, Avisos, Services.GetRequiredService<HttpClient>()) { Anio = 2026 };
        await e.IniciarAsync();
        return e;
    }

    private string Ultima(string vista) => _pedido.Last(p => p.Peticion.Contains($"/reports/{vista}?")).Peticion;

    [Fact]
    public async Task La_consulta_va_por_meses_completos_y_cada_informe_manda_solo_lo_suyo()
    {
        var e = Estado();
        e.DesdeMes = 2;
        e.Opciones.Cifra = "variance";
        await e.ConsultarAsync();
        Ultima("execution").Should().Contain("from=2026-02-01").And.Contain("to=2026-03-31").And.NotContain("measure");

        await e.CambiarVistaAsync(O.Cierre);
        Ultima("forecast").Should().Contain("from=2026-01-01").And.Contain("to=2026-03-31").And.Contain("closingMethod=remaining").And.NotContain("compare=");

        await e.CambiarVistaAsync(O.Aprobado);
        Ultima("approved").Should().Contain("to=2026-12-31");
    }

    [Fact]
    public async Task La_cuenta_abre_el_libro_con_el_periodo_que_se_consulto_aunque_se_muevan_los_meses()
    {
        var e = Estado();
        await e.ConsultarAsync();
        e.HastaMes = 11;

        e.RutaDelLibro(e.Tabla!.Filas[0]).Should().Contain("/contabilidad/libro-auxiliar?").And.Contain("from=2026-01-01").And.Contain("to=2026-03-31").And.Contain("node=account%3A5105");
        e.RutaDelLibro(e.Tabla.Filas[1]).Should().BeNull("el resultado no es una cuenta");
    }

    [Fact]
    public async Task Una_vista_guardada_recuerda_filtros_opciones_y_columnas_pero_no_los_meses()
    {
        var e = Estado();
        await e.CambiarVistaAsync(O.Desviaciones);
        e.Filtros.Level = 4;
        (e.Opciones.MinimoPorcentaje, e.Opciones.Columnas) = (7.5m, ["diferencia", "estado"]);
        (await e.GuardarVistaAsync("Comité", false)).Should().BeTrue();
        var ajustes = _pedido.Single(p => p.Peticion.StartsWith("POST", StringComparison.Ordinal)).Cuerpo.GetProperty("settings").GetString()!;
        ajustes.Should().NotContain("from=").And.NotContain("to=");

        var otro = Estado();
        await otro.CambiarVistaAsync(O.Desviaciones);
        await otro.AplicarVistaAsync(new VistaDelPresupuestoDto(Guid.NewGuid(), "Comité", ajustes, false, "yo", true));

        (otro.Filtros.Level, otro.Opciones.MinimoPorcentaje).Should().Be((4, 7.5m));
        otro.Opciones.Columnas.Should().Equal("diferencia", "estado");
    }

    [Fact]
    public async Task La_pantalla_ofrece_los_informes_del_servidor_y_pinta_el_estado()
    {
        var presupuesto = await ArmarAsync();
        var c = Render<InformesDelPresupuesto>(p => p.Add(x => x.Estado, Estado()).Add(x => x.Presupuesto, presupuesto).Add(x => x.Escenarios, new EstadoDeLosEscenarios(Cliente, Avisos, presupuesto)));

        c.WaitForAssertion(() => c.Find("td.tono-alerta").TextContent.Should().Be("Desviada"));
        c.Markup.Should().Contain("¿Cómo vamos?");
        c.FindAll("button").Select(b => b.TextContent.Trim()).Should().NotContain("Excel", "exportar es otro permiso");
    }

    [Fact]
    public async Task Con_responsables_se_envia_y_enviado_solo_se_aprueba_o_se_devuelve()
    {
        _reglas = new { usesOwners = true, requiresOtherApprover = false, myAccounts = new[] { "52" } };
        _permisos = ["Accounting.Budget.View", "Accounting.Budget.Manage", "Accounting.Budget.Approve"];
        var estado = await ArmarAsync();
        estado.Filtradas.Should().BeEmpty("de entrada un responsable ve sólo lo suyo");
        string[] Botones(IRenderedComponent<ElaborarPresupuesto> x) => [.. x.FindAll("button").Select(b => b.TextContent.Trim())];

        var c = Render<ElaborarPresupuesto>(p => p.Add(x => x.Estado, estado));
        c.WaitForAssertion(() => Botones(c).Should().Contain("Enviar para aprobación").And.NotContain("Aprobar"));

        _presupuesto = Presupuesto(enviado: true);
        await c.InvokeAsync(() => estado.EnviarAsync());
        c.Render();
        estado.Editable.Should().BeFalse();
        c.WaitForAssertion(() => Botones(c).Should().Contain(["Devolver", "Aprobar"]).And.NotContain("Enviar para aprobación"));
        c.Markup.Should().Contain("Enviado para aprobación por ana@demo");
    }

    [Fact]
    public async Task El_resumen_pide_los_tres_informes_del_anio()
    {
        var presupuesto = await ArmarAsync();
        var c = Render<ResumenDelPresupuesto>(p => p.Add(x => x.Presupuesto, presupuesto));
        c.WaitForAssertion(() => c.Markup.Should().Contain("Lo que pide atención").And.Contain("Desviada"));
        _pedido.Count(p => p.Peticion.Contains("/reports/")).Should().Be(3);
    }

    private static object Presupuesto(bool enviado = false) => new
    {
        year = 2026, version = 1, status = "Draft", versions = Array.Empty<object>(), revision = "1.0", submittedAt = enviado ? "2026-03-01T10:00:00Z" : null, submittedBy = enviado ? "ana@demo" : null,
        lines = new[] { new { accountPublicId = Guid.NewGuid(), accountCode = "5105", accountName = "Personal", amounts = Enumerable.Repeat(100m, 12), total = 1200m } },
    };

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        const string raiz = "/api/accounting/budgets";
        var ruta = p.RequestUri!.AbsolutePath;
        _pedido.Add(($"{p.Method} {p.RequestUri.PathAndQuery}", p.Content is null ? default : JsonDocument.Parse(p.Content.ReadAsStringAsync().Result).RootElement.Clone()));
        static HttpResponseMessage Json(object o) => ServidorDeCartera.Json(HttpStatusCode.OK, o);
        if (ruta == "/api/admin/permissions/mine") return Json(new { isGlobalMasterAdmin = false, permissions = _permisos });
        if (ruta == raiz || ruta.EndsWith("/submit", StringComparison.Ordinal)) return Json(_presupuesto);
        if (ruta == $"{raiz}/settings") return Json(_reglas);
        if (ruta == $"{raiz}/scenarios") return Json(new { year = 2026, scenarios = Array.Empty<object>(), templateRules = 0 });
        if (ruta == $"{raiz}/reports")
            return Json(new[] { new { key = "execution", name = "Ejecución presupuestal", description = "¿Cómo vamos?", columns = new[] { new { key = "ejecutado", name = "Ejecutado", byDefault = true } } } });
        if (ruta == $"{raiz}/views" && p.Method == HttpMethod.Post) return Json(new { publicId = Guid.NewGuid(), name = "Comité", settings = "", isShared = false, ownerEmail = "yo", mine = true });
        if (!ruta.StartsWith($"{raiz}/reports/", StringComparison.Ordinal)) return Json(Array.Empty<object>());
        object Columna(string nombre, string tipo, string? clave) => new { nombre, tipo, clave };
        object Fila(params object?[] valores) => new { valores, resaltada = false };
        return Json(new
        {
            titulo = "Ejecución", subtitulo = "", notas = Array.Empty<string>(),
            columnas = new[] { Columna("Código", "Texto", null), Columna("Nombre", "Texto", null), Columna("Estado", "Texto", "estado"), Columna("Nodo", "Texto", "_nodo"), Columna("Tono", "Texto", "_tono") },
            filas = new[] { Fila("5105", "Personal", "Desviada", "account:5105", "alerta"), Fila("", "Resultado", "En lo previsto", null, "ok") },
        });
    }

    private static void Registrar(IServiceCollection servicios)
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        servicios.AddSingleton(servidor);
        servicios.AddSingleton(http);
        servicios.AddSingleton(auth);
        servicios.AddSingleton<INotificationService>(avisos);
        servicios.AddSingleton(new ContabilidadClient(http, auth));
        servicios.AddSingleton(new InventarioClient(http, auth));
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "coop-1")] }, avisos));
        servicios.AddScoped(sp => new DescargaDeArchivos(sp.GetRequiredService<IJSRuntime>()));
    }
}
