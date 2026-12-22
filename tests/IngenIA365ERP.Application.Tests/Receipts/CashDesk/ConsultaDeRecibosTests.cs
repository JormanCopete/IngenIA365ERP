using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.CashDesk;

/// <summary>
/// 2026-11-30 (pedido del dueño): la consulta de recibos filtra por cajero, medio, estado, destino, valor y descuento, pagina con los totales de todo lo
/// filtrado (los anulados se cuentan aparte y no suman), resume por cajero y por medio (con las vueltas en su renglón) y exporta lo mismo que muestra.
/// </summary>
public class ConsultaDeRecibosTests
{
    private readonly EscenarioDeRecaudo _e = new();

    /// <summary>
    /// RC-1: crédito 100.000 en efectivo 120.000 con 20.000 de vueltas y 1.500 de descuento; RC-2: aportes 50.000,29 por transferencia (la otra cajera);
    /// RC-3: crédito 70.000 en efectivo, anulado.
    /// </summary>
    private void Recibos()
    {
        var punto = _e.Punto("P1");
        var caja = _e.Caja(punto, "C1");
        var efectivo = _e.Medio("EF", PaymentMeansClass.Cash);
        var transferencia = _e.Medio("TR", PaymentMeansClass.Transfer);
        Receipt Recibo(string numero, decimal aplicado, decimal vueltas, ReceiptState estado, int cajero) => new()
        {
            Number = numero, BranchId = _e.OficinaA.Id, CollectionPointId = punto.Id, CashBoxId = caja.Id, CashierUserId = cajero,
            PayerPersonId = _e.PersonaCajera.Id, ValueDate = EscenarioDeRecaudo.Hoy, ProposedAccountingDate = EscenarioDeRecaudo.Hoy, TotalApplied = aplicado,
            TotalMeans = aplicado + vueltas, ChangeGiven = vueltas, Status = estado, OperationKey = Guid.NewGuid(), RegisteredAt = DateTime.UtcNow,
            VerificationCode = numero,
        };
        var r1 = Recibo("RC-1", 100_000m, 20_000m, ReceiptState.Valid, _e.Cajera.Id);
        var r2 = Recibo("RC-2", 50_000.29m, 0m, ReceiptState.Valid, _e.OtroCajero.Id);
        var r3 = Recibo("RC-3", 70_000m, 0m, ReceiptState.Voided, _e.Cajera.Id);
        _e.Db.IssuedReceipts.AddRange(r1, r2, r3);
        _e.Db.SaveChanges();
        _e.Db.ReceiptMeans.AddRange(
            new ReceiptMeans { ReceiptId = r1.Id, Ordinal = 1, PaymentMeansId = efectivo.Id, MeansClass = PaymentMeansClass.Cash, Amount = 120_000m },
            new ReceiptMeans { ReceiptId = r2.Id, Ordinal = 1, PaymentMeansId = transferencia.Id, MeansClass = PaymentMeansClass.Transfer, Amount = 50_000.29m },
            new ReceiptMeans { ReceiptId = r3.Id, Ordinal = 1, PaymentMeansId = efectivo.Id, MeansClass = PaymentMeansClass.Cash, Amount = 70_000m });
        _e.Db.ReceiptApplications.AddRange(
            new ReceiptApplication
            {
                ReceiptId = r1.Id, Ordinal = 1, Target = ApplicationTarget.Loan, ProductNumber = "CR-1", InstallmentNumber = 3,
                BeneficiaryPersonId = _e.PersonaCajera.Id, Amount = 101_500m, AdvanceDiscount = 1_500m,
            },
            new ReceiptApplication { ReceiptId = r2.Id, Ordinal = 1, Target = ApplicationTarget.Account, ProductNumber = "AP-1", BeneficiaryPersonId = _e.PersonaCajera.Id, Amount = 50_000.29m },
            new ReceiptApplication { ReceiptId = r3.Id, Ordinal = 1, Target = ApplicationTarget.Loan, ProductNumber = "CR-2", BeneficiaryPersonId = _e.PersonaCajera.Id, Amount = 70_000m });
        _e.Db.SaveChanges();
    }

    private static FiltroDeRecibos Hoy() => new() { From = EscenarioDeRecaudo.Hoy, To = EscenarioDeRecaudo.Hoy };

    private Task<IngenIA365ERP.Application.Common.Models.Result<PaginaDeRecibosDto>> PaginaAsync(FiltroDeRecibos f) =>
        new ListReceiptsPageQueryHandler(_e.Db, _e.Alcance).Handle(new ListReceiptsPageQuery(f), default);

    [Fact]
    public async Task Sin_mas_filtro_trae_los_tres_y_los_totales_suman_solo_los_vigentes()
    {
        Recibos();

        var r = await PaginaAsync(Hoy());

        r.IsSuccess.Should().BeTrue();
        r.Value.TotalCount.Should().Be(3);
        r.Value.Totals.Count.Should().Be(2);
        r.Value.Totals.Voided.Should().Be(1);
        r.Value.Totals.TotalApplied.Should().Be(150_000.29m);
        r.Value.Totals.Discount.Should().Be(1_500m);
        r.Value.Totals.Received.Should().Be(150_000.29m, "lo recibido en medios menos las vueltas");
    }

    [Fact]
    public async Task Filtra_por_medio_de_pago_y_muestra_los_centavos()
    {
        Recibos();

        var r = await PaginaAsync(new FiltroDeRecibos { From = EscenarioDeRecaudo.Hoy, To = EscenarioDeRecaudo.Hoy, Means = "tr" });

        var fila = r.Value.Items.Should().ContainSingle().Subject;
        fila.Number.Should().Be("RC-2");
        fila.MeansSummary.Should().Contain("50,000.29");
        fila.ProductsSummary.Should().Be("Cuenta AP-1");
    }

    [Fact]
    public async Task Filtra_por_cajero_estado_destino_valor_y_descuento()
    {
        Recibos();

        (await PaginaAsync(new FiltroDeRecibos { Cashier = _e.Cajera.Username.ToUpperInvariant() })).Value.Items.Select(i => i.Number)
            .Should().BeEquivalentTo(["RC-1", "RC-3"]);
        (await PaginaAsync(new FiltroDeRecibos { Status = ReceiptState.Voided })).Value.Items.Select(i => i.Number).Should().Equal("RC-3");
        (await PaginaAsync(new FiltroDeRecibos { Target = ApplicationTarget.Account })).Value.Items.Select(i => i.Number).Should().Equal("RC-2");
        (await PaginaAsync(new FiltroDeRecibos { Product = "CR-" })).Value.Items.Select(i => i.Number).Should().BeEquivalentTo(["RC-1", "RC-3"]);
        (await PaginaAsync(new FiltroDeRecibos { MinAmount = 60_000m })).Value.Items.Select(i => i.Number).Should().BeEquivalentTo(["RC-1", "RC-3"]);
        (await PaginaAsync(new FiltroDeRecibos { WithDiscount = true })).Value.Items.Select(i => i.Number).Should().Equal("RC-1");
    }

    [Fact]
    public async Task Pagina_y_ordena_por_valor()
    {
        Recibos();

        var r = await PaginaAsync(new FiltroDeRecibos { Sort = "amount", Desc = false, Page = 2, PageSize = 2 });

        r.Value.TotalCount.Should().Be(3);
        r.Value.Items.Select(i => i.Number).Should().Equal("RC-1");
    }

    [Fact]
    public async Task Fuera_del_alcance_no_trae_nada()
    {
        Recibos();
        _e.Alcance.SoloPuntos(-1);

        var r = await PaginaAsync(Hoy());

        r.Value.TotalCount.Should().Be(0);
        r.Value.Totals.Count.Should().Be(0);
    }

    [Fact]
    public async Task El_resumen_por_medio_pone_las_vueltas_en_su_renglon_y_cuadra_con_lo_recibido()
    {
        Recibos();
        var f = Hoy();
        f.GroupBy = "means";

        var r = await new GetReceiptsSummaryQueryHandler(_e.Db, _e.Alcance).Handle(new GetReceiptsSummaryQuery(f), default);

        r.IsSuccess.Should().BeTrue();
        r.Value.Groups.Should().Contain(g => g.Key == "_CHANGE" && g.Amount == -20_000m);
        r.Value.Groups.Sum(g => g.Amount).Should().Be(150_000.29m, "el anulado no suma");
    }

    [Fact]
    public async Task El_resumen_por_cajero_separa_a_cada_uno_y_una_agrupacion_desconocida_se_rechaza()
    {
        Recibos();
        var f = Hoy();
        f.GroupBy = "cashier";

        var r = await new GetReceiptsSummaryQueryHandler(_e.Db, _e.Alcance).Handle(new GetReceiptsSummaryQuery(f), default);

        r.Value.Groups.Should().HaveCount(2);
        r.Value.Groups.Single(g => g.Name == _e.Cajera.Username).Discount.Should().Be(1_500m);

        f.GroupBy = "luna";
        (await new GetReceiptsSummaryQueryHandler(_e.Db, _e.Alcance).Handle(new GetReceiptsSummaryQuery(f), default)).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task La_exportacion_trae_lo_mismo_que_la_pantalla_y_el_detalle_un_renglon_por_producto_medio_y_vueltas()
    {
        Recibos();
        var f = new FiltroDeRecibos { From = EscenarioDeRecaudo.Hoy, To = EscenarioDeRecaudo.Hoy, Cashier = _e.Cajera.Username };
        var handler = new ExportReceiptsQueryHandler(_e.Db, _e.Alcance);

        var lista = await handler.Handle(new ExportReceiptsQuery(f), default);
        lista.IsSuccess.Should().BeTrue();
        lista.Value.Filas.Should().HaveCount(2);
        lista.Value.Totales!.Valores[11].Should().Be(100_000m, "el total suma sólo el vigente");

        f.View = "detail";
        var detalle = await handler.Handle(new ExportReceiptsQuery(f), default);
        detalle.Value.Filas.Select(x => (string)x.Valores[5]!).Should().BeEquivalentTo(["Producto", "Medio", "Vueltas", "Producto", "Medio"]);

        f.View = "summary";
        f.GroupBy = "day";
        var resumen = await handler.Handle(new ExportReceiptsQuery(f), default);
        resumen.Value.Filas.Should().ContainSingle();
    }
    /// <summary>
    /// 2026-12-20 (pedido del dueño): un recibo de antes, sin el nombre guardado, que pagó un tercero: el documento le pregunta el nombre de la línea a Cartera y,
    /// sin respuesta, dice el texto genérico; la consulta muestra el número completo (decisión del dueño, cambia FR-177 para el recibo).
    /// </summary>
    private (Receipt Recibo, Guid Credito) ReciboAnteriorDeUnTercero()
    {
        var credito = Guid.NewGuid();
        var r = new Receipt
        {
            Number = "RC-9", BranchId = _e.OficinaA.Id, PayerPersonId = _e.PersonaCajera.Id, ValueDate = EscenarioDeRecaudo.Hoy,
            ProposedAccountingDate = EscenarioDeRecaudo.Hoy, TotalApplied = 80_000m, TotalMeans = 80_000m, Status = ReceiptState.Valid, OperationKey = Guid.NewGuid(),
            RegisteredAt = DateTime.UtcNow, VerificationCode = "RC-9", PayerIsThirdParty = true,
        };
        _e.Db.IssuedReceipts.Add(r);
        _e.Db.SaveChanges();
        _e.Db.ReceiptApplications.Add(new ReceiptApplication
        {
            ReceiptId = r.Id, Ordinal = 1, Target = ApplicationTarget.Loan, ProductPublicId = credito, ProductNumber = "CR-000999",
            BeneficiaryPersonId = _e.PersonaCajera.Id, Amount = 80_000m,
        });
        _e.Db.SaveChanges();
        return (r, credito);
    }

    [Fact]
    public async Task Un_recibo_anterior_pregunta_el_nombre_de_la_linea_al_imprimir_y_sin_respuesta_cae_al_generico()
    {
        var (recibo, credito) = ReciboAnteriorDeUnTercero();
        var obligaciones = Substitute.For<IConsultaDeObligaciones>();
        obligaciones.ObligacionesAsync(Arg.Any<ConsultaDeObligaciones>(), Arg.Any<CancellationToken>()).Returns(ci =>
            new ObligacionesDePersonasDto(EstadoDeCartera.Active, ci.Arg<ConsultaDeObligaciones>().PersonPublicIds.Select(p => new ObligacionesDePersonaDto(p, false,
                [CajaConContratos.Obligacion(credito, "CR-000999", "Crédito educativo")])).ToList()));
        var nombres = new NombresDeProductosDeRecaudo(obligaciones, Substitute.For<IConsultasDeCartera>());

        var conNombre = await GetReceiptDocumentQueryHandler.ModeloAsync(_e.Db, recibo, FormatoDeRecibo.Thermal, true, default, nombres: nombres);
        var sinCartera = await GetReceiptDocumentQueryHandler.ModeloAsync(_e.Db, recibo, FormatoDeRecibo.Thermal, true, default);

        (conNombre.Lines.Single().Description, conNombre.Lines.Single().Product).Should().Be(("Crédito educativo", "CR-000999"));
        (sinCartera.Lines.Single().Description, sinCartera.Lines.Single().Product).Should().Be(("Pago de crédito", "CR-000999"));
    }

    [Fact]
    public async Task Con_pagador_tercero_la_consulta_muestra_el_numero_completo()
    {
        ReciboAnteriorDeUnTercero();

        var pagina = await PaginaAsync(Hoy());
        var detalle = await new GetReceiptQueryHandler(_e.Db, _e.Alcance).Handle(new GetReceiptQuery(pagina.Value.Items.Single().PublicId), default);

        pagina.Value.Items.Single().ProductsSummary.Should().Be("Crédito CR-000999");
        detalle.Value.Applications.Single().ProductNumber.Should().Be("CR-000999");
        detalle.Value.Masked.Should().BeTrue("los saldos y la operación del módulo siguen ocultos al tercero");
    }
}
