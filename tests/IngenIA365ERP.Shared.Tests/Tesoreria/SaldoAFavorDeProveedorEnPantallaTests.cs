using System.Net;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Tesoreria;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Tesoreria;
using IngenIA365ERP.Shared.Tests.Inventario;
using IngenIA365ERP.Shared.Tests.Kit;
using IngenIA365ERP.Shared.Tests.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Tesoreria;

/// <summary>Feature 039: el saldo a favor de un proveedor en «Pagar lo causado» y la bandeja: se ve cuando lo hay y se aplica a una cuenta que lo admite. (nuevo)</summary>
public sealed class SaldoAFavorDeProveedorEnPantallaTests : PruebaDelKit
{
    private static readonly Guid Persona = Guid.NewGuid(), Orden = Guid.NewGuid(), EnLote = Guid.NewGuid(), Saldo = Guid.NewGuid();

    private readonly ServidorDeIntegracion _servidor;
    private decimal _disponible = 95_413.50m;

    public SaldoAFavorDeProveedorEnPantallaTests() : this(new ServidorDeIntegracion()) { }

    private SaldoAFavorDeProveedorEnPantallaTests(ServidorDeIntegracion servidor) : base(s =>
    {
        PermisosDePrueba.DelMaestro(s);
        var (http, auth) = servidor.ConSesion();
        s.AddSingleton(new CuentasPorPagarClient(http, auth));
        s.AddSingleton(new PersonasClient(http, auth));
        s.AddSingleton(http);
    })
    {
        _servidor = servidor;
        _servidor.Responder = p =>
        {
            var ruta = p.RequestUri!.AbsolutePath;
            if (ruta == "/api/treasury/payables")
                return ServidorDeIntegracion.Json(HttpStatusCode.OK, new[]
                {
                    Cuenta("SupplierInvoice", Orden, "FV900", 60_000m, 0m, 3),
                    Cuenta("SupplierInvoice", EnLote, "FV901", 10_000m, 0m, 4),
                    Cuenta("AccountingPayable", null, "FV700", 50_000m, 50_000m, null),
                });
            return p.Method == HttpMethod.Get
                ? ServidorDeIntegracion.Json(HttpStatusCode.OK, new PaginaDeInventarioDto<SaldoAFavorDto>(_disponible > 0m ? [ElSaldo()] : [], 1, 100, 1))
                : ServidorDeIntegracion.Json(HttpStatusCode.OK, ElSaldo());
        };
    }

    private static CuentaPorPagarDto Cuenta(string origen, Guid? orden, string documento, decimal pendiente, decimal enOrdenes, int? estado) =>
        new(origen, orden, orden is null ? null : "OP-1", null, documento, Persona, "PROVEEDOR DE PRUEBA SAS", new DateOnly(2026, 12, 20), pendiente, enOrdenes, estado);

    private SaldoAFavorDto ElSaldo() => new(Saldo, Persona, "PROVEEDOR DE PRUEBA SAS", "900000001", Guid.NewGuid(), "NCP3", "NC88", "FV501", true, new DateOnly(2026, 12, 21),
        95_413.50m, 0m, 95_413.50m, 95_413.50m - _disponible, _disponible, 1, []);

    [Fact]
    public void Se_ve_el_saldo_disponible_del_proveedor_que_se_paga()
    {
        var cut = Render<SaldosAFavorDelProveedor>(p => p.Add(x => x.Persona, Persona));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("95,413.50").And.Contain("NC88").And.Contain("FV501"));
        _servidor.Vistas.Single().Ruta.Should().Contain($"person={Persona}").And.Contain("onlyAvailable=true");
    }

    [Fact]
    public void Sin_saldo_no_se_dibuja_nada()
    {
        _disponible = 0m;
        var cut = Render<SaldosAFavorDelProveedor>(p => p.Add(x => x.Persona, Persona));

        cut.WaitForAssertion(() => _servidor.Vistas.Should().HaveCount(1));
        cut.FindAll("table").Should().BeEmpty();
    }

    [Fact]
    public async Task Aplica_a_la_unica_cuenta_que_lo_admite_hasta_lo_que_se_debe()
    {
        var aplicado = 0;
        var cut = Render<AplicarSaldoAFavor>(p => p.Add(x => x.Aplicado, () => aplicado++));

        await cut.InvokeAsync(() => cut.Instance.AbrirAsync(ElSaldo()));

        // La que va en un lote y la contable que ya está entera en órdenes no se ofrecen: queda una, y queda elegida con su valor.
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("no se gira nada por ella"));
        cut.Markup.Should().NotContain("FV901").And.NotContain("FV700");
        await cut.FindAll("button").Single(b => b.TextContent.Trim() == "Aplicar").ClickAsync(new());

        aplicado.Should().Be(1);
        var envio = _servidor.Vistas.Single(v => v.Metodo == "POST");
        envio.Ruta.Should().Be($"/api/treasury/supplier-credits/{Saldo}/applications");
        envio.Clave.Should().NotBeNullOrWhiteSpace();
        var cuerpo = JsonDocument.Parse(envio.Cuerpo!).RootElement;
        (cuerpo.GetProperty("amount").GetDecimal(), cuerpo.GetProperty("paymentOrderPublicId").GetGuid()).Should().Be((60_000m, Orden));
    }

    [Fact]
    public async Task Retirar_una_aplicacion_va_con_motivo_y_clave()
    {
        var (http, auth) = _servidor.ConSesion();
        var uso = Guid.NewGuid();

        var r = await new CuentasPorPagarClient(http, auth).RetirarSaldoAFavorAsync(uso, "Se aplicó a la que no era", new());

        r.IsSuccess.Should().BeTrue(r.ErrorMessage);
        var envio = _servidor.Vistas.Single();
        envio.Ruta.Should().Be($"/api/treasury/supplier-credits/applications/{uso}/reversal");
        (envio.Clave is not null, envio.Cuerpo!.Contains("no era")).Should().Be((true, true));
    }

    [Fact]
    public void La_lista_dice_de_que_nota_y_factura_nacio_y_en_que_se_uso()
    {
        var uso = new UsoDeSaldoAFavorDto(Guid.NewGuid(), "FV900", "OP-1", 60_000m, new DateOnly(2026, 12, 21), "pagos@prueba.co", true, null, null, null, true);
        _disponible = 35_413.50m;
        _servidor.Responder = _ => ServidorDeIntegracion.Json(HttpStatusCode.OK, new PaginaDeInventarioDto<SaldoAFavorDto>([ElSaldo() with { Applications = [uso] }], 1, 20, 1));

        var cut = Render<Pages.Tesoreria.SaldosAFavorDeProveedores>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("FV501 (anterior)").And.Contain("35,413.50").And.Contain("FV900 · orden OP-1").And.Contain("se cerró sin giro").And.Contain("Retirar"));
    }
}
