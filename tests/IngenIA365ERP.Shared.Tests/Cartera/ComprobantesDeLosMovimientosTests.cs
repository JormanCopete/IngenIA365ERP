using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Cartera;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Tests.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>Feature 039 (B2): lo que dice la columna «Comprobante» de los movimientos del estado de cuenta, y su celda.</summary>
public class ComprobantesDeLosMovimientosTests : PruebaDelKit
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static ComprobanteContableDelMovimientoDto En(Guid mensaje, string numero, int dia, bool abre = true, int estado = 2, Guid? documento = null) =>
        new(mensaje, 1, documento ?? Guid.NewGuid(), numero, new DateOnly(2026, 12, dia), estado, null, abre);

    private static TextoDelComprobante Texto(IReadOnlyList<Guid> mensajes, params ComprobanteContableDelMovimientoDto[] leidos) =>
        ComprobantesDeLosMovimientos.Texto(mensajes, leidos.ToDictionary(c => c.MessagePublicId));

    [Fact]
    public void El_saldo_cargado_no_tiene_mensaje_y_no_aplica() => Texto([]).Should().Match<TextoDelComprobante>(t => t.Texto == "No aplica" && t.Abribles.Count == 0);

    [Fact]
    public void Dice_el_numero_y_se_abre_si_hay_permiso()
    {
        var t = Texto([A], En(A, "RC-12", 3));
        t.Texto.Should().Be("RC-12");
        t.Ayuda.Should().Contain("03/12/2026");
        t.Abribles.Should().ContainSingle();
        Texto([A], En(A, "RC-12", 3, abre: false)).Should().Match<TextoDelComprobante>(x => x.Texto == "RC-12" && x.Abribles.Count == 0);
        Texto([A], En(A, "RC-12", 3, estado: 3)).Texto.Should().Be("RC-12 (anulado)");
    }

    [Fact]
    public void Lo_causado_de_un_mes_dice_el_primero_y_cuantos_mas()
    {
        var mismo = Guid.NewGuid();
        var t = Texto([A, B, C], En(B, "CA-2", 2), En(A, "CA-1", 1, documento: mismo), En(C, "CA-1", 1, documento: mismo));
        t.Texto.Should().Be("CA-1 y 1 más");
        t.Abribles.Select(c => c.Number).Should().Equal("CA-1", "CA-2");
        Texto([A, B], En(A, "CA-1", 1), new ComprobanteContableDelMovimientoDto(B, 2)).Texto.Should().Be("CA-1 · falta contabilizar");
    }

    [Fact]
    public void Lo_que_falta_es_pendiente_y_dice_si_lo_rechazaron()
    {
        Texto([A], new ComprobanteContableDelMovimientoDto(A, 2)).Should().Match<TextoDelComprobante>(t => t.Texto == "Pendiente" && t.Ayuda!.Contains("todavía"));
        Texto([A], new ComprobanteContableDelMovimientoDto(A, 2, Reason: "Rejected")).Ayuda.Should().Contain("rechazó");
    }

    [Theory]
    [InlineData("Informational", "informativo")]
    [InlineData("ZeroValue", "Sin valor")]
    [InlineData("SameAccounts", "mismas cuentas")]
    [InlineData("NotSent", "no pasa")]
    public void Lo_que_no_lleva_dice_por_que(string motivo, string ayuda)
    {
        var t = Texto([A], new ComprobanteContableDelMovimientoDto(A, 3, Reason: motivo));
        t.Texto.Should().Be("No aplica");
        t.Ayuda.Should().Contain(ayuda);
    }

    [Fact]
    public void La_celda_es_un_enlace_que_abre_la_ventana_solo_si_se_puede()
    {
        IReadOnlyList<ComprobanteContableDelMovimientoDto>? abiertos = null;
        var con = Render<CeldaDelComprobante>(p => p.Add(x => x.Comprobante, Texto([A], En(A, "RC-12", 3)))
            .Add(x => x.AlAbrir, (IReadOnlyList<ComprobanteContableDelMovimientoDto> c) => abiertos = c));
        var enlace = con.Find("a");
        enlace.GetAttribute("href").Should().StartWith("/contabilidad/comprobantes/");
        enlace.Click();
        abiertos.Should().ContainSingle(c => c.Number == "RC-12");

        Render<CeldaDelComprobante>(p => p.Add(x => x.Comprobante, Texto([A], En(A, "RC-12", 3, abre: false)))).FindAll("a").Should().BeEmpty();
    }

    [Fact]
    public async Task El_cliente_pide_todos_los_mensajes_de_una_vez_y_el_detalle_por_paginas()
    {
        var servidor = new ServidorDeCartera { Responder = _ => ServidorDeCartera.Json(System.Net.HttpStatusCode.OK, Array.Empty<object>()) };
        var (http, auth) = servidor.Sesion();
        var cliente = new IntegracionContableDeCarteraClient(http, auth);

        await cliente.ComprobantesDeMovimientosAsync([A, B, C]);
        await cliente.DetalleDelComprobanteAsync(A, "000124", B, null, 2, 50);

        servidor.Vistas.Select(v => v.Ruta).Should().Equal("/api/accounting/lending/movement-vouchers",
            $"/api/accounting/lending/movement-vouchers/{A}?product=000124&person={B}&page=2&pageSize=50");
    }
}
