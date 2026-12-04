using FluentAssertions;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Common.Security;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.CreditBalances;
using IngenIA365ERP.Application.Receipts.Integration;
using IngenIA365ERP.Domain.Approvals;
using IngenIA365ERP.Domain.Entities.Approvals;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using IngenIA365ERP.Application.Tests.Common;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Receipts;

/// <summary>
/// Feature 031: una sola persona en la caja (<c>RCD/Caja.UnaPersonaHaceTodo</c>), el medio «Saldo a favor» (<c>RCD/Caja.MedioDeSaldoAFavor</c>) y el cruce del
/// anticipo también desde el desembolso y el cargo masivo.
/// </summary>
public class RecaudoSimpleTests
{
    private const int Registro = 10;
    private const int Persona = 7;
    private static readonly DateOnly Hoy = new(2026, 12, 3);
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly IDateTimeService _reloj = Substitute.For<IDateTimeService>();

    public RecaudoSimpleTests()
    {
        _reloj.HoyLocal.Returns(Hoy);
        _reloj.UtcNow.Returns(new DateTime(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc));
    }

    private void Parametro(string clave, string valor)
    {
        _db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeRecaudoYTesoreria.ModuloRecaudo, Key = clave, ScopeKind = ParameterScopeKind.None, Value = valor, ValidFrom = Hoy.AddDays(-1),
            Reason = "prueba",
        });
        _db.SaveChanges();
    }

    private ParametrosDeCaja Parametros => new(new LectorDeParametros(_db));

    // ---------------------------------------------------------------- una persona hace todo --

    private static ApprovalRequest SolicitudDeRecaudo(string fuente = ApprovalSourceTypes.ReceiptsOperation)
    {
        var s = new ApprovalRequest
        {
            Subject = "ReceiptVoiding", SourceType = fuente, CreatedByUserId = Registro, RequestedByUserId = Registro, CurrentLevel = 1,
        };
        s.SellarNiveles([new NivelDeAprobacion(1, 0m, "Receipts.Voiding.Approve")]);
        s.SellarExcluidos([Registro]);
        return s;
    }

    [Fact]
    public async Task Apagado_quien_registro_la_operacion_no_la_aprueba()
    {
        var e = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);

        e.Recaudo.Should().BeFalse();
        e.Validar(Registro, SolicitudDeRecaudo()).Should().Be(MotivoDeExclusion.Creator);
    }

    [Fact]
    public async Task Encendido_quien_registro_la_aprueba_solo_en_la_fuente_de_Recaudo()
    {
        Parametro(ParametrosDeRecaudoYTesoreria.CajaUnaPersonaHaceTodo, "true");
        var e = await ExcepcionesDeAutoaprobacion.CargarAsync(_db, new LectorDeParametros(_db), Hoy, default);

        e.Validar(Registro, SolicitudDeRecaudo()).Should().BeNull();
        e.Validar(Registro, SolicitudDeRecaudo("OtraFuente")).Should().Be(MotivoDeExclusion.Creator);
    }

    [Fact]
    public async Task La_segregacion_suelta_impide_a_la_misma_persona_salvo_con_el_parametro()
    {
        var apagada = new SegregacionDeRecaudo(new PersonasDeLosUsuarios(_db), Parametros, _reloj);
        (await apagada.EvaluarAsync(Registro, [Registro])).Should().Be((true, true));
        (await apagada.EvaluarAsync(Registro, [Registro + 1])).Should().Be((false, false));

        Parametro(ParametrosDeRecaudoYTesoreria.CajaUnaPersonaHaceTodo, "true");
        var encendida = new SegregacionDeRecaudo(new PersonasDeLosUsuarios(_db), Parametros, _reloj);
        (await encendida.EvaluarAsync(Registro, [Registro])).Should().Be((false, true));
        (await encendida.ImpideAsync(Registro, Registro)).Should().BeFalse();
    }

    [Fact]
    public async Task Sin_parametros_la_segregacion_suelta_sigue_como_en_la_015() =>
        (await new SegregacionDeRecaudo(new PersonasDeLosUsuarios(_db)).ImpideAsync(Registro, Registro)).Should().BeTrue();

    // ---------------------------------------------------------------- saldo a favor como medio --

    private PaymentMeans Medio()
    {
        var m = new PaymentMeans { Code = "SAF", Name = "Saldo a favor", IsActive = true };
        _db.PaymentMeans.Add(m);
        _db.SaveChanges();
        return m;
    }

    private PayerCreditBalance Saldo(decimal valor, DateOnly abierto, Guid? concepto = null)
    {
        var s = new PayerCreditBalance
        {
            PersonId = Persona, Origin = PayerCreditBalanceOrigin.VoidAfterSessionClose, OriginDocumentPublicId = Guid.NewGuid(), OriginDocumentNumber = "AN-1",
            BranchId = 1, Amount = valor, Balance = valor, OpenedOn = abierto, Status = PayerCreditBalanceState.Open,
        };
        _db.PayerCreditBalances.Add(s);
        _db.SaveChanges();
        return s;
    }

    [Fact]
    public async Task Sin_el_parametro_la_caja_no_ofrece_los_saldos()
    {
        Medio();
        Saldo(50_000m, Hoy.AddDays(-5));

        (await SaldoAFavorEnLaCaja.OfrecidoAsync(_db, Parametros, Persona, Hoy, default)).Should().BeNull();
    }

    [Fact]
    public async Task Con_el_parametro_ofrece_lo_disponible_y_no_deja_usar_mas()
    {
        var medio = Medio();
        Parametro(ParametrosDeRecaudoYTesoreria.CajaMedioDeSaldoAFavor, "SAF");
        Saldo(30_000m, Hoy.AddDays(-10));
        Saldo(20_000m, Hoy.AddDays(-2));

        var ofrecido = await SaldoAFavorEnLaCaja.OfrecidoAsync(_db, Parametros, Persona, Hoy, default);
        ofrecido!.Balance.Should().Be(50_000m);
        ofrecido.MeansCode.Should().Be("SAF");

        (await SaldoAFavorEnLaCaja.ValidarUsoAsync(_db, medio.Id, Persona, [(medio.Id, 50_000m)], default)).IsSuccess.Should().BeTrue();
        var exceso = await SaldoAFavorEnLaCaja.ValidarUsoAsync(_db, medio.Id, Persona, [(medio.Id, 50_001m)], default);
        exceso.IsFailure.Should().BeTrue();
        exceso.Error.Code.Should().Be(SaldoAFavorEnLaCaja.CodigoInsuficiente);
    }

    [Fact]
    public async Task El_recibo_baja_de_lo_mas_antiguo_y_la_anulacion_lo_devuelve()
    {
        var medio = Medio();
        var viejo = Saldo(30_000m, Hoy.AddDays(-10));
        var nuevo = Saldo(20_000m, Hoy.AddDays(-2));
        var recibo = new Receipt { PublicId = Guid.NewGuid(), Number = "RC-1", ValueDate = Hoy };
        var pago = new ReceiptMeans { PaymentMeansId = medio.Id, Amount = 40_000m };

        await SaldoAFavorEnLaCaja.RegistrarAsync(_db, medio.Id, recibo, Persona, [pago], Registro, _reloj.UtcNow, default);

        viejo.Balance.Should().Be(0m);
        viejo.Status.Should().Be(PayerCreditBalanceState.Resolved);
        nuevo.Balance.Should().Be(10_000m);
        (await SaldoAFavorEnLaCaja.UsoSaldosAsync(_db, recibo, default)).Should().BeTrue();

        await SaldoAFavorEnLaCaja.AlAnularAsync(_db, recibo, Guid.NewGuid(), "AN-2", Registro, _reloj.UtcNow, default);
        await _db.SaveChangesAsync();

        viejo.Balance.Should().Be(30_000m);
        viejo.Status.Should().Be(PayerCreditBalanceState.Open);
        nuevo.Balance.Should().Be(20_000m);
    }

    [Fact]
    public async Task Otro_medio_no_toca_los_saldos()
    {
        var medio = Medio();
        var saldo = Saldo(30_000m, Hoy.AddDays(-10));
        var recibo = new Receipt { PublicId = Guid.NewGuid(), Number = "RC-2", ValueDate = Hoy };

        await SaldoAFavorEnLaCaja.RegistrarAsync(_db, medio.Id, recibo, Persona, [new ReceiptMeans { PaymentMeansId = medio.Id + 1, Amount = 10_000m }], Registro,
            _reloj.UtcNow, default);

        saldo.Balance.Should().Be(30_000m);
        (await SaldoAFavorEnLaCaja.UsoSaldosAsync(_db, recibo, default)).Should().BeFalse();
    }

    // ---------------------------------------------------------------- cruce desde el desembolso y el cargo masivo --

    private static readonly LoanRefV1 Credito = new() { LoanPublicId = Guid.NewGuid(), LoanNumber = "CR-1" };

    [Fact]
    public void El_primer_tramo_del_desembolso_se_cruza_y_un_reverso_o_tramo_posterior_no()
    {
        var primero = CruceAutomaticoDeAnticipos(new CreditoDesembolsadoV1
        {
            Loan = Credito, Dimensions = new LoanFactDimensionsV1 { CreditLineCode = "ADM" }, GrossAmount = 73_425m, Tranche = new TrancheV1 { Number = 1 },
        });
        primero!.Status.Should().Be(ConsumeObligationCreatedCommandHandler.EstadoValidada);
        primero.Amount.Should().Be(73_425m);
        primero.CreditLineCode.Should().Be("ADM");

        CruceAutomaticoDeAnticipos(new CreditoDesembolsadoV1 { Loan = Credito, GrossAmount = 10m, Tranche = new TrancheV1 { Number = 2 } })!.Amount.Should().Be(0m);
    }

    [Fact]
    public void El_cargo_masivo_se_cruza_por_su_valor()
    {
        var o = CruceAutomaticoDeAnticipos(new CargoMasivoRegistradoV1
        {
            Loan = Credito, Dimensions = new LoanFactDimensionsV1 { CreditLineCode = "FDOSOL" },
            Amounts = [new ConceptAmountV1 { Concept = "Principal", Amount = 35_000m }],
        });
        o!.Amount.Should().Be(35_000m);
        o.CreditLineCode.Should().Be("FDOSOL");
        CruceAutomaticoDeAnticipos("otro").Should().BeNull();
    }

    private static ObligacionCreadaV1? CruceAutomaticoDeAnticipos(object payload) => ConsumeObligationCreatedCommandHandler.Obligacion(payload);
}
