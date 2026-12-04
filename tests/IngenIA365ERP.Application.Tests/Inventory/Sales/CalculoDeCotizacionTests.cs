using FluentAssertions;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pricing.Promotions;
using IngenIA365ERP.Application.Inventory.Sales;
using IngenIA365ERP.Application.Tests.Inventory.Kardex;
using IngenIA365ERP.Domain.Entities.Inventory.Pricing;
using IngenIA365ERP.Domain.Entities.Security;
using IngenIA365ERP.Domain.Enums.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tests.Inventory.Sales;

/// <summary>
/// 2026-12-04 (pedido del dueño): la cotización muestra sus totales mientras se digita, sin guardarla (<see cref="CalcularBorradorDeVentaQuery"/>).
/// El cálculo es el del guardado —mismos precios, descuentos, promociones e impuestos— y no deja nada en la base: ni documento, ni líneas, ni
/// descuentos, ni solicitudes de aprobación; sobre un borrador guardado, el borrador queda como estaba.
/// </summary>
public class CalculoDeCotizacionTests
{
    private static readonly DateOnly Hoy = Catalog.CatalogoDePrueba.Hoy;

    private static async Task<CalculoDeVentaDto> CalcularAsync(CicloComercialDePrueba c, SalesDraftInput entrada, Guid? id = null)
    {
        var r = await c.Guardar().Handle(new CalcularBorradorDeVentaQuery(id, entrada.ComoBorrador(RutasDeVenta.Cotizaciones)), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : null);
        return r.Value;
    }

    private static (int Documentos, int Lineas, int Descuentos, int Aprobaciones) Filas(CicloComercialDePrueba c) =>
        (c.Db.InventoryDocuments.AsNoTracking().Count(), c.Db.InventoryDocumentLines.AsNoTracking().Count(),
         c.Db.DocumentLineDiscounts.AsNoTracking().Count(), c.Db.ApprovalRequests.AsNoTracking().Count());

    /// <summary>El ciclo con un tope de descuento del 20 % para quien vende (como en <see cref="DescuentosEnElCicloComercialTests"/>).</summary>
    private static async Task<CicloComercialDePrueba> ConTopeAsync()
    {
        var c = await CicloComercialDePrueba.CrearAsync();
        var rol = new Role { Code = "VENDEDOR", Name = "Vendedores", IsActive = true };
        c.Db.Roles.Add(rol);
        await c.Db.SaveChangesAsync();
        c.Db.UserRoles.Add(new UserRole { UserId = KardexDePrueba.Usuario, RoleId = rol.Id, AssignedAt = DateTime.UtcNow, AssignedBy = "prueba" });
        c.Db.DiscountCaps.Add(new DiscountCap { RoleId = rol.Id, MaxLineRate = 0.2m, MaxDocumentRate = 0.2m, ValidFrom = new DateOnly(2026, 1, 1), Reason = "Comité" });
        await c.Db.SaveChangesAsync();
        return c;
    }

    [Fact]
    public async Task Un_descuento_sobre_el_tope_se_calcula_sin_pedir_aprobacion()
    {
        var c = await ConTopeAsync();
        var antes = Filas(c);

        var calculo = await CalcularAsync(c, c.Documento("COT", lineas: [c.Linea(c.P1, 6m) with { Discount = new SalesDiscountInput(Percent: 0.3m) }])
            with { ValidUntil = Hoy.AddDays(10) });

        calculo.Totals.DiscountTotal.Should().BeGreaterThan(0m);
        Filas(c).Should().Be(antes, "ni documento ni solicitud de aprobación: la pide el guardado");
    }

    [Fact]
    public async Task Calcular_da_los_mismos_totales_que_guardar_y_no_guarda_nada()
    {
        var c = await ConTopeAsync();
        var entrada = c.Documento("COT", lineas: [c.Linea(c.P1, 6m) with { Discount = new SalesDiscountInput(Percent: 0.1m) }, c.Linea(c.P3, 2m)])
            with { ValidUntil = Hoy.AddDays(10) };
        var antes = Filas(c);

        var calculo = await CalcularAsync(c, entrada);

        Filas(c).Should().Be(antes, "calcular no escribe");
        var guardado = CicloComercialDePrueba.Exito(await c.GuardarAsync(entrada, RutasDeVenta.Cotizaciones));
        var documento = c.Doc(guardado.PublicId);
        calculo.Totals.Should().Be(new SalesTotalsDto(documento.Subtotal, documento.DiscountTotal, documento.TaxTotal, documento.WithholdingTotal,
            documento.Total, documento.AmountDue));
        calculo.Totals.DiscountTotal.Should().BeGreaterThan(0m);
        calculo.Lines.Select(l => (l.LineNumber, l.Subtotal)).Should().Equal(
            documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).Select(l => (l.LineNumber, l.NetAmount)));
    }

    [Fact]
    public async Task Sobre_un_borrador_guardado_calcula_lo_de_la_pantalla_sin_tocar_el_borrador()
    {
        var c = await CicloComercialDePrueba.CrearAsync();
        var entrada = c.Documento("COT", lineas: [c.Linea(c.P1, 6m)]) with { ValidUntil = Hoy.AddDays(10) };
        var guardado = CicloComercialDePrueba.Exito(await c.GuardarAsync(entrada, RutasDeVenta.Cotizaciones));
        var totalGuardado = c.Doc(guardado.PublicId).Total;
        var linea = guardado.Lines.Single();

        var calculo = await CalcularAsync(c, c.Documento("COT", lineas: [c.Linea(c.P1, 12m) with { LinePublicId = linea.LinePublicId }])
            with { ValidUntil = Hoy.AddDays(10) }, guardado.PublicId);

        calculo.Totals.Total.Should().Be(totalGuardado * 2, "el doble de la cantidad");
        var borrador = await c.Db.InventoryDocuments.AsNoTracking().Include(d => d.Lines).SingleAsync(d => d.PublicId == guardado.PublicId);
        (borrador.Total, borrador.Lines.Single(l => !l.IsDeleted).Quantity).Should().Be((totalGuardado, 6m), "el borrador no cambió");
    }

    [Fact]
    public async Task La_promocion_vigente_se_ve_en_la_linea_calculada()
    {
        var c = await CicloComercialDePrueba.CrearAsync();
        var promocion = await new CreatePromotionCommandHandler(c.Db).Handle(new CreatePromotionCommand("3X2ACEITE", "Aceite lleve 3 pague 2", PromotionKind.BuyNPayM,
            new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 31), "Temporada", BuyQuantity: 3m, PayQuantity: 2m,
            Scopes: [new PromotionScopeInput(ProductPublicId: c.P3)]), default);
        promocion.IsSuccess.Should().BeTrue(promocion.IsFailure ? promocion.Error.Message : string.Empty);
        var entrada = c.Documento("COT", lineas: [c.Linea(c.P3, 3m)]) with { ValidUntil = Hoy.AddDays(10) };

        var calculo = await CalcularAsync(c, entrada);

        c.Db.DocumentLineDiscounts.AsNoTracking().Should().BeEmpty();
        var guardado = CicloComercialDePrueba.Exito(await c.GuardarAsync(entrada, RutasDeVenta.Cotizaciones));
        var descuento = c.Db.DocumentLineDiscounts.AsNoTracking().Single(d => d.DocumentId == c.Doc(guardado.PublicId).Id && d.Source == DiscountSource.Promotion);
        calculo.Lines.Single().Promotions.Should().ContainSingle().Which.Should().Be(new CalculoDePromocionDto("Aceite lleve 3 pague 2", descuento.Amount));
    }
}
