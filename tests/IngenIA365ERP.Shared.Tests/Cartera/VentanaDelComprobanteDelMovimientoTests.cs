using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Cartera;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>Feature 039 (B2): la ventana del comprobante de un movimiento: las líneas de lo consultado primero, todas a pedido, y el error a la vista.</summary>
public class VentanaDelComprobanteDelMovimientoTests : PruebaDelKit
{
    private static readonly Guid Documento = Guid.NewGuid();

    public VentanaDelComprobanteDelMovimientoTests() : base(s => s.AddSingleton<INotificationService>(new NotificacionesGrabadas())) { }

    private static object Linea(int n, string tercero, bool suya) => new { lineNumber = n, accountCode = "14430501", accountName = "Intereses", thirdParty = tercero,
        thirdPartyDocument = "1", crossDocument = "CR 000124", description = "", debit = 100m, credit = 0m, isOwn = suya };

    private static (ComprobantesDeLosMovimientos Estado, ServidorDeCartera Servidor) Armar()
    {
        var servidor = new ServidorDeCartera
        {
            Responder = p =>
            {
                var todas = p.RequestUri!.Query.Contains("onlyOwn=false", StringComparison.Ordinal);
                object[] lineas = todas ? [Linea(1, "Ana Prueba", true), Linea(2, "Beto Prueba", false)] : [Linea(1, "Ana Prueba", true)];
                return ServidorDeCartera.Json(HttpStatusCode.OK, new { documentPublicId = Documento, number = "CA-7", date = "2026-12-03", status = 2,
                    description = "Lote 1", allLines = 2, ownLines = 1, ownBy = "Product", onlyOwn = !todas, debit = 100m, credit = 0m,
                    lines = new { items = lineas, page = 1, pageSize = 20, totalCount = lineas.Length } });
            },
        };
        var (http, auth) = servidor.Sesion();
        var ventana = new EstadoDeLaVentanaEstadoDeCuenta(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, () => Task.CompletedTask);
        return (new ComprobantesDeLosMovimientos(ventana, new IntegracionContableDeCarteraClient(http, auth), null!, new NotificacionesGrabadas()), servidor);
    }

    [Fact]
    public async Task Abre_con_las_lineas_de_lo_consultado_y_deja_ver_todas()
    {
        var (estado, _) = Armar();
        await estado.VerAsync(Documento);
        var cut = Render<VentanaDelComprobanteDelMovimiento>(p => p.Add(x => x.Estado, estado));

        cut.Markup.Should().Contain("CA-7 · 03/12/2026").And.Contain("Ana Prueba").And.NotContain("Beto Prueba").And.Contain("1 de 2 líneas");

        await estado.MostrarSoloSuyasAsync(false);
        cut.Render();

        cut.Markup.Should().Contain("Beto Prueba").And.Contain("De lo consultado");
        cut.FindAll("strong").Should().Contain(e => e.TextContent.Contains("14430501"), "las suyas van en negrita");
    }

    [Fact]
    public async Task Si_no_se_puede_leer_lo_dice_en_la_ventana()
    {
        var (estado, servidor) = Armar();
        servidor.Responder = _ => ServidorDeCartera.Json(HttpStatusCode.NotFound, new { success = false, error = new { code = "Accounting.Document.NotFound", message = "El comprobante no existe." } });

        await estado.VerAsync(Documento);

        Render<VentanaDelComprobanteDelMovimiento>(p => p.Add(x => x.Estado, estado)).FindAll(".aviso-error").Should().ContainSingle();
        estado.Cerrar();
        estado.Error.Should().BeNull();
    }
}
