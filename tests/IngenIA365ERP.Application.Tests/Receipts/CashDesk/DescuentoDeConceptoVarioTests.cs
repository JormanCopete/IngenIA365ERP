using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.CashDesk;

/// <summary>
/// Feature 032 (2026-12-03, pedido del dueño: las tarifas de descuento del SOAT en la caja): el cajero elige una opción del concepto, la persona paga el valor
/// menos el descuento, el concepto recibe el valor completo y el descuento va al rol «Descuento de concepto vario»; confirmar recalcula.
/// </summary>
public sealed class DescuentoDeConceptoVarioTests
{
    private readonly CajaConContratos _k = new();
    private readonly MiscConceptDiscountOption _mitad;

    public DescuentoDeConceptoVarioTests()
    {
        _mitad = new MiscConceptDiscountOption
        {
            MiscConceptId = _k.Concepto.Id, Code = "D50", Name = "Mitad", Fraction = 0.5m, OnlyAssociates = true,
            ValidFrom = new DateOnly(2026, 1, 1), Status = ReceiptsCatalogStatus.Active,
        };
        _k.C.E.Db.MiscConceptDiscountOptions.Add(_mitad);
        _k.C.E.Db.SaveChanges();
    }

    private ItemPedidoDto ConDescuento(decimal valor, string? opcion = "D50") =>
        new(ApplicationTarget.MiscConcept, valor, MiscConceptPublicId: _k.Concepto.PublicId, DiscountOptionCode: opcion);

    [Fact]
    public async Task La_persona_paga_el_valor_menos_el_descuento_y_el_asiento_lleva_el_descuento()
    {
        await _k.AbrirAsync();
        var op = await _k.PreparadaAsync([ConDescuento(100_000m)], [_k.Efectivo(50_000m)]);
        var item = op.Items.Single();
        (item.Amount, item.ConceptDiscount, item.AmountToPay).Should().Be((100_000m, 50_000m, 50_000m));

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code : null);
        var aplicacion = await _k.C.E.Db.ReceiptApplications.SingleAsync();
        (aplicacion.Amount, aplicacion.ConceptDiscount, aplicacion.ConceptDiscountOptionCode, aplicacion.ConceptDiscountFraction)
            .Should().Be((100_000m, 50_000m, "D50", 0.5m));
        var hecho = await _k.C.E.Db.IntegrationMessages.SingleAsync(m => m.Type == ReciboEmitidoV1.Type);
        var contenido = JsonSerializer.Deserialize<ReciboEmitidoV1>(hecho.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        contenido.Lines.Single(l => l.Role == RolesDeRecaudo.DescuentoDeConceptoVario).Should()
            .Match<FactLineV1>(l => l.Side == RolesDeRecaudo.Debito && l.Amount == 50_000m);
        contenido.Lines.Where(l => l.Role == RolesDeRecaudo.ConceptoVario && l.Side == RolesDeRecaudo.Credito).Sum(l => l.Amount)
            .Should().Be(100_000m, "el concepto recibe el valor completo");
        contenido.Lines.Where(l => l.Side == RolesDeRecaudo.Debito).Sum(l => l.Amount)
            .Should().Be(contenido.Lines.Where(l => l.Side == RolesDeRecaudo.Credito).Sum(l => l.Amount), "cuadra");
    }

    [Fact]
    public async Task Sin_opcion_el_concepto_se_cobra_como_siempre()
    {
        await _k.AbrirAsync();
        var op = await _k.PreparadaAsync([ConDescuento(100_000m, opcion: null)], [_k.Efectivo(100_000m)]);
        op.Items.Single().ConceptDiscount.Should().Be(0m);
        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code : null);
        var hecho = await _k.C.E.Db.IntegrationMessages.SingleAsync(m => m.Type == ReciboEmitidoV1.Type);
        hecho.PayloadJson.Should().NotContain(RolesDeRecaudo.DescuentoDeConceptoVario);
    }

    [Fact]
    public async Task Una_opcion_inexistente_rechaza_el_item()
    {
        await _k.AbrirAsync();
        var crear = await _k.Crear().Handle(new CreateCashOperationCommand(_k.Sesion.PublicId, _k.Asociado.PublicId), default);
        var r = await _k.Items().Handle(new UpdateCashOperationItemsCommand(crear.Value.PublicId, [ConDescuento(100_000m, "NOEXISTE")]), default);
        r.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Si_la_opcion_cambia_antes_de_confirmar_pide_repetir()
    {
        await _k.AbrirAsync();
        var op = await _k.PreparadaAsync([ConDescuento(100_000m)], [_k.Efectivo(50_000m)]);
        _mitad.Status = ReceiptsCatalogStatus.Inactive;
        await _k.C.E.Db.SaveChangesAsync();

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsFailure.Should().BeTrue();
        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoItemRechazado);
        JsonSerializer.Serialize(((IngenIA365ERP.Application.Common.Models.ErrorConDatos)r.Error).Data).Should().Contain(DescuentosDeConceptos.CodigoCambiado);
    }
}
