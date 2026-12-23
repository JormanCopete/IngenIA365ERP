using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Pages.Inventario;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using IngenIA365ERP.Shared.Tests.Sesion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Inventario;

/// <summary>2026-12-22: lo que las pantallas de Conteo y de Períodos mandan al servidor para poder contar sin código de barras y cerrar con remisiones.</summary>
public sealed class PantallasDelCierreTests : PruebaDelKit
{
    private static readonly Guid Conteo = Guid.NewGuid(), Producto = Guid.NewGuid(), Bodega = Guid.NewGuid();
    private readonly List<string> _cuerpos = [];

    public PantallasDelCierreTests() : base(s =>
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        s.AddSingleton(servidor);
        s.AddSingleton<INotificationService>(avisos);
        s.AddSingleton(new PermisosDelUsuario(http, auth, new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "x")] }, avisos));
        s.AddSingleton(new InventarioClient(http, auth));
        s.AddSingleton(new RenovadorDeSesion(new AlmacenEnMemoria(), new FabricaDeUnSoloServidor(servidor), new RelojFijo(DateTime.UtcNow)));
        s.AddSingleton<BusquedaDeProductosDeLaCooperativa>();
        s.AddScoped(sp => new DescargaDeArchivos(sp.GetRequiredService<IJSRuntime>()));
    }) => Services.GetRequiredService<ServidorDeCartera>().Responder = Responder;

    [Fact]
    public async Task El_conteo_acepta_el_codigo_del_producto_con_su_cantidad_y_el_producto_elegido_por_nombre()
    {
        var c = Render<Conteo>(p => p.Add(x => x.Id, Conteo));
        c.WaitForAssertion(() => c.FindAll("input[data-enter=propio]").Should().ContainSingle());

        c.Find("input[data-enter=propio]").Input("12*AB-1");
        await c.Find("input[data-enter=propio]").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });
        c.WaitForAssertion(() => c.FindComponents<Boton>().Should().Contain(b => b.Instance.Texto == "Buscar por nombre"));
        await c.InvokeAsync(() => c.FindComponents<Boton>().Single(b => b.Instance.Texto == "Buscar por nombre").Instance.AlPulsar.InvokeAsync());
        c.WaitForAssertion(() => c.FindComponents<SelectorDeProducto>().Should().ContainSingle());
        await c.InvokeAsync(() => c.FindComponent<SelectorDeProducto>().Instance.Elegido.InvokeAsync(
            new ProductoElegido(new ProductoEncontradoDto(Producto, "ZZ-9", "TORNILLO", null, null, "UND", 1, null, null, null), null)));
        c.Markup.Should().Contain("2 lectura(s) sin enviar").And.Contain("ZZ-9 · TORNILLO");
        await c.FindAll("button").Single(b => b.TextContent.Contains("Enviar lecturas")).ClickAsync(new());

        var cuerpo = _cuerpos.Should().ContainSingle().Which;
        cuerpo.Should().Contain("\"barcode\":\"AB-1\"").And.Contain("\"quantity\":12").And.Contain($"\"productPublicId\":\"{Producto}\"");
    }

    [Fact]
    public async Task El_mes_con_una_remision_sin_facturar_se_cierra_al_aceptarla_con_motivo()
    {
        var c = Render<Periodos>();
        c.WaitForAssertion(() => c.FindAll("button").Should().Contain(b => b.TextContent.Contains("Revisar cierre")));
        await c.FindAll("button").Single(b => b.TextContent.Contains("Revisar cierre")).ClickAsync(new());
        c.WaitForAssertion(() => c.FindComponents<RemisionesDelCierre>().Should().ContainSingle());
        c.Markup.Should().Contain("CON-3").And.Contain("no tiene su ajuste");
        bool Bloqueado() => c.FindAll("button").Single(b => b.TextContent.Trim() == "Cerrar el mes").HasAttribute("disabled");
        Bloqueado().Should().BeTrue();

        await c.InvokeAsync(() => c.FindComponents<Syncfusion.Blazor.Buttons.SfCheckBox<bool>>().First(x => x.Instance.Label!.StartsWith("Reconozco")).Instance.CheckedChanged.InvokeAsync(true));
        var remisiones = c.FindComponent<RemisionesDelCierre>();
        await c.InvokeAsync(() => remisiones.Instance.AceptadasChanged.InvokeAsync(true));
        Bloqueado().Should().BeTrue("falta el motivo");
        await c.InvokeAsync(() => remisiones.Instance.MotivoChanged.InvokeAsync("Se factura en diciembre"));
        Bloqueado().Should().BeFalse();
        await c.FindAll("button").Single(b => b.TextContent.Trim() == "Cerrar el mes").ClickAsync(new());

        _cuerpos.Should().ContainSingle().Which.Should().Contain("\"acknowledgeWarnings\":true").And.Contain("\"acceptUnbilledShipments\":true")
            .And.Contain("Se factura en diciembre");
    }

    private HttpResponseMessage Responder(HttpRequestMessage r)
    {
        var ruta = r.RequestUri!.AbsolutePath;
        if (r.Method == HttpMethod.Post) _cuerpos.Add(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        object cuerpo = (r.Method.Method, ruta) switch
        {
            (_, "/api/admin/permissions/mine") => new { isGlobalMasterAdmin = true, permissions = Array.Empty<string>() },
            (_, "/api/inventory/products/search-mode") => new { mode = "VentanaF2" },
            ("GET", "/api/inventory/periods") => new { startDate = "2026-11-01", lastClosedDate = (string?)null, periods = new[] { new { year = 2026, month = 11, status = 1 } } },
            ("GET", "/api/inventory/periods/2026/11/close") => new
            {
                year = 2026, month = 11, canClose = true, blockers = new { openCounts = Array.Empty<object>() },
                warnings = new
                {
                    drafts = 0, pendingApproval = 0, unresolvedTransfers = Array.Empty<object>(), messages = new { pending = 0, inBatch = 0, rejected = 0 },
                    unadjustedCounts = new[] { new { countPublicId = Conteo, displayNumber = "CON-3", warehouse = "PRIN", snapshotDate = "2026-11-29", lines = 2 } },
                },
                unbilledShipments = new[] { new { documentPublicId = Guid.NewGuid(), displayNumber = "REM-7", customer = "Cliente", value = 1000m, valueSource = "Price" } },
                unbilledTotal = 1000m,
            },
            ("POST", "/api/inventory/periods/2026/11/close") => new
            {
                year = 2026, month = 11, closedAt = "2026-12-01T12:00:00Z", closingVersion = 1, valuation = Array.Empty<object>(), total = 0m, messagePublicId = Guid.NewGuid(),
            },
            _ when ruta.EndsWith("/captures", StringComparison.Ordinal) => new { accepted = 2, rejected = Array.Empty<object>(), lines = Array.Empty<object>() },
            _ when ruta.EndsWith("/locations", StringComparison.Ordinal) => Array.Empty<object>(),
            _ when ruta.StartsWith("/api/inventory/counts/", StringComparison.Ordinal) => new
            {
                publicId = Conteo, state = "Open", snapshotAt = "2026-11-29T15:00:00Z", snapshotDate = "2026-11-29", round = 1,
                warehouse = new { publicId = Bodega, code = "PRIN", name = "Principal" }, documentType = new { publicId = Guid.NewGuid(), code = "CON", name = "Conteo" },
            },
            _ => new { },
        };
        return ServidorDeCartera.Json(HttpStatusCode.OK, cuerpo);
    }
}
