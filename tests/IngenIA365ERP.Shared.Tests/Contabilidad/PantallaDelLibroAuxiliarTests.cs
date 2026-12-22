using System.Net;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Pages.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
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
/// 2026-12-21 (pedido del dueño): la pantalla del libro auxiliar entera. Al subir a una cuenta superior muestra lo ya consultado sin volver a
/// pedirlo, en la página y con la fila por la que se había entrado; «Consultar» lo pide de nuevo. Los saldos van arriba y los filtros aplicados se
/// leen con el panel plegado.
/// </summary>
public sealed class PantallaDelLibroAuxiliarTests : PruebaDelKit
{
    private const string Desde = "/contabilidad/libro-auxiliar?from=2026-01-01&to=2026-12-31&accountFrom=11";
    private readonly ServidorDeCartera _servidor;

    public PantallaDelLibroAuxiliarTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeCartera>();
        _servidor.Responder = Responder;
    }

    private int Consultas => _servidor.Vistas.Count(v => v.Ruta.Contains("/accounting/ledger", StringComparison.Ordinal));

    private IRenderedComponent<LibroAuxiliar> Abrir(string direccion = Desde)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(direccion);
        var c = Render<LibroAuxiliar>();
        c.WaitForAssertion(() => c.FindAll("tbody tr.clicable").Should().NotBeEmpty());
        return c;
    }

    [Fact]
    public void Subir_no_vuelve_a_pedir_y_resalta_por_donde_se_entro()
    {
        var c = Abrir();
        Consultas.Should().Be(1);
        c.FindAll("tbody tr.clicable")[2].Click();
        c.WaitForAssertion(() => c.Markup.Should().Contain("Hija de 13"));
        Consultas.Should().Be(2);

        c.FindAll("button").First(b => b.TextContent.Contains("Subir a")).Click();
        c.WaitForAssertion(() => c.Find("tr.fila-seleccionada").TextContent.Should().Contain("Cuenta 13"));
        Consultas.Should().Be(2, "lo ya visto no se vuelve a pedir");

        c.FindAll("button").First(b => b.TextContent.Trim() == "Consultar").Click();
        c.WaitForAssertion(() => Consultas.Should().Be(3));
    }

    [Fact]
    public void Los_saldos_y_los_filtros_aplicados_quedan_a_la_vista()
    {
        var c = Abrir();

        c.FindComponent<SaldosDelLibro>().FindAll(".kpi-value").Select(x => x.TextContent).Should().Equal("1,500.00", "2,150.50");
        c.Find(".filtros-aplicados").TextContent.Should().Contain("Cuenta 11");
        c.FindAll(".filtros-plegados").Should().BeEmpty();
    }

    [Fact]
    public void Exportar_es_un_boton_que_ofrece_los_tres_formatos()
    {
        var c = Abrir();
        string[] Formatos() => [.. c.FindComponent<ExportarElLibro>().FindAll("button").Select(b => b.TextContent.Trim())];

        Formatos().Should().Equal("Exportar");
        c.FindComponent<ExportarElLibro>().Find("button").Click();
        Formatos().Should().Equal("Exportar", "Excel", "PDF", "Word");
        c.FindComponent<ExportarElLibro>().FindAll("button")[2].Click();
        c.WaitForAssertion(() => _servidor.Vistas.Should().Contain(v => v.Ruta.Contains("format=pdf", StringComparison.Ordinal)));
        c.WaitForAssertion(() => Formatos().Should().Equal("Exportar"));
    }

    /// <summary>2026-12-21: con «Mostrar movimientos de cada cuenta» recordado, entrar al libro mostraba un error; ahora dice qué elegir.</summary>
    [Fact]
    public void Entrar_sin_cuenta_no_consulta_ni_da_error()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/contabilidad/libro-auxiliar?from=2026-01-01&to=2026-12-31&showEntries=true");
        var c = Render<LibroAuxiliar>();
        c.WaitForAssertion(() => c.Markup.Should().Contain("una cuenta, un rango de cuentas o una rama y pulse"));
        Consultas.Should().Be(0);
    }

    private static HttpResponseMessage Responder(HttpRequestMessage req)
    {
        var ruta = req.RequestUri!.AbsolutePath;
        if (ruta == "/api/admin/permissions/mine") return ServidorDeCartera.Json(HttpStatusCode.OK, new { isGlobalMasterAdmin = true, permissions = Array.Empty<string>() });
        if (!ruta.EndsWith("/accounting/ledger", StringComparison.Ordinal)) return ServidorDeCartera.Json(HttpStatusCode.OK, new { });
        var nodo = CaminoDelLibro.Parametro(req.RequestUri.Query, "node");
        var padre = nodo?["account:".Length..];
        return ServidorDeCartera.Json(HttpStatusCode.OK, new
        {
            titulo = "Libro auxiliar", subtitulo = "Cuentas", notas = Array.Empty<string>(),
            columnas = new object[] { new { nombre = "Código", tipo = "Texto" }, new { nombre = "Nombre", tipo = "Texto" }, new { nombre = "Nodo", tipo = "Texto", clave = "_nodo" } },
            filas = Enumerable.Range(1, 5).Select(i => padre is null
                ? new { valores = new[] { $"1{i}", $"Cuenta 1{i}", $"account:1{i}" }, resaltada = false }
                : new { valores = new[] { $"{padre}0{i}", $"Hija de {padre}", $"account:{padre}0{i}" }, resaltada = false }).ToArray(),
            camino = padre is null ? [] : new[] { new { nivel = "Grupo", texto = $"{padre} Cuenta {padre}", nodo } },
            resumen = new[] { new { etiqueta = "Débitos", valor = 1500m, tipo = "MontoContable" }, new { etiqueta = "Créditos", valor = 2150.5m, tipo = "MontoContable" } },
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
        servicios.AddSingleton(new IngenIA365ERP.Shared.Services.Core.PersonasClient(http, auth));
        servicios.AddSingleton(new PermisosDelUsuario(http, auth, estado, avisos));
        servicios.AddScoped(sp => new PreferenciasClient(http, auth, sp.GetRequiredService<IJSRuntime>(), NullLogger<PreferenciasClient>.Instance));
        servicios.AddScoped(sp => new DescargaDeArchivos(sp.GetRequiredService<IJSRuntime>()));
    }
}
