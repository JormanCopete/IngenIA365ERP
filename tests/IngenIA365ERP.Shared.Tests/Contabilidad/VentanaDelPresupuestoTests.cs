using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad.Presupuesto;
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

/// <summary>Feature 042: la ventana nueva ofrece a cada quien lo que su permiso le deja, y lo digitado en la grilla llega al estado.</summary>
public class VentanaDelPresupuestoTests : PruebaDelKit
{
    private readonly ServidorDeCartera _servidor;
    private string[] _permisos = [];

    public VentanaDelPresupuestoTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _servidor.Responder = Responder;
    }

    private IRenderedComponent<ElaborarPresupuesto> Abrir(out EstadoDelPresupuesto estado, params string[] permisos)
    {
        _permisos = ["Accounting.Budget.View", .. permisos];
        estado = new EstadoDelPresupuesto(Services.GetRequiredService<ContabilidadClient>(), Services.GetRequiredService<INotificationService>(), Services.GetRequiredService<HttpClient>()) { Anio = 2027 };
        estado.CargarAsync(null).GetAwaiter().GetResult();
        var suyo = estado;
        var c = Render<ElaborarPresupuesto>(p => p.Add(x => x.Estado, suyo));
        c.WaitForAssertion(() => c.Markup.Should().Contain("5101"));
        return c;
    }

    private static string[] Botones(IRenderedComponent<ElaborarPresupuesto> c) => [.. c.FindAll("button").Select(b => b.TextContent.Trim())];

    [Fact]
    public void Quien_solo_consulta_ve_los_valores_sin_campos_ni_acciones_de_escritura()
    {
        var c = Abrir(out _);
        c.FindAll("[data-linea] input").Should().BeEmpty();
        Botones(c).Should().NotContain(["Cargar desde archivo", "Aprobar", "Agregar", "Cambiar en bloque"]);
        c.Markup.Should().Contain("1,200");
    }

    [Fact]
    public void Quien_elabora_digita_pero_no_aprueba_ni_carga()
    {
        var c = Abrir(out var estado, "Accounting.Budget.Manage");
        c.WaitForAssertion(() => c.FindAll("[data-linea] input").Should().HaveCount(12));
        Botones(c).Should().Contain(["Agregar", "Cambiar en bloque"]).And.NotContain(["Aprobar", "Cargar desde archivo"]);

        c.Find("#presupuesto-linea-0-v1-0").Change("500");
        estado.Lineas[0].Amounts[0].Should().Be(500m);
        c.Render();
        Botones(c).Should().Contain("Guardar 1 cambios");
    }

    [Fact]
    public void Quien_aprueba_ve_Aprobar_y_quien_carga_ve_Cargar()
    {
        var c = Abrir(out _, "Accounting.Budget.Approve", "Accounting.Budget.Import");
        c.WaitForAssertion(() => Botones(c).Should().Contain(["Aprobar", "Cargar desde archivo"]).And.NotContain("Agregar"));
        c.FindAll("[data-linea] input").Should().BeEmpty();
    }

    [Fact]
    public void Digitar_el_total_del_anio_se_reparte_en_los_meses()
    {
        var c = Abrir(out var estado, "Accounting.Budget.Manage");
        c.WaitForAssertion(() => c.FindAll("[data-linea] input").Should().HaveCount(12));
        var vista = c.FindComponents<IngenIA365ERP.Shared.Components.Kit.CampoLista<IngenIA365ERP.Shared.Components.Kit.OpcionDeLista<int>, int>>().Single(x => x.Instance.Etiqueta == "Ver por");
        c.InvokeAsync(() => vista.Instance.ValorChanged.InvokeAsync((int)VistaDelPresupuesto.Anual)).GetAwaiter().GetResult();
        c.WaitForAssertion(() => c.FindAll("[data-linea] input").Should().ContainSingle());

        c.Find("[data-linea] input").Change("2400");

        estado.Lineas[0].Amounts.Should().OnlyContain(m => m == 200m);
    }

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        var ruta = p.RequestUri!.AbsolutePath;
        if (ruta == "/api/admin/permissions/mine") return ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = false, permissions = _permisos });
        if (ruta != "/api/accounting/budgets") return ServidorDeCartera.Json(HttpStatusCode.OK, Array.Empty<object>());
        return ServidorDeCartera.Json(HttpStatusCode.OK, new
        {
            year = 2027, version = 1, status = "Draft", versions = Array.Empty<object>(), revision = "1.0",
            lines = new[] { new { accountPublicId = Guid.NewGuid(), accountCode = "5101", accountName = "Papelería", amounts = Enumerable.Repeat(100m, 12), total = 1200m } },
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
