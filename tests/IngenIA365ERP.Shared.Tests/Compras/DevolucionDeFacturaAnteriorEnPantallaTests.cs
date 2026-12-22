using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Compras;
using IngenIA365ERP.Shared.Components.Compras.Devoluciones;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Teclado;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using IngenIA365ERP.Shared.Tests.Sesion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Compras;

/// <summary>
/// Feature 039: devolver contra facturas del sistema anterior y seguir a la nota crédito, por las clases de estado y contra un servidor de prueba. Los números
/// son los del caso: 8 × 8.900 con 10 % (devuelto todo) y 5 × 9.900 con 10 % (se devuelven 2). (nuevo)
/// </summary>
public sealed class DevolucionDeFacturaAnteriorEnPantallaTests : PruebaDelKit
{
    private static readonly Guid Persona = Guid.NewGuid(), FacturaA = Guid.NewGuid(), FacturaB = Guid.NewGuid(), LineaA = Guid.NewGuid(), LineaB = Guid.NewGuid();
    private static readonly Guid Iva19 = Guid.NewGuid(), Rete25 = Guid.NewGuid(), Bodega = Guid.NewGuid(), Tipo = Guid.NewGuid(), Devolucion = Guid.NewGuid(), Nota = Guid.NewGuid();
    private static readonly ContraparteDeInventarioDto Proveedor = new(Persona, "PROVEEDOR DE PRUEBA SAS", "900000001");
    private static readonly PersonSearchPicker.PersonSearchItem Elegido = new() { PublicId = Persona, IdentificationNumber = "900000001", FullName = "PROVEEDOR DE PRUEBA SAS" };

    private readonly ServidorDeIntegracion _servidor;
    private readonly NotificacionesGrabadas _avisos = new() { Advertencias = [] };
    private readonly ComprasClient _compras;
    private readonly InventarioClient _inventario;

    /// <summary>Lo que tiene cada factura por devolver; cambia al confirmar.</summary>
    private decimal _acreditadoDeA;
    private HttpStatusCode _alConfirmar = HttpStatusCode.OK;

    public DevolucionDeFacturaAnteriorEnPantallaTests() : base(Registrar)
    {
        _servidor = Services.GetRequiredService<ServidorDeIntegracion>();
        _compras = Services.GetRequiredService<ComprasClient>();
        _inventario = Services.GetRequiredService<InventarioClient>();
        _servidor.Responder = Responder;
    }

    private static void Registrar(IServiceCollection servicios)
    {
        PermisosDePrueba.DelMaestro(servicios);
        var servidor = new ServidorDeIntegracion();
        var (http, auth) = servidor.ConSesion();
        servicios.AddSingleton(servidor);
        servicios.AddSingleton(http);
        servicios.AddSingleton(new ComprasClient(http, auth));
        servicios.AddSingleton(new InventarioClient(http, auth));
        servicios.AddSingleton(new PersonasClient(http, auth));
        servicios.AddSingleton(new BusquedaDeProductosDeLaCooperativa(new InventarioClient(http, auth), new RenovadorDeSesion(new AlmacenEnMemoria(), new FabricaDeUnSoloServidor(servidor), TimeProvider.System)));
        servicios.AddSingleton<AuthenticationStateProvider>(new EstadoDeAutenticacionFalso());
    }

    private static FacturaAnteriorDto Factura(Guid id, string numero, Guid linea, decimal cantidad, decimal precio, decimal descuento, decimal iva, decimal retencion, decimal devuelto, decimal acreditado)
    {
        var bruto = cantidad * precio;
        return new(id, Proveedor, "FV", numero, "FV" + numero, new DateOnly(2026, 9, 10), null, "FV" + numero, null, bruto, descuento, iva, retencion, bruto - descuento + iva,
            bruto - descuento + iva - retencion, devuelto == 0m, [1],
            [
                new(linea, 1, new(Guid.NewGuid(), "R-" + numero, "REPUESTO " + numero), new UnidadDeLineaDto(Guid.NewGuid(), "UND"), cantidad, precio, bruto, descuento, bruto - descuento,
                    Iva19, 0.19m, iva, false, Rete25, 0.025m, retencion, devuelto, acreditado, cantidad - devuelto),
            ]);
    }

    private FacturaAnteriorDto A(bool devuelta = false) => Factura(FacturaA, "501", LineaA, 8m, 8_900m, 7_120m, 12_175.20m, 1_602m, devuelta ? 8m : 0m, _acreditadoDeA);
    private static FacturaAnteriorDto B(bool devuelta = false) => Factura(FacturaB, "733", LineaB, 5m, 9_900m, 4_950m, 8_464.50m, 1_113.75m, devuelta ? 2m : 0m, 0m);

    private bool _devuelto;

    private HttpResponseMessage Responder(HttpRequestMessage p)
    {
        var ruta = p.RequestUri!.AbsolutePath;
        object? cuerpo = ruta switch
        {
            _ when ruta.EndsWith("/document-types") => new[] { new { publicId = Tipo, code = "DVP", name = "Devolución", @class = ClasesDeCompra.Devolucion, isActive = true },
                new { publicId = Tipo, code = "NCP", name = "Nota", @class = ClasesDeCompra.Nota, isActive = true } },
            _ when ruta.EndsWith("/warehouses") => new[] { new { publicId = Bodega, code = "B1", name = "PRINCIPAL" } },
            _ when ruta.EndsWith("/prior-invoices") => new
            {
                items = new[] { A(), B() }.Select(f => new { publicId = f.PublicId, supplier = Proveedor, displayNumber = f.DisplayNumber, issueDate = f.IssueDate, total = f.Total, amountDue = f.AmountDue, lineCount = 1, hasReturns = _devuelto }),
                page = 1, pageSize = 100, totalCount = 2,
            },
            _ when ruta.EndsWith($"/prior-invoices/{FacturaA}") => A(_devuelto),
            _ when ruta.EndsWith($"/prior-invoices/{FacturaB}") => B(_devuelto),
            _ when ruta.EndsWith("/credit-proposal") => Propuesta(),
            _ when ruta.EndsWith("/confirm") && _alConfirmar != HttpStatusCode.OK => new { code = "Inventory.Return.ExceedsPurchased", message = "Se devuelve más de lo comprado." },
            _ when ruta.EndsWith("/confirm") => new { publicId = Devolucion, status = 2, displayNumber = ruta.Contains("returns") ? "DVP7" : "NCP3" },
            _ when ruta.EndsWith("/supplier-invoices") => new { items = Array.Empty<object>(), page = 1, pageSize = 100, totalCount = 0 },
            _ when p.Method != HttpMethod.Get => new { publicId = ruta.Contains("returns") ? Devolucion : Nota, status = 0, rowVersion = "AQ==", operationDate = "2026-12-21" },
            _ => null,
        };
        if (ruta.EndsWith("/confirm") && _alConfirmar == HttpStatusCode.OK && ruta.Contains("returns")) _devuelto = true;
        if (ruta.EndsWith("/confirm") && ruta.Contains("supplier-notes")) _acreditadoDeA = 8m;
        return cuerpo is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : ServidorDeIntegracion.Json(ruta.EndsWith("/confirm") ? _alConfirmar : HttpStatusCode.OK, cuerpo);
    }

    private NotaPorDevolucionDto Propuesta() => new(Devolucion, "DVP7", "DEV-DVP7", true, false,
    [
        new(FacturaA, 0, "FV501", null, [new(LineaA, 1, "R-501", "REPUESTO 501", 8m, 8_010m, 64_080m)], 64_080m, [], _acreditadoDeA > 0m)
            { IsPriorInvoice = true, TaxAmount = 12_175.20m, WithholdingAmount = 1_602m, AmountDue = 74_653.20m },
        new(FacturaB, 0, "FV733", null, [new(LineaB, 1, "R-733", "REPUESTO 733", 2m, 8_910m, 17_820m)], 17_820m, [], false)
            { IsPriorInvoice = true, TaxAmount = 3_385.80m, WithholdingAmount = 445.50m, AmountDue = 20_760.30m },
    ]);

    private async Task<EstadoDeLaDevolucion> ConLasDosFacturasAsync()
    {
        var estado = new EstadoDeLaDevolucion(_compras, _inventario, _avisos, Nav);
        await estado.IniciarAsync();
        await estado.CambiarOrigenAsync(OrigenDeLaDevolucion.FacturaAnterior);
        await estado.CambiarProveedorAsync(Elegido);
        await estado.AgregarFacturaAsync(FacturaA);
        await estado.AgregarFacturaAsync(FacturaB);
        estado.Motivo = "Llegaron averiados";
        return estado;
    }

    private NavigationManager Nav => (NavigationManager)Services.GetService(typeof(NavigationManager))!;

    private JsonElement UltimoCuerpo(string metodo, string finDeRuta) =>
        JsonDocument.Parse(_servidor.Vistas.Last(v => v.Metodo == metodo && v.Ruta.EndsWith(finDeRuta)).Cuerpo!).RootElement;

    // ----------------------------------------------------------------------------------------------- la devolución --

    [Fact]
    public async Task Una_devolucion_lleva_todo_de_una_factura_y_una_parte_de_otra_con_la_bodega()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.LoQueFalta.Should().Be("Escriba cuánto se devuelve en al menos una línea.");
        estado.Lineas[0].Cantidad = 8m;
        estado.Lineas[1].Cantidad = 2m;

        (await estado.GuardarAsync()).Should().BeTrue(string.Join(' ', _avisos.Errores));

        var cuerpo = UltimoCuerpo("POST", "/returns");
        cuerpo.GetProperty("warehousePublicId").GetGuid().Should().Be(Bodega);
        cuerpo.GetProperty("lines").EnumerateArray().Select(l => (l.GetProperty("priorInvoiceLinePublicId").GetGuid(), l.GetProperty("quantity").GetDecimal()))
            .Should().Equal((LineaA, 8m), (LineaB, 2m));
        _servidor.Vistas.Last(v => v.Metodo == "POST").Clave.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task No_deja_devolver_mas_de_lo_que_queda_y_dice_cuanto()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.Lineas[1].Cantidad = 5.5m;

        estado.PuedeGuardar.Should().BeFalse();
        estado.LoQueFalta.Should().Contain("como máximo 5 UND");
        (await estado.Comandos.EjecutarAsync("F10")).Aviso.Should().Contain("como máximo 5 UND");
        _servidor.Vistas.Should().NotContain(v => v.Metodo == "POST");
    }

    [Fact]
    public async Task Al_confirmar_con_F10_queda_la_nota_que_falta_y_otra_vez_F10_va_a_registrarla()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.Lineas[0].Cantidad = 8m;
        estado.Lineas[1].Cantidad = 2m;

        await estado.Comandos.EjecutarAsync("F10");

        _avisos.Errores.Should().BeEmpty();
        estado.Lineas.Should().BeEmpty("la devolución ya se confirmó");
        estado.Pendiente!.InvoicePublicId.Should().Be(FacturaA);
        estado.NotaPedida!.Invoices.Sum(f => f.AmountDue).Should().Be(95_413.50m);

        await estado.Comandos.EjecutarAsync("F10");
        Nav.Uri.Should().EndWith($"/compras/notas-proveedor?devolucion={Devolucion}&factura={FacturaA}");
    }

    [Fact]
    public async Task Lo_que_cambia_despues_de_guardar_tambien_se_confirma()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.Lineas[0].Cantidad = 3m;
        await estado.GuardarAsync();
        estado.Lineas[0].Cantidad = 8m;

        await estado.ConfirmarAsync();

        UltimoCuerpo("PUT", $"/returns/{Devolucion}").GetProperty("lines")[0].GetProperty("quantity").GetDecimal().Should().Be(8m);
    }

    [Fact]
    public async Task Si_el_servidor_la_rechaza_la_devolucion_se_queda_como_estaba()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.Lineas[0].Cantidad = 8m;
        _alConfirmar = HttpStatusCode.UnprocessableEntity;

        await estado.ConfirmarAsync();

        _avisos.Errores.Should().ContainSingle().Which.Should().Contain("más de lo comprado");
        (estado.Lineas.Count, estado.NotaPedida, estado.Borrador is not null).Should().Be((2, null, true));
    }

    [Fact]
    public async Task Si_Contabilidad_dice_que_no_no_se_confirma()
    {
        var estado = await ConLasDosFacturasAsync();
        estado.Lineas[0].Cantidad = 8m;
        estado.Validar = _ => Task.FromResult(false);

        await estado.ConfirmarAsync();

        _servidor.Vistas.Should().NotContain(v => v.Ruta.EndsWith("/confirm"));
    }

    // ------------------------------------------------------------------------------------------------------ la nota --

    [Fact]
    public async Task La_nota_llega_prellenada_con_lo_devuelto_y_sigue_con_la_otra_factura()
    {
        _devuelto = true;
        var estado = new EstadoDeLaNotaDelProveedor(_compras, _inventario, _avisos);
        await estado.IniciarAsync(Devolucion, FacturaA);

        _avisos.Errores.Should().BeEmpty();
        estado.DeFacturaAnterior.Should().BeTrue();
        (estado.Lineas.Single().Cantidad, estado.Lineas.Single().Valor).Should().Be((8m, 64_080m));
        estado.LoQueFalta.Should().Be("Escriba el número de la nota del proveedor.");
        (estado.Prefijo, estado.Numero, estado.Cude) = ("NC", "88", "cude-de-prueba");

        await estado.Comandos.EjecutarAsync("F10");

        _avisos.Errores.Should().BeEmpty();
        var cuerpo = UltimoCuerpo("POST", "/supplier-notes");
        var linea = cuerpo.GetProperty("lines")[0];
        (linea.GetProperty("priorInvoiceLinePublicId").GetGuid(), linea.GetProperty("quantity").GetDecimal()).Should().Be((LineaA, 8m));
        cuerpo.GetProperty("noteKind").GetString().Should().Be("Credit");
        cuerpo.GetProperty("externalReference").GetString().Should().Be("DEV-DVP7");

        estado.NotaConfirmada.Should().Be("NCP3");
        estado.Factura!.PublicId.Should().Be(FacturaB, "la devolución pide una nota por cada factura");
        (estado.Lineas.Single().Cantidad, estado.Lineas.Single().Valor, estado.Numero).Should().Be((2m, 17_820m, null));
    }

    [Fact]
    public async Task La_nota_no_pasa_de_lo_devuelto()
    {
        _devuelto = true;
        var estado = new EstadoDeLaNotaDelProveedor(_compras, _inventario, _avisos);
        await estado.IniciarAsync(Devolucion, FacturaB);
        estado.Numero = "89";
        estado.Lineas.Single().CambiarCantidad(3m);

        estado.LoQueFalta.Should().Contain("como máximo 2 UND");
    }

    // ----------------------------------------------------------------------------------------------- lo que se dibuja --

    [Fact]
    public async Task La_factura_anterior_muestra_su_base_su_IVA_y_su_retencion_mientras_se_digita()
    {
        _servidor.Responder = p => p.RequestUri!.AbsolutePath.EndsWith("/tax-options")
            ? ServidorDeIntegracion.Json(HttpStatusCode.OK, new TarifasDeFacturaAnteriorDto([new(Iva19, "IVA19", "IVA 19 %", 0.19m)], [new(Rete25, "RF25", "Retención 2,5 %", 0.025m)], false))
            : new HttpResponseMessage(HttpStatusCode.NotFound);
        var estado = new EstadoDeLaFacturaAnterior(_compras, _inventario, _avisos);
        await estado.AbrirNuevaAsync(Elegido);
        estado.CambiarIvaPorDefecto(Iva19);
        estado.CambiarRetencionPorDefecto(Rete25);
        estado.Lineas.Add(new LineaDeCompraEnPantalla { ProductPublicId = Guid.NewGuid(), UnitPublicId = Guid.NewGuid(), Cantidad = 8m, Precio = 8_900m });
        estado.CambiarPorcentaje(10m);

        (estado.TotalBase, estado.TotalIva, estado.TotalRetencion, estado.NetoPorPagar).Should().Be((64_080m, 12_175.20m, 1_602m, 74_653.20m));
        estado.PuedeGuardar.Should().BeFalse("falta el número y la fecha");
    }

    [Fact]
    public void El_panel_dice_cuanto_queda_a_favor_y_lleva_a_cada_nota()
    {
        var cut = Render<NotaQuePideLaDevolucion>(p => p.Add(x => x.Propuesta, Propuesta()).Add(x => x.ConTecla, true));

        cut.Markup.Should().Contain("74.653,20").And.Contain("95.413,50").And.Contain("Pendiente de nota").And.Contain("Factura anterior FV733");
    }

    [Fact]
    public async Task La_ventana_de_la_devolucion_se_dibuja_con_las_facturas_y_sus_lineas()
    {
        var estado = await ConLasDosFacturasAsync();
        var cut = Render<NuevaDevolucion>(p => p.Add(x => x.Estado, estado));

        cut.Markup.Should().Contain("FV501").And.Contain("REPUESTO 733").And.Contain("Digitar factura anterior").And.Contain("No devolver de ésta");
        cut.Find("#devolucion-linea-1-cantidad").Should().NotBeNull("Enter pasa de una cantidad a la siguiente");
    }

    [Fact]
    public async Task La_ventana_de_la_factura_anterior_abre_con_sus_lineas_para_corregirla()
    {
        var estado = new EstadoDeLaFacturaAnterior(_compras, _inventario, _avisos);
        await estado.AbrirAsync(FacturaB);
        var cut = Render<VentanaDeFacturaAnterior>(p => p.Add(x => x.Estado, estado));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Corregir la factura anterior FV733").And.Contain("REPUESTO 733"));
    }

    [Fact]
    public async Task La_nota_se_dibuja_con_lo_devuelto_que_no_tiene_nota()
    {
        _devuelto = true;
        var estado = new EstadoDeLaNotaDelProveedor(_compras, _inventario, _avisos);
        await estado.IniciarAsync(Devolucion, FacturaB);
        var cut = Render<NuevaNotaDelProveedor>(p => p.Add(x => x.Estado, estado));

        cut.Markup.Should().Contain("REPUESTO 733").And.Contain("Devuelto sin nota").And.Contain("DEV-DVP7");
        cut.Find("#nota-linea-0-cantidad").Should().NotBeNull();
    }

    [Fact]
    public void Las_dos_paginas_se_dibujan_enteras()
    {
        Render<Pages.Compras.Devoluciones>().Markup.Should().Contain("Nueva devolución").And.Contain("Confirmar la devolución");
        Render<Pages.Compras.NotasProveedor>().Markup.Should().Contain("Nueva nota").And.Contain("Confirmar la nota");
    }
}
