using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto.Escenarios;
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

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>Feature 042, P2: la pestaña Escenarios. Qué se manda al servidor, qué se avisa antes de mandarlo y qué ve quien sólo consulta.</summary>
public class EscenariosDelPresupuestoTests : PruebaDelKit
{
    private static readonly Guid Id = Guid.NewGuid(), Linea = Guid.NewGuid();
    private readonly ServidorDeCartera _servidor;
    private readonly List<(string Peticion, JsonElement Cuerpo)> _mandado = [];
    private string[] _permisos = ["Accounting.Budget.View", "Accounting.Budget.Manage"];
    private bool _calculado = true;
    private HttpStatusCode _alConvertir = HttpStatusCode.OK;

    public EscenariosDelPresupuestoTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _servidor.Responder = Responder;
    }

    private NotificacionesGrabadas Avisos => (NotificacionesGrabadas)Services.GetRequiredService<INotificationService>();

    private EstadoDeLosEscenarios Estado()
    {
        var presupuesto = new EstadoDelPresupuesto(Services.GetRequiredService<ContabilidadClient>(), Avisos, Services.GetRequiredService<HttpClient>()) { Anio = 2027 };
        presupuesto.CargarAsync(null).GetAwaiter().GetResult();
        return new EstadoDeLosEscenarios(Services.GetRequiredService<ContabilidadClient>(), Avisos, presupuesto);
    }

    private IRenderedComponent<EscenariosDelPresupuesto> Abrir(out EstadoDeLosEscenarios estado)
    {
        var suyo = estado = Estado();
        var c = Render<EscenariosDelPresupuesto>(p => p.Add(x => x.Estado, suyo));
        c.WaitForAssertion(() => c.Markup.Should().Contain("Esperado"));
        c.InvokeAsync(() => suyo.AbrirAsync(Id)).GetAwaiter().GetResult();
        c.Render();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Datos y reglas"));
        return c;
    }

    private static string[] Botones(IRenderedComponent<EscenariosDelPresupuesto> c) => [.. c.FindAll("button").Select(b => b.TextContent.Trim())];

    [Fact]
    public void Quien_elabora_puede_calcular_y_pasar_al_presupuesto_y_quien_consulta_solo_mira()
    {
        var c = Abrir(out _);
        c.WaitForAssertion(() => Botones(c).Should().Contain(["Calcular otra vez", "Pasar al presupuesto", "Eliminar"]));

        _permisos = ["Accounting.Budget.View"];
        using var otra = new EscenariosDelPresupuestoTests { _permisos = _permisos };
        var solo = otra.Abrir(out var _);
        solo.WaitForAssertion(() => Botones(solo).Should().Contain("Todos los escenarios").And.NotContain(["Calcular otra vez", "Pasar al presupuesto", "Eliminar", "Agregar regla"]));
    }

    [Fact]
    public void Volver_a_la_lista_no_deja_la_ventana_sin_escenario()
    {
        var c = Abrir(out var estado);
        c.FindAll("button").Single(b => b.TextContent.Trim() == "Todos los escenarios").Click();
        c.WaitForAssertion(() => estado.Abierto.Should().BeNull());
        c.WaitForAssertion(() => Botones(c).Should().Contain("Nuevo escenario").And.NotContain("Todos los escenarios"));
    }

    [Fact]
    public async Task Calcular_guarda_antes_lo_escrito_y_manda_la_revision_que_se_leyo()
    {
        var e = Estado();
        await e.CargarAsync();
        await e.AbrirAsync(Id);
        e.Configuracion.Supuestos.Single(s => s.EsIpc).Valor = 6.62m;
        e.Configuracion.Sugerir();
        e.Tocar();

        (await e.CalcularAsync(false)).Should().BeTrue();

        _mandado.Select(m => m.Peticion).Should().Equal($"PUT /scenarios/{Id}", $"POST /scenarios/{Id}/calculate");
        var cuerpo = _mandado[0].Cuerpo;
        cuerpo.GetProperty("revision").GetString().Should().Be("r1");
        var entrada = cuerpo.GetProperty("input");
        entrada.GetProperty("historyUntil").GetString().Should().Be("2026-11-30");
        entrada.GetProperty("rules").EnumerateArray().Select(r => $"{r.GetProperty("accountPrefix")} {r.GetProperty("factor")}").Should().Equal("4 Ipc", "5 Ipc", "5105 Ipc");
        entrada.GetProperty("assumptions").EnumerateArray().Should().ContainSingle("los supuestos en blanco no se mandan").Which.GetProperty("value").GetDecimal().Should().Be(6.62m);
        e.Sucio.Should().BeFalse();
    }

    [Theory]
    [InlineData("marzo", null, "no es un mes")]
    [InlineData(null, "15", "no es un comprobante")]
    public async Task Lo_mal_escrito_se_dice_sin_mandarlo(string? meses, string? comprobantes, string dice)
    {
        var e = Estado();
        await e.AbrirAsync(Id);
        (e.Configuracion.MesesExcluidos, e.Configuracion.ComprobantesExcluidos) = (meses, comprobantes);
        e.Tocar();
        (await e.GuardarAsync()).Should().BeFalse();
        _mandado.Should().BeEmpty();
        e.Configuracion.Falta().Should().Contain(dice);
        e.Sucio.Should().BeTrue("lo escrito sigue ahí");
    }

    [Fact]
    public async Task Una_regla_con_un_supuesto_sin_valor_se_avisa_y_un_indice_sin_el_anio_anterior_tambien()
    {
        var e = Estado();
        await e.AbrirAsync(Id);
        e.Configuracion.Sugerir();
        e.Configuracion.Falta().Should().Contain("IPC");
        e.Configuracion.Supuestos.Single(s => s.EsIpc).Valor = 5m;
        e.Configuracion.Falta().Should().BeNull();
        var minimo = e.Configuracion.Supuestos.Single(s => s.Clase == OpcionesDeProyeccion.SalarioMinimo);
        minimo.Valor = 110m;
        e.Configuracion.Falta().Should().Contain("año anterior");
        minimo.Anterior = 100m;
        (e.Configuracion.Falta(), minimo.Aumento).Should().Be((null, 10m));
    }

    [Fact]
    public async Task Pasar_al_presupuesto_manda_las_dos_revisiones_y_un_choque_vuelve_a_leer_el_presupuesto()
    {
        var e = Estado();
        await e.AbrirAsync(Id);
        (await e.ConvertirAsync(true, "Acta 3")).Should().BeTrue();
        var cuerpo = _mandado.Single().Cuerpo;
        (cuerpo.GetProperty("revision").GetString(), cuerpo.GetProperty("budgetRevision").GetString(), cuerpo.GetProperty("replaceAll").GetBoolean()).Should().Be(("r1", "1.0", true));
        e.Presupuesto.Lineas.Should().ContainSingle();

        _alConvertir = HttpStatusCode.Conflict;
        (await e.ConvertirAsync(true, "Acta 3")).Should().BeFalse();
        e.Abierto.Should().NotBeNull();
    }

    [Fact]
    public async Task Ajustar_un_valor_no_pierde_lo_que_se_esta_escribiendo_en_los_datos()
    {
        var e = Estado();
        await e.AbrirAsync(Id);
        e.Configuracion.Nombre = "Otro nombre";
        e.Tocar();
        (await e.AjustarAsync(Linea, [.. Enumerable.Repeat(5m, 12)])).Should().BeTrue();
        (e.Configuracion.Nombre, e.Sucio).Should().Be(("Otro nombre", true));
    }

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        const string raiz = "/api/accounting/budgets";
        var ruta = p.RequestUri!.AbsolutePath;
        if (ruta == "/api/admin/permissions/mine") return ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = _permisos });
        if (p.Method != HttpMethod.Get)
        {
            _mandado.Add(($"{p.Method} {ruta[raiz.Length..]}", p.Content is null ? default : JsonDocument.Parse(p.Content.ReadAsStringAsync().Result).RootElement.Clone()));
            if (ruta.EndsWith("/convert", StringComparison.Ordinal))
                return _alConvertir == HttpStatusCode.OK ? ServidorDeCartera.Json(HttpStatusCode.OK, Presupuesto())
                    : ServidorDeCartera.Json(_alConvertir, new { error = new { code = "Concurrency.BudgetChanged", message = "Cambió" } });
        }
        if (ruta == raiz) return ServidorDeCartera.Json(HttpStatusCode.OK, Presupuesto());
        if (ruta == $"{raiz}/scenarios") return ServidorDeCartera.Json(HttpStatusCode.OK, new { year = 2027, scenarios = new[] { Resumen() }, templateRules = 0 });
        if (!ruta.StartsWith($"{raiz}/scenarios/", StringComparison.Ordinal)) return ServidorDeCartera.Json(HttpStatusCode.OK, Array.Empty<object>());
        return ServidorDeCartera.Json(HttpStatusCode.OK, new
        {
            summary = Resumen(), detail = "Company", historyFromYear = 2024, historyUntil = "2026-11-30", excludedMonths = Array.Empty<string>(), excludedVouchers = Array.Empty<string>(), roundTo = 1,
            assumptions = Array.Empty<object>(), rules = Array.Empty<object>(), withoutRule = Array.Empty<string>(),
            lines = new[] { new { publicId = Linea, accountCode = "5101", accountName = "Papelería", baseAmount = 1000m, amounts = Enumerable.Repeat(100m, 12), total = 1200m, calculatedTotal = 1200m, isManual = false, pending = false, explanation = "Regla 5" } },
        });
    }

    private object Resumen() => new { publicId = Id, year = 2027, name = "Esperado", revision = "r1", calculatedAt = _calculado ? DateTime.UtcNow : (DateTime?)null, lines = 1, pending = 0, income = 0m, expense = 1200m, result = -1200m };

    private static object Presupuesto() => new
    {
        year = 2027, version = 1, status = "Draft", versions = Array.Empty<object>(), revision = "1.0",
        lines = new[] { new { accountPublicId = Guid.NewGuid(), accountCode = "5101", accountName = "Papelería", amounts = Enumerable.Repeat(100m, 12), total = 1200m } },
    };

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
