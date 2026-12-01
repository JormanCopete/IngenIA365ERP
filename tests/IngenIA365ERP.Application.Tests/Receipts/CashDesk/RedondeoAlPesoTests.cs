using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Domain.Enums.Receipts;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.CashDesk;

/// <summary>
/// 2026-12-01 (pedido del dueño, <c>Caja.RedondeoAlPeso</c>, «Sí» de fábrica): la caja cobra cada crédito en pesos enteros. Los centavos que faltan para el
/// peso siguiente entran al mismo crédito como un ítem de valor libre, simulado encadenado detrás de los suyos; si Cartera no los recibe enteros, el crédito
/// se cobra con sus centavos y lo avisa.
/// </summary>
public class RedondeoAlPesoTests
{
    private readonly CajaConContratos _k = new();

    private async Task<CashOperationDto> ConItemsAsync(params ItemPedidoDto[] items)
    {
        await _k.AbrirAsync();
        var op = (await _k.Crear().Handle(new CreateCashOperationCommand(_k.Sesion.PublicId, _k.Asociado.PublicId), default)).Value;
        var r = await _k.Items().Handle(new UpdateCashOperationItemsCommand(op.PublicId, items), default);
        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code : string.Empty);
        return r.Value;
    }

    [Theory]
    [InlineData(100_000.29, 0.71)]
    [InlineData(100_000.5, 0.5)]
    [InlineData(100_000, 0)]
    [InlineData(0, 0)]
    public void El_faltante_es_lo_que_le_falta_al_peso_siguiente(decimal valor, decimal faltante) =>
        RedondeoAlPeso.Faltante(valor).Should().Be(faltante);

    [Fact]
    public async Task Una_cuota_con_centavos_lleva_detras_el_redondeo_como_valor_libre_del_mismo_credito()
    {
        var op = await ConItemsAsync(_k.Cuota(_k.CreditoA, 100_000.29m), _k.CuotaDeAportes(35_018m));

        op.Items.Should().HaveCount(3);
        var redondeo = op.Items[1];
        redondeo.IsRounding.Should().BeTrue();
        redondeo.ProductPublicId.Should().Be(_k.CreditoA);
        redondeo.LoanModality.Should().Be(ModalidadDePago.FreeAmount);
        redondeo.Amount.Should().Be(0.71m);
        redondeo.Notices.Should().Contain(RedondeoAlPeso.Aviso);
        op.Items.Sum(i => i.AmountToPay).Should().Be(135_019m);
        // Encadenado: Cartera lo simula sobre lo que deja la cuota.
        await _k.Obligaciones.Received().SimularAsync(Arg.Is<SolicitudDeSimulacion>(s => s.Modality == ModalidadDePago.FreeAmount && s.Amount == 0.71m
            && s.Previous.Count == 1 && s.Previous[0].Amount == 100_000.29m), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dos_items_del_mismo_credito_se_redondean_juntos_una_sola_vez()
    {
        var op = await ConItemsAsync(
            new ItemPedidoDto(ApplicationTarget.Loan, 20_000.40m, _k.CreditoA, LoanModality: ModalidadDePago.PastDue),
            _k.Cuota(_k.CreditoA, 80_000.30m));

        op.Items.Should().HaveCount(3);
        op.Items.Last().IsRounding.Should().BeTrue();
        op.Items.Last().Amount.Should().Be(0.30m);
    }

    [Fact]
    public async Task En_pesos_enteros_no_hay_redondeo()
    {
        var op = await ConItemsAsync(_k.Cuota(_k.CreditoA, 100_000m));

        op.Items.Should().ContainSingle().Which.IsRounding.Should().BeFalse();
    }

    [Fact]
    public async Task Si_Cartera_no_lo_recibe_entero_se_cobra_con_centavos_y_se_avisa()
    {
        _k.Obligaciones.SimularAsync(Arg.Is<SolicitudDeSimulacion>(s => s.Modality == ModalidadDePago.FreeAmount), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var s = ci.Arg<SolicitudDeSimulacion>();
                return new RespuestaDelContratoDto<SimulacionDePagoDto>(ResultadoDelContrato.Answered, "OK", "",
                    CajaConContratos.Simulacion(s, null, []) with { AppliedAmount = 0m, Surplus = s.Amount });
            });

        var op = await ConItemsAsync(new ItemPedidoDto(ApplicationTarget.Loan, 250_000.29m, _k.CreditoA, LoanModality: ModalidadDePago.FullPayoff));

        var item = op.Items.Should().ContainSingle().Subject;
        item.IsRounding.Should().BeFalse();
        item.Amount.Should().Be(250_000.29m);
        item.Notices.Should().Contain(n => n.Contains("se cobra con sus centavos"));
    }

    [Fact]
    public async Task El_redondeo_que_vuelve_con_los_items_se_descarta_y_se_calcula_otra_vez()
    {
        var op = await ConItemsAsync(_k.Cuota(_k.CreditoA, 100_000.29m));
        var redondeo = op.Items.Single(i => i.IsRounding);
        var reenviados = op.Items.Select(i => new ItemPedidoDto(i.Target, i.Amount, i.ProductPublicId, i.BeneficiaryPersonPublicId, i.LoanModality,
            ItemId: i.ItemId)).ToList();

        var otra = await _k.Items().Handle(new UpdateCashOperationItemsCommand(op.PublicId, reenviados), default);

        otra.IsSuccess.Should().BeTrue();
        otra.Value.Items.Should().HaveCount(2);
        otra.Value.Items.Should().ContainSingle(i => i.IsRounding).Which.Amount.Should().Be(0.71m);
        otra.Value.Items.Should().NotContain(i => i.ItemId == redondeo.ItemId);
    }

    [Fact]
    public async Task Al_confirmar_el_credito_recibe_la_cuota_y_despues_los_centavos()
    {
        await _k.AbrirAsync();
        var op = await _k.PreparadaAsync([_k.Cuota(_k.CreditoA, 100_000.29m)], [_k.Efectivo(100_001m)]);

        var r = await _k.Confirmacion().ConfirmarAsync(op.PublicId, Guid.NewGuid(), null, default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Code + r.Error.Message : string.Empty);
        r.Value.Applications.Should().HaveCount(2);
        r.Value.Applications.Sum(a => a.Amount).Should().Be(100_001m);
        var pagos = _k.Obligaciones.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IContratoDeObligaciones.AplicarAsync))
            .SelectMany(c => ((SolicitudDeAplicacion)c.GetArguments()[0]!).Payments).ToList();
        pagos.Select(p => (p.Modality, p.Amount)).Should().Equal((ModalidadDePago.CycleInstallment, 100_000.29m), (ModalidadDePago.FreeAmount, 0.71m));
    }
}
