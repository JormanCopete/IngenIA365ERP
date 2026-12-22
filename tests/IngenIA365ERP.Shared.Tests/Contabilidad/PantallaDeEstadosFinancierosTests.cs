using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Pages.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Tests.Cartera;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// 2026-12-21 (pedido del dueño): los estados financieros se leen en pesos, miles o millones y se comparan sin pulsar «Consultar»; la pantalla los
/// pinta con el diseño del archivo, cada sección como título de grupo, y el clic en un rubro abre el libro auxiliar en pesos.
/// </summary>
public sealed class PantallaDeEstadosFinancierosTests : PruebaDelKit
{
    private readonly ServidorDeCartera _servidor;

    public PantallaDeEstadosFinancierosTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _servidor.Responder = Responder;
    }

    private IReadOnlyList<string> Consultas => [.. _servidor.Vistas.Select(v => v.Ruta).Where(r => r.Contains("/reports/accounting/financial-position", StringComparison.Ordinal))];

    private IRenderedComponent<EstadosFinancieros> Abrir()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/contabilidad/estados-financieros?to=2026-11-30");
        var c = Render<EstadosFinancieros>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().NotBeEmpty());
        return c;
    }

    private static Task Elegir(IRenderedComponent<EstadosFinancieros> c, string etiqueta, string valor)
    {
        var lista = c.FindComponents<CampoLista<OpcionDeLista<string>, string>>().Single(l => l.Instance.Etiqueta == etiqueta);
        return c.InvokeAsync(() => lista.Instance.ValorChanged.InvokeAsync(valor));
    }

    [Fact]
    public async Task Cambiar_la_unidad_o_la_comparacion_consulta_de_una_vez()
    {
        var c = Abrir();
        Consultas.Should().ContainSingle().Which.Should().Contain("unit=units").And.Contain("compare=previous-year").And.Contain("executive=true");

        await Elegir(c, "Valores en", "thousands");
        Consultas.Should().HaveCount(2);
        Consultas[1].Should().Contain("unit=thousands");

        await Elegir(c, "Comparar con", "custom");
        Consultas.Should().HaveCount(2, "falta la fecha con que se compara");
        var fecha = c.FindComponent<CampoFecha<DateOnly?>>();
        fecha.Instance.Etiqueta.Should().Be("Comparar al");
        await c.InvokeAsync(() => fecha.Instance.ValorChanged.InvokeAsync(new DateOnly(2024, 12, 31)));
        Consultas.Should().HaveCount(3);
        Consultas[2].Should().Contain("compareTo=2024-12-31");
        c.FindComponent<PresentacionDelInforme>().Markup.Should().NotContain("Cifras", "a una fecha de corte ya es acumulado");
    }

    [Fact]
    public void Las_secciones_son_titulos_y_el_rubro_abre_el_libro_en_pesos()
    {
        var c = Abrir();
        c.FindAll("tr.titulo-de-seccion").Select(x => x.TextContent).Should().Equal("Activo", "Pasivo");
        c.Find("tr.resaltada").TextContent.Should().Contain("1,560").And.Contain("59.21 %");

        c.FindAll("tbody tr.clicable")[0].Click();
        var destino = Services.GetRequiredService<NavigationManager>().Uri;
        destino.Should().Contain("libro-auxiliar?from=2026-01-01&to=2026-11-30&niifItem=ESF-A-EFE").And.NotContain("unit").And.NotContain("compare");
    }

    private static HttpResponseMessage Responder(HttpRequestMessage req)
    {
        var ruta = req.RequestUri!.AbsolutePath;
        if (ruta == "/api/admin/permissions/mine") return ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = true, permissions = Array.Empty<string>() });
        if (!ruta.EndsWith("/accounting/financial-position", StringComparison.Ordinal)) return ServidorDeCartera.Json(HttpStatusCode.OK, new { });
        object Fila(string nombre, decimal a, decimal? pct, string seccion, string rubro, bool total = false) =>
            new { valores = new object?[] { nombre, a, pct, rubro }, seccion, resaltada = total };
        return ServidorDeCartera.Json(HttpStatusCode.OK, new
        {
            titulo = "Estado de situación financiera", subtitulo = "Al 30/11/2026", gerencial = true,
            columnas = new object[] { new { nombre = "Nombre", tipo = "Texto" }, new { nombre = "30/11/2026", tipo = "MontoSinCentavos" }, new { nombre = "Var. %", tipo = "PorcentajeContable" }, new { nombre = "_rubro", tipo = "Texto", clave = "_rubro" } },
            filas = new[] { Fila("Efectivo", 1250.4m, 27.58m, "Activo", "ESF-A-EFE"), Fila("Total activo", 1560.4m, 59.21m, "Activo", "ESF-A", true), Fila("Obligaciones", 400m, null, "Pasivo", "ESF-P-OBL") },
            notas = Array.Empty<string>(),
            encabezado = new object[] { new { etiqueta = "Valores en", valor = "Miles de pesos", tipo = "Texto", destacado = false }, new { etiqueta = "Activo", valor = 1560.4m, tipo = "MontoSinCentavos", destacado = true } },
        });
    }

    private static void Registrar(IServiceCollection servicios)
    {
        var servidor = new ServidorDeCartera();
        var avisos = new NotificacionesGrabadas();
        var (http, auth) = servidor.Sesion();
        var estado = new EstadoDeAutenticacionFalso { Claims = [("active_tenant_id", "coop-1")] };
        servicios.AddSingleton(servidor);
        servicios.AddSingleton(http);
        servicios.AddSingleton(auth);
        servicios.AddSingleton<INotificationService>(avisos);
        servicios.AddSingleton(new ContabilidadClient(http, auth));
        servicios.AddSingleton(new PersonasClient(http, auth));
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, estado, avisos));
        servicios.AddScoped(sp => new PreferenciasClient(http, auth, sp.GetRequiredService<IJSRuntime>(), NullLogger<PreferenciasClient>.Instance));
        servicios.AddScoped(sp => new DescargaDeArchivos(sp.GetRequiredService<IJSRuntime>()));
    }
}
